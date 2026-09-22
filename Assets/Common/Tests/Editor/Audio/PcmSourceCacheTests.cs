using System.Collections.Generic;
using System.Threading;
using NUnit.Framework;

/// <summary>
/// Covers the production PCM cache: registration, decode draining, prefetch of the block the
/// reading voice is about to need, the resident window, and the degradation path when a block is
/// missing (silence, never a stall).
/// </summary>
public sealed class PcmSourceCacheTests
{
    private const int SampleRate = 48000;
    private const int BlockFrames = SampleRate;      // 1 s blocks keep the arithmetic readable
    private const int MarginFrames = SampleRate;
    private const int MaxResidentBlocks = 2;

    private sealed class FakeDecoder : IPcmSourceDecoder
    {
        public readonly List<int> DecodedBlocks = new List<int>();
        public long TotalFrames = 5L * BlockFrames;
        public int Channels = 2;

        public PcmSourceInfo ReadInfo(string path, int outputSampleRate)
        {
            return new PcmSourceInfo(Channels, outputSampleRate, TotalFrames);
        }

        public PcmCacheBlock DecodeBlock(
            string path,
            ulong sourceId,
            int blockIndex,
            long startOutputFrame,
            int outputFrameCount,
            int outputSampleRate)
        {
            lock (DecodedBlocks)
            {
                DecodedBlocks.Add(blockIndex);
            }

            var frames = (int)System.Math.Max(0L, System.Math.Min(outputFrameCount, TotalFrames - startOutputFrame));
            var samples = new float[frames * Channels];
            for (var index = 0; index < samples.Length; index++)
            {
                samples[index] = 0.5f;
            }

            return new PcmCacheBlock(sourceId, blockIndex, startOutputFrame, Channels, samples);
        }

        public int DecodeCountOf(int blockIndex)
        {
            var count = 0;
            lock (DecodedBlocks)
            {
                for (var index = 0; index < DecodedBlocks.Count; index++)
                {
                    if (DecodedBlocks[index] == blockIndex)
                    {
                        count++;
                    }
                }
            }

            return count;
        }
    }

    private sealed class FakePlayheads : IPcmPlayheadSource
    {
        public readonly Dictionary<ulong, double> Playheads = new Dictionary<ulong, double>();

        public bool TryGetSourcePlayhead(ulong sourceId, out double playheadFrames)
        {
            return Playheads.TryGetValue(sourceId, out playheadFrames);
        }
    }

    private static PcmSourceCache CreateCache(FakeDecoder decoder, int maxResidentBlocks = MaxResidentBlocks)
    {
        return new PcmSourceCache(decoder, SampleRate, BlockFrames, MarginFrames, maxResidentBlocks);
    }

    private static void RegisterSource(PcmSourceCache cache, ulong sourceId = 1UL, bool loop = true)
    {
        cache.Register(new PcmSourceRegistration(sourceId, "C:/fake/source.ogg", loop, 0L, 0.7f, "Fake"));
    }

    /// <summary>Runs the cache's main-thread step until the predicate holds (or the budget runs out).</summary>
    private static bool Drain(PcmSourceCache cache, System.Func<bool> predicate)
    {
        for (var attempt = 0; attempt < 500; attempt++)
        {
            cache.DrainCompletedWork();
            if (predicate())
            {
                return true;
            }

            Thread.Sleep(2);
        }

        cache.DrainCompletedWork();
        return predicate();
    }

    [Test]
    public void RegisteredSource_BecomesReadyAndResident()
    {
        var decoder = new FakeDecoder();
        var cache = CreateCache(decoder);
        RegisterSource(cache);
        var playheads = new FakePlayheads();
        playheads.Playheads[1UL] = 0d;

        // The experiment drives prefetch every frame; the first call lands before the metadata is in.
        Assert.IsTrue(Drain(cache, () => cache.Sources[0].IsReady), "metadata arrives first");
        cache.SchedulePrefetch(1d, playheads, 0L);
        Assert.IsTrue(Drain(cache, () => cache.Sources[0].Blocks.ContainsKey(0)), "the first block is decoded");

        var snapshot = cache.TakeSnapshot();
        Assert.IsTrue(snapshot.TryGetBlock(1UL, 10L, out var block));
        Assert.AreEqual(0, block.BlockIndex);
    }

    [Test]
    public void Prefetch_RequestsTheBlockAheadOfTheVoice()
    {
        var decoder = new FakeDecoder();
        var cache = CreateCache(decoder);
        RegisterSource(cache);
        var playheads = new FakePlayheads();

        // Near the end of block 0, so the block ahead (1) is inside the margin.
        playheads.Playheads[1UL] = BlockFrames - 1000d;
        Assert.IsTrue(Drain(cache, () => cache.Sources[0].IsReady));

        cache.SchedulePrefetch(1d, playheads, 0L);
        cache.SchedulePrefetch(1d, playheads, 0L);
        Assert.IsTrue(Drain(cache, () => cache.Sources[0].Blocks.ContainsKey(0) && cache.Sources[0].Blocks.ContainsKey(1)));

        Assert.AreEqual(1, decoder.DecodeCountOf(0), "a resident block is never decoded twice");
        Assert.AreEqual(1, decoder.DecodeCountOf(1));
        Assert.GreaterOrEqual(cache.Sources[0].DuplicateRequests, 1, "the second schedule sees the request in flight");
    }

    [Test]
    public void ResidentWindow_EvictsTheFarthestBlock()
    {
        var decoder = new FakeDecoder();
        var cache = CreateCache(decoder, maxResidentBlocks: 2);
        RegisterSource(cache);
        var playheads = new FakePlayheads();
        Assert.IsTrue(Drain(cache, () => cache.Sources[0].IsReady));

        // Walk the playhead forward one block at a time; the window keeps 2 blocks and drops the
        // one farthest from the reading voice.
        for (var blockIndex = 0; blockIndex <= 2; blockIndex++)
        {
            playheads.Playheads[1UL] = blockIndex * (double)BlockFrames;
            cache.SchedulePrefetch(1d, playheads, 0L);
            Assert.IsTrue(Drain(cache, () => cache.Sources[0].Blocks.ContainsKey(blockIndex)));
        }

        Assert.LessOrEqual(cache.Sources[0].Blocks.Count, 2, "the resident window is bounded");
        var snapshot = cache.TakeSnapshot();
        Assert.IsTrue(snapshot.TryGetBlock(1UL, 2L * BlockFrames, out _), "the block under the voice is resident");
    }

    [Test]
    public void MissingBlock_DegradesToSilenceInsteadOfStalling()
    {
        // A voice whose source is not in the snapshot at all: the mixer must output silence and
        // count the frames instead of waiting for data (degradation, not correction).
        var voices = new[]
        {
            new PcmVoice
            {
                VoiceId = 1UL,
                SourceId = 99UL,
                PlayheadFrames = 0d,
                Rate = 1d,
                Channels = 2,
                FrameCount = BlockFrames,
                Loop = true,
                Gain = 1f,
                Active = true
            }
        };

        var destination = new float[512 * 2];
        for (var index = 0; index < destination.Length; index++)
        {
            destination[index] = 1f;
        }

        PcmVoiceMixer.Mix(
            destination,
            2,
            voices,
            voices.Length,
            1d,
            PcmCacheSnapshot.Empty,
            false,
            0UL,
            null,
            out var missingFrames,
            out _);

        Assert.AreEqual(512, missingFrames, "every frame of the callback is counted as missing");
        for (var index = 0; index < destination.Length; index++)
        {
            Assert.AreEqual(0f, destination[index], "missing PCM degrades to silence");
        }

        Assert.IsFalse(PcmCacheSnapshot.Empty.TryGetBlock(99UL, 0L, out _));
    }
}
