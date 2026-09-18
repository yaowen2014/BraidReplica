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

                var sourceFrame = sound.Loop ? PositiveModulo(localFrame, sourceFrames) : (int)localFrame;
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

        var destinationSampleCount = frameCount * destinationChannels;
        for (var sampleIndex = 0; sampleIndex < destinationSampleCount; sampleIndex++)
        {
            destination[sampleIndex] = Clamp(destination[sampleIndex]);
        }

        return activeEventCount;
    }

    private static int PositiveModulo(long value, int modulo)
    {
        var result = value % modulo;
        return (int)(result < 0 ? result + modulo : result);
    }

    private static float Clamp(float value) => value < -1f ? -1f : value > 1f ? 1f : value;
}
