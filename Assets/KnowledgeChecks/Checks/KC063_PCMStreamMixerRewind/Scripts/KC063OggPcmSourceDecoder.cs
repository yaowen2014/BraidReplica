/// <summary>
/// KC063's decoding backend for the production PCM cache: the file-only OGG reader, wrapped in the
/// cache's <see cref="IPcmSourceDecoder"/> seam. The cache itself stays decoder-agnostic, so the
/// streaming backend can change (A5) without touching the cache or the scheduler.
/// </summary>
public sealed class KC063OggPcmSourceDecoder : IPcmSourceDecoder
{
    public PcmSourceInfo ReadInfo(string path, int outputSampleRate)
    {
        var info = OggPcmChunkDecoder.ReadInfo(path, outputSampleRate);
        return new PcmSourceInfo(info.Channels, info.SourceSampleRate, info.OutputFrameCount);
    }

    public PcmCacheBlock DecodeBlock(
        string path,
        ulong sourceId,
        int blockIndex,
        long startOutputFrame,
        int outputFrameCount,
        int outputSampleRate)
    {
        return OggPcmChunkDecoder.DecodeBlock(path, sourceId, blockIndex, startOutputFrame, outputFrameCount, outputSampleRate);
    }
}
