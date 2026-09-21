using System;

/// <summary>One decoded slice of a source, keyed by the source frame range it covers.</summary>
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

/// <summary>
/// The set of blocks the audio thread may read. Published only by the main thread as an
/// immutable snapshot and read only by the audio callback, so block replacement never
/// mutates memory the mixer is reading.
/// </summary>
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
