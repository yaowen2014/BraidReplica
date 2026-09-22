/// <summary>
/// Production decoding backend for the PCM cache: the file-only OGG reader, wrapped in the cache's
/// <see cref="IPcmSourceDecoder"/> seam. Contains no Unity API calls, so the cache can decode blocks
/// on a worker thread (plan §3.2 / A5).
/// </summary>
public sealed class OggPcmSourceDecoder : IPcmSourceDecoder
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
