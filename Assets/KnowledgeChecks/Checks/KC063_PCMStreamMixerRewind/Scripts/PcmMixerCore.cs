using System;

public enum PcmPlaybackDirection
{
    Forward = 1,
    Reverse = -1
}

/// <summary>
/// Immutable description of one timeline-owned PCM event. The Samples array is
/// prepared on the main thread and is never mutated by the audio callback.
/// </summary>
public readonly struct PcmSoundEvent
{
    public PcmSoundEvent(
        ulong eventId,
        float[] samples,
        int sourceChannels,
        long startSample,
        bool loop,
        float gain,
        PcmPlaybackDirection direction)
    {
        EventId = eventId;
        Samples = samples ?? throw new ArgumentNullException(nameof(samples));
        SourceChannels = Math.Max(1, sourceChannels);
        StartSample = startSample;
        Loop = loop;
        Gain = gain;
        Direction = direction;
    }

    public ulong EventId { get; }
    public float[] Samples { get; }
    public int SourceChannels { get; }
    public long StartSample { get; }
    public bool Loop { get; }
    public float Gain { get; }
    public PcmPlaybackDirection Direction { get; }

    public int FrameCount => Samples.Length / SourceChannels;
}

/// <summary>
/// Allocation-free PCM mixing routine. It has no Unity API dependency so its
/// sample results can be checked by Editor tests and used on Unity's audio thread.
/// </summary>
public static class PcmMixerCore
{
    /// <summary>
    /// Mixes stream events from an immutable PCM cache. Missing source frames are
    /// deliberately silent; decoding and cache mutation never occur on the audio thread.
    /// </summary>
    public static int MixStreams(
        float[] destination,
        int destinationChannels,
        long timelineStartSample,
        int frameCount,
        PcmPlaybackDirection timelineDirection,
        PcmStreamEvent[] events,
        int eventCount,
        PcmCacheSnapshot cache,
        out int missingFrameCount)
    {
        return MixStreamsInternal(destination, destinationChannels, timelineStartSample, frameCount, timelineDirection, events, eventCount, cache, 0UL, out missingFrameCount);
    }

    /// <summary>
    /// Diagnostic variant of <see cref="MixStreams"/> that renders only one
    /// source. It is used to observe the cannon contribution without BGM
    /// samples obscuring its waveform.
    /// </summary>
    public static int MixStreamsForSource(
        float[] destination,
        int destinationChannels,
        long timelineStartSample,
        int frameCount,
        PcmPlaybackDirection timelineDirection,
        PcmStreamEvent[] events,
        int eventCount,
        PcmCacheSnapshot cache,
        ulong sourceId,
        out int missingFrameCount)
    {
        return MixStreamsInternal(destination, destinationChannels, timelineStartSample, frameCount, timelineDirection, events, eventCount, cache, sourceId, out missingFrameCount);
    }

    private static int MixStreamsInternal(
        float[] destination,
        int destinationChannels,
        long timelineStartSample,
        int frameCount,
        PcmPlaybackDirection timelineDirection,
        PcmStreamEvent[] events,
        int eventCount,
        PcmCacheSnapshot cache,
        ulong sourceIdFilter,
        out int missingFrameCount)
    {
        if (destination == null)
        {
            throw new ArgumentNullException(nameof(destination));
        }

        if (destinationChannels <= 0 || frameCount < 0 || destination.Length < frameCount * destinationChannels)
        {
            throw new ArgumentOutOfRangeException(nameof(destinationChannels));
        }

        Array.Clear(destination, 0, frameCount * destinationChannels);
        missingFrameCount = 0;
        if (events == null || eventCount <= 0 || frameCount == 0)
        {
            return 0;
        }

        cache ??= PcmCacheSnapshot.Empty;
        var clampedEventCount = Math.Min(eventCount, events.Length);
        var activeEventCount = 0;
        var direction = (int)timelineDirection;
        for (var eventIndex = 0; eventIndex < clampedEventCount; eventIndex++)
        {
            var sound = events[eventIndex];
            if (sound.SourceFrameCount <= 0 || (sourceIdFilter != 0UL && sound.SourceId != sourceIdFilter))
            {
                continue;
            }

            var mixedAnyFrame = false;
            for (var outputFrame = 0; outputFrame < frameCount; outputFrame++)
            {
                var timelineFrame = timelineStartSample + outputFrame * direction;
                var sourceFrame = timelineFrame - sound.StartSample;
                if (sourceFrame < 0 || (!sound.Loop && sourceFrame >= sound.SourceFrameCount))
                {
                    continue;
                }

                if (sound.Loop)
                {
                    sourceFrame = PositiveModulo(sourceFrame, sound.SourceFrameCount);
                }

                if (!cache.TryGetBlock(sound.SourceId, sourceFrame, out var block))
                {
                    missingFrameCount++;
                    continue;
                }

                var sourceOffset = (int)(sourceFrame - block.StartFrame) * block.Channels;
                var destinationOffset = outputFrame * destinationChannels;
                for (var channel = 0; channel < destinationChannels; channel++)
                {
                    var sourceChannel = block.Channels == 1 ? 0 : Math.Min(channel, block.Channels - 1);
                    destination[destinationOffset + channel] += block.Samples[sourceOffset + sourceChannel] * sound.Gain;
                }

                mixedAnyFrame = true;
            }

            if (mixedAnyFrame)
            {
                activeEventCount++;
            }
        }

        ClampDestination(destination, frameCount * destinationChannels);
        return activeEventCount;
    }

    public static int Mix(
        float[] destination,
        int destinationChannels,
        long timelineStartSample,
        int frameCount,
        PcmSoundEvent[] events,
        int eventCount)
    {
        if (destination == null)
        {
            throw new ArgumentNullException(nameof(destination));
        }

        if (destinationChannels <= 0 || frameCount < 0 || destination.Length < frameCount * destinationChannels)
        {
            throw new ArgumentOutOfRangeException(nameof(destinationChannels));
        }

        Array.Clear(destination, 0, frameCount * destinationChannels);
        if (events == null || eventCount <= 0 || frameCount == 0)
        {
            return 0;
        }

        var clampedEventCount = Math.Min(eventCount, events.Length);
        var activeEventCount = 0;
        for (var eventIndex = 0; eventIndex < clampedEventCount; eventIndex++)
        {
            var sound = events[eventIndex];
            var sourceFrames = sound.FrameCount;
            if (sourceFrames <= 0)
            {
                continue;
            }

            var mixedAnyFrame = false;
            for (var outputFrame = 0; outputFrame < frameCount; outputFrame++)
            {
                var localFrame = timelineStartSample + outputFrame - sound.StartSample;
                if (localFrame < 0 || (!sound.Loop && localFrame >= sourceFrames))
                {
                    continue;
                }

                var sourceFrame = sound.Loop ? (int)PositiveModulo(localFrame, sourceFrames) : (int)localFrame;
                if (sound.Direction == PcmPlaybackDirection.Reverse)
                {
                    sourceFrame = sourceFrames - 1 - sourceFrame;
                }

                var destinationOffset = outputFrame * destinationChannels;
                var sourceOffset = sourceFrame * sound.SourceChannels;
                for (var channel = 0; channel < destinationChannels; channel++)
                {
                    var sourceChannel = sound.SourceChannels == 1 ? 0 : Math.Min(channel, sound.SourceChannels - 1);
                    destination[destinationOffset + channel] += sound.Samples[sourceOffset + sourceChannel] * sound.Gain;
                }

                mixedAnyFrame = true;
            }

            if (mixedAnyFrame)
            {
                activeEventCount++;
            }
        }

        ClampDestination(destination, frameCount * destinationChannels);

        return activeEventCount;
    }

    private static void ClampDestination(float[] destination, int sampleCount)
    {
        for (var sampleIndex = 0; sampleIndex < sampleCount; sampleIndex++)
        {
            destination[sampleIndex] = Clamp(destination[sampleIndex]);
        }
    }

    private static long PositiveModulo(long value, long modulo)
    {
        var result = value % modulo;
        return result < 0 ? result + modulo : result;
    }

    private static float Clamp(float value) => value < -1f ? -1f : value > 1f ? 1f : value;
}
