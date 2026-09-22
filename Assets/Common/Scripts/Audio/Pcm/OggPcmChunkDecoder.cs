using System;
using NVorbis;

public readonly struct OggPcmStreamInfo
{
    public OggPcmStreamInfo(int channels, int sourceSampleRate, long outputFrameCount)
    {
        Channels = channels;
        SourceSampleRate = sourceSampleRate;
        OutputFrameCount = outputFrameCount;
    }

    public int Channels { get; }
    public int SourceSampleRate { get; }
    public long OutputFrameCount { get; }
}

/// <summary>File-only OGG decoder. It deliberately contains no Unity API calls and is safe for Task.Run.</summary>
public static class OggPcmChunkDecoder
{
    public static OggPcmStreamInfo ReadInfo(string path, int outputSampleRate)
    {
        using var reader = new VorbisReader(path);
        var frames = ScaleFrameCount(reader.TotalSamples, reader.SampleRate, outputSampleRate);
        return new OggPcmStreamInfo(reader.Channels, reader.SampleRate, frames);
    }

    public static PcmCacheBlock DecodeBlock(string path, ulong sourceId, int blockIndex, long startOutputFrame, int outputFrameCount, int outputSampleRate)
    {
        using var reader = new VorbisReader(path);
        var channels = reader.Channels;
        var totalOutputFrames = ScaleFrameCount(reader.TotalSamples, reader.SampleRate, outputSampleRate);
        var framesToDecode = (int)Math.Max(0L, Math.Min(outputFrameCount, totalOutputFrames - startOutputFrame));
        if (framesToDecode == 0)
        {
            return new PcmCacheBlock(sourceId, blockIndex, startOutputFrame, channels, Array.Empty<float>());
        }

        if (reader.SampleRate == outputSampleRate)
        {
            reader.SamplePosition = startOutputFrame;
            var pcm = new float[framesToDecode * channels];
            ReadFully(reader, pcm);
            return new PcmCacheBlock(sourceId, blockIndex, startOutputFrame, channels, pcm);
        }

        var sourceStart = (long)Math.Floor(startOutputFrame * (double)reader.SampleRate / outputSampleRate);
        var sourceEnd = (long)Math.Ceiling((startOutputFrame + framesToDecode) * (double)reader.SampleRate / outputSampleRate) + 1L;
        var sourceFrames = (int)Math.Max(1L, Math.Min(reader.TotalSamples - sourceStart, sourceEnd - sourceStart));
        var source = new float[sourceFrames * channels];
        reader.SamplePosition = sourceStart;
        ReadFully(reader, source);
        var result = new float[framesToDecode * channels];
        var step = reader.SampleRate / (double)outputSampleRate;
        for (var outputFrame = 0; outputFrame < framesToDecode; outputFrame++)
        {
            var sourcePosition = (startOutputFrame + outputFrame) * step - sourceStart;
            var first = Math.Clamp((int)sourcePosition, 0, sourceFrames - 1);
            var second = Math.Min(first + 1, sourceFrames - 1);
            var blend = (float)(sourcePosition - Math.Floor(sourcePosition));
            for (var channel = 0; channel < channels; channel++)
            {
                var a = source[first * channels + channel];
                var b = source[second * channels + channel];
                result[outputFrame * channels + channel] = a + (b - a) * blend;
            }
        }

        return new PcmCacheBlock(sourceId, blockIndex, startOutputFrame, channels, result);
    }

    private static void ReadFully(VorbisReader reader, float[] destination)
    {
        var offset = 0;
        while (offset < destination.Length)
        {
            var read = reader.ReadSamples(destination, offset, destination.Length - offset);
            if (read <= 0)
            {
                break;
            }

            offset += read;
        }
    }

    private static long ScaleFrameCount(long sourceFrames, int sourceRate, int outputRate) =>
        sourceFrames <= 0 || sourceRate <= 0 || outputRate <= 0
            ? 0L
            : (long)Math.Ceiling(sourceFrames * (double)outputRate / sourceRate);
}
