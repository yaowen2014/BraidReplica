using System;

public readonly struct PcmStreamEvent
{
    public PcmStreamEvent(ulong eventId, ulong sourceId, long startSample, long sourceFrameCount, int sourceChannels, bool loop, float gain)
    {
        EventId = eventId;
        SourceId = sourceId;
        StartSample = startSample;
        SourceFrameCount = Math.Max(0L, sourceFrameCount);
        SourceChannels = Math.Max(1, sourceChannels);
        Loop = loop;
        Gain = gain;
    }

    public ulong EventId { get; }
    public ulong SourceId { get; }
    public long StartSample { get; }
    public long SourceFrameCount { get; }
    public int SourceChannels { get; }
    public bool Loop { get; }
    public float Gain { get; }
}

public sealed class PcmCacheBlock
{
    public PcmCacheBlock(ulong sourceId, int blockIndex, long startFrame, int channels, float[] samples)
    {
        SourceId = sourceId;
        BlockIndex = blockIndex;
        StartFrame = startFrame;
        Channels = Math.Max(1, channels);
        Samples = samples ?? Array.Empty<float>();
    }

    public ulong SourceId { get; }
    public int BlockIndex { get; }
    public long StartFrame { get; }
    public int Channels { get; }
    public float[] Samples { get; }
    public long FrameCount => Samples.Length / Channels;
    public long EndFrameExclusive => StartFrame + FrameCount;
    public bool Contains(long frame) => frame >= StartFrame && frame < EndFrameExclusive;
}

/// <summary>Published only by the main thread and read only by Unity's audio thread.</summary>
public sealed class PcmCacheSnapshot
{
    public static readonly PcmCacheSnapshot Empty = new(Array.Empty<PcmCacheBlock>());

    public PcmCacheSnapshot(PcmCacheBlock[] blocks)
    {
        Blocks = blocks ?? Array.Empty<PcmCacheBlock>();
    }

    public PcmCacheBlock[] Blocks { get; }

    public bool TryGetBlock(ulong sourceId, long sourceFrame, out PcmCacheBlock block)
    {
        for (var index = 0; index < Blocks.Length; index++)
        {
            var candidate = Blocks[index];
            if (candidate.SourceId == sourceId && candidate.Contains(sourceFrame))
            {
                block = candidate;
                return true;
            }
        }

        block = null;
        return false;
    }
}
