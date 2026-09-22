using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading.Tasks;

/// <summary>Decoded format of one source, expressed in output (device) frames.</summary>
public readonly struct PcmSourceInfo
{
    public PcmSourceInfo(int channels, int sourceSampleRate, long outputFrameCount)
    {
        Channels = Math.Max(1, channels);
        SourceSampleRate = Math.Max(0, sourceSampleRate);
        OutputFrameCount = Math.Max(0L, outputFrameCount);
    }

    public int Channels { get; }
    public int SourceSampleRate { get; }
    public long OutputFrameCount { get; }
}

/// <summary>
/// Decodes a compressed source into output-rate PCM blocks. Implemented by the platform decoder
/// (an OGG reader today); kept as an interface so the cache is testable without real audio files
/// and so the decoding backend can change without touching the cache.
/// </summary>
public interface IPcmSourceDecoder
{
    PcmSourceInfo ReadInfo(string path, int outputSampleRate);

    PcmCacheBlock DecodeBlock(
        string path,
        ulong sourceId,
        int blockIndex,
        long startOutputFrame,
        int outputFrameCount,
        int outputSampleRate);
}

/// <summary>Where a source's read position comes from: the live voice that is playing it.</summary>
public interface IPcmPlayheadSource
{
    bool TryGetSourcePlayhead(ulong sourceId, out double playheadFrames);
}

/// <summary>One streaming source registered with the cache.</summary>
public sealed class PcmSourceRegistration
{
    public PcmSourceRegistration(ulong sourceId, string path, bool loop, long startTimelineSample, float gain, string displayName = null)
    {
        SourceId = sourceId;
        Path = path ?? string.Empty;
        Loop = loop;
        StartTimelineSample = startTimelineSample;
        Gain = gain;
        DisplayName = string.IsNullOrWhiteSpace(displayName) ? path : displayName;
    }

    public ulong SourceId { get; }
    public string Path { get; }
    public bool Loop { get; }
    public long StartTimelineSample { get; }
    public float Gain { get; }
    public string DisplayName { get; }
}

/// <summary>Main-thread state for one registered source.</summary>
public sealed class PcmSourceRuntime
{
    public PcmSourceRuntime(PcmSourceRegistration registration)
    {
        Registration = registration;
    }

    public PcmSourceRegistration Registration { get; }
    public PcmSourceInfo Info { get; internal set; }
    public bool IsReady { get; internal set; }
    public string Error { get; internal set; }
    public Dictionary<int, PcmCacheBlock> Blocks { get; } = new Dictionary<int, PcmCacheBlock>();
    public HashSet<int> PendingBlocks { get; } = new HashSet<int>();
    public int DecodeRequests { get; internal set; }
    public int DuplicateRequests { get; internal set; }
    public int CompletedDecodes { get; internal set; }
    public long DecodeTicks { get; internal set; }

    /// <summary>Block the reading voice was last seen in; the resident window is measured from it.</summary>
    public int ReadingBlock { get; internal set; }

    public ulong SourceId => Registration.SourceId;
    public bool HasError => !string.IsNullOrEmpty(Error);
}

/// <summary>
/// Owns the PCM that is resident for playback: which blocks exist, which ones are being decoded,
/// and which one should be decoded next so the audio thread never runs off the end of a source.
///
/// The audio callback reads only immutable <see cref="PcmCacheSnapshot"/>s, so this class is free to
/// replace blocks on the main thread. Snapshots are rebuilt only when the resident set actually
/// changed, which keeps the steady-state main-thread path allocation-free (the KC063 experiment
/// rebuilt the snapshot every frame).
///
/// Prefetch follows the voices that are reading, not the timeline: the look-ahead margin is scaled
/// by the transport rate so a 5 second margin is still 5 seconds of audio at 8x rewind.
/// </summary>
public sealed class PcmSourceCache
{
    private readonly struct InfoResult
    {
        public InfoResult(PcmSourceRuntime runtime, PcmSourceInfo info, Exception error)
        {
            Runtime = runtime;
            Info = info;
            Error = error;
        }

        public PcmSourceRuntime Runtime { get; }
        public PcmSourceInfo Info { get; }
        public Exception Error { get; }
    }

    private readonly struct BlockResult
    {
        public BlockResult(PcmSourceRuntime runtime, int blockIndex, PcmCacheBlock block, long ticks, Exception error)
        {
            Runtime = runtime;
            BlockIndex = blockIndex;
            Block = block;
            Ticks = ticks;
            Error = error;
        }

        public PcmSourceRuntime Runtime { get; }
        public int BlockIndex { get; }
        public PcmCacheBlock Block { get; }
        public long Ticks { get; }
        public Exception Error { get; }
    }

    private readonly IPcmSourceDecoder decoder;
    private readonly int blockFrames;
    private readonly int prefetchMarginFrames;
    private readonly int maxResidentBlocks;
    private readonly List<PcmSourceRuntime> sources = new();
    private readonly List<string> loadMessages = new();
    private readonly List<PcmCacheBlock> residentBlocks = new();
    private readonly List<PcmCacheBlock> snapshotBlocks = new();
    private readonly ConcurrentQueue<InfoResult> completedInfo = new();
    private readonly ConcurrentQueue<BlockResult> completedBlocks = new();
    private PcmCacheSnapshot snapshot = PcmCacheSnapshot.Empty;
    private bool snapshotDirty = true;

    public PcmSourceCache(IPcmSourceDecoder decoder, int outputSampleRate, int blockFrames, int prefetchMarginFrames, int maxResidentBlocks)
    {
        this.decoder = decoder ?? throw new ArgumentNullException(nameof(decoder));
        OutputSampleRate = Math.Max(1, outputSampleRate);
        this.blockFrames = Math.Max(1, blockFrames);
        this.prefetchMarginFrames = Math.Max(1, prefetchMarginFrames);
        this.maxResidentBlocks = Math.Max(2, maxResidentBlocks);
    }

    public int OutputSampleRate { get; }
    public int BlockFrames => blockFrames;
    public int MaxResidentBlocks => maxResidentBlocks;
    public IReadOnlyList<PcmSourceRuntime> Sources => sources;
    public IReadOnlyList<string> LoadMessages => loadMessages;

    public int DecodeRequestCount
    {
        get
        {
            var total = 0;
            for (var index = 0; index < sources.Count; index++)
            {
                total += sources[index].DecodeRequests;
            }

            return total;
        }
    }

    public int DuplicateRequestCount
    {
        get
        {
            var total = 0;
            for (var index = 0; index < sources.Count; index++)
            {
                total += sources[index].DuplicateRequests;
            }

            return total;
        }
    }

    public double AverageDecodeMilliseconds
    {
        get
        {
            var completed = 0;
            var ticks = 0L;
            for (var index = 0; index < sources.Count; index++)
            {
                completed += sources[index].CompletedDecodes;
                ticks += sources[index].DecodeTicks;
            }

            return completed == 0 ? 0d : ticks * 1000d / System.Diagnostics.Stopwatch.Frequency / completed;
        }
    }

    /// <summary>Registers a streaming source and starts reading its metadata off the main thread.</summary>
    public PcmSourceRuntime Register(in PcmSourceRegistration registration)
    {
        var runtime = new PcmSourceRuntime(registration);
        sources.Add(runtime);
        var path = registration.Path;
        var rate = OutputSampleRate;
        Task.Run(() =>
        {
            try
            {
                completedInfo.Enqueue(new InfoResult(runtime, decoder.ReadInfo(path, rate), null));
            }
            catch (Exception exception)
            {
                completedInfo.Enqueue(new InfoResult(runtime, default, exception));
            }
        });

        return runtime;
    }

    /// <summary>Keeps a decoded block resident outside the streaming sources (one-shot sounds).</summary>
    public void AddResidentBlock(PcmCacheBlock block)
    {
        if (block == null)
        {
            return;
        }

        residentBlocks.Add(block);
        snapshotDirty = true;
    }

    /// <summary>Adds a line to the load summary shown by diagnostics (e.g. a caller's own asset).</summary>
    public void AddLoadMessage(string message)
    {
        if (!string.IsNullOrEmpty(message))
        {
            loadMessages.Add(message);
        }
    }

    public void Clear()
    {
        sources.Clear();
        residentBlocks.Clear();
        loadMessages.Clear();
        snapshotBlocks.Clear();
        while (completedInfo.TryDequeue(out _))
        {
        }

        while (completedBlocks.TryDequeue(out _))
        {
        }

        snapshot = PcmCacheSnapshot.Empty;
        snapshotDirty = true;
    }

    /// <summary>Applies finished decodes. Call once per main-thread frame.</summary>
    public void DrainCompletedWork()
    {
        while (completedInfo.TryDequeue(out var info))
        {
            if (!sources.Contains(info.Runtime))
            {
                continue;
            }

            if (info.Error != null)
            {
                info.Runtime.Error = info.Error.Message;
                loadMessages.Add($"{info.Runtime.Registration.DisplayName}: metadata failed - {info.Error.Message}");
                continue;
            }

            info.Runtime.Info = info.Info;
            info.Runtime.IsReady = info.Info.OutputFrameCount > 0L;
            if (!info.Runtime.IsReady)
            {
                info.Runtime.Error = "source has no decoded PCM frames";
                continue;
            }

            loadMessages.Add(
                $"{info.Runtime.Registration.DisplayName}: {info.Info.SourceSampleRate} Hz / {info.Info.Channels} ch, " +
                $"{info.Info.OutputFrameCount / (double)OutputSampleRate:F2}s");
        }

        while (completedBlocks.TryDequeue(out var block))
        {
            if (!sources.Contains(block.Runtime))
            {
                continue;
            }

            block.Runtime.PendingBlocks.Remove(block.BlockIndex);
            if (block.Error != null)
            {
                block.Runtime.Error = block.Error.Message;
                loadMessages.Add($"{block.Runtime.Registration.DisplayName}: block {block.BlockIndex} failed - {block.Error.Message}");
                continue;
            }

            block.Runtime.DecodeTicks += block.Ticks;
            block.Runtime.CompletedDecodes++;
            block.Runtime.Blocks[block.BlockIndex] = block.Block;
            snapshotDirty = true;
            TrimResidentWindow(block.Runtime);
        }
    }

    /// <summary>
    /// Requests whatever the reading voices are about to need: the block they are in and the block
    /// ahead of them (which wraps at the end for looping sources).
    /// </summary>
    public void SchedulePrefetch(double transportRate, IPcmPlayheadSource playheads, long publishedTimelineSample)
    {
        if (playheads == null)
        {
            return;
        }

        var direction = transportRate < 0d ? -1 : 1;
        var marginFrames = (long)Math.Round(prefetchMarginFrames * Math.Max(1d, Math.Abs(transportRate)));
        for (var index = 0; index < sources.Count; index++)
        {
            var source = sources[index];
            if (!source.IsReady || source.HasError)
            {
                continue;
            }

            var frameCount = source.Info.OutputFrameCount;
            var sourceFrame = ResolvePlayheadFrame(source, frameCount, playheads, publishedTimelineSample);
            if (sourceFrame < 0L || sourceFrame >= frameCount)
            {
                continue;
            }

            var currentBlock = (int)(sourceFrame / blockFrames);
            source.ReadingBlock = currentBlock;
            var blockCount = Math.Max(1, (int)Math.Ceiling(frameCount / (double)blockFrames));
            var adjacentBlock = direction > 0 ? currentBlock + 1 : currentBlock - 1;
            adjacentBlock = source.Registration.Loop
                ? (int)WrapFrame(adjacentBlock, blockCount)
                : Math.Clamp(adjacentBlock, 0, blockCount - 1);

            RequestBlock(source, currentBlock, currentBlock);
            var distance = direction > 0
                ? (currentBlock + 1L) * blockFrames - sourceFrame
                : sourceFrame - currentBlock * (long)blockFrames;
            if (distance <= marginFrames || !source.Blocks.ContainsKey(adjacentBlock))
            {
                RequestBlock(source, adjacentBlock, currentBlock);
            }
        }
    }

    /// <summary>
    /// Snapshot for the audio thread. Only rebuilt when a block was added or the source set changed,
    /// so the steady-state cost is a boolean check.
    /// </summary>
    public PcmCacheSnapshot TakeSnapshot()
    {
        if (!snapshotDirty)
        {
            return snapshot;
        }

        snapshotBlocks.Clear();
        for (var index = 0; index < sources.Count; index++)
        {
            foreach (var block in sources[index].Blocks.Values)
            {
                snapshotBlocks.Add(block);
            }
        }

        for (var index = 0; index < residentBlocks.Count; index++)
        {
            snapshotBlocks.Add(residentBlocks[index]);
        }

        snapshot = snapshotBlocks.Count == 0
            ? PcmCacheSnapshot.Empty
            : new PcmCacheSnapshot(snapshotBlocks.ToArray());
        snapshotDirty = false;
        return snapshot;
    }

    private long ResolvePlayheadFrame(PcmSourceRuntime source, long frameCount, IPcmPlayheadSource playheads, long publishedTimelineSample)
    {
        if (playheads.TryGetSourcePlayhead(source.SourceId, out var playhead))
        {
            return WrapFrame((long)Math.Floor(playhead), frameCount, source.Registration.Loop);
        }

        var localFrame = publishedTimelineSample - source.Registration.StartTimelineSample;
        return localFrame < 0L ? -1L : WrapFrame(localFrame, frameCount, source.Registration.Loop);
    }

    private static long WrapFrame(long frame, long frameCount, bool loop)
    {
        if (loop)
        {
            return WrapFrame(frame, frameCount);
        }

        return frame < 0L || frame >= frameCount ? -1L : frame;
    }

    private static long WrapFrame(long value, long modulo)
    {
        var result = value % modulo;
        return result < 0L ? result + modulo : result;
    }

    private void RequestBlock(PcmSourceRuntime source, int blockIndex, int currentBlock)
    {
        if (source.Blocks.ContainsKey(blockIndex))
        {
            return;
        }

        if (source.PendingBlocks.Contains(blockIndex))
        {
            source.DuplicateRequests++;
            return;
        }

        if (source.Blocks.Count >= maxResidentBlocks)
        {
            var victim = FindEvictionCandidate(source.Blocks, currentBlock);
            if (victim == currentBlock && source.Blocks.Count > 1)
            {
                return;
            }

            source.Blocks.Remove(victim);
            snapshotDirty = true;
        }

        source.PendingBlocks.Add(blockIndex);
        source.DecodeRequests++;
        var path = source.Registration.Path;
        var sourceId = source.SourceId;
        var startFrame = blockIndex * (long)blockFrames;
        var frameCount = blockFrames;
        var rate = OutputSampleRate;
        Task.Run(() =>
        {
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                var block = decoder.DecodeBlock(path, sourceId, blockIndex, startFrame, frameCount, rate);
                stopwatch.Stop();
                completedBlocks.Enqueue(new BlockResult(source, blockIndex, block, stopwatch.ElapsedTicks, null));
            }
            catch (Exception exception)
            {
                stopwatch.Stop();
                completedBlocks.Enqueue(new BlockResult(source, blockIndex, null, stopwatch.ElapsedTicks, exception));
            }
        });
    }

    private static int FindEvictionCandidate(Dictionary<int, PcmCacheBlock> blocks, int currentBlock)
    {
        var victim = 0;
        var worstDistance = -1;
        foreach (var index in blocks.Keys)
        {
            if (index == currentBlock)
            {
                continue;
            }

            var distance = Math.Abs(index - currentBlock);
            if (distance > worstDistance)
            {
                worstDistance = distance;
                victim = index;
            }
        }

        return victim;
    }

    /// <summary>
    /// Keeps the resident set inside the budget after a decode lands. Eviction also happens when a
    /// block is requested, but two decodes can be in flight at once, so the window is enforced again
    /// here instead of assuming the earlier check was the last word.
    /// </summary>
    private void TrimResidentWindow(PcmSourceRuntime source)
    {
        while (source.Blocks.Count > maxResidentBlocks)
        {
            var victim = FindEvictionCandidate(source.Blocks, source.ReadingBlock);
            if (victim == source.ReadingBlock || !source.Blocks.Remove(victim))
            {
                break;
            }

            snapshotDirty = true;
        }
    }
}
