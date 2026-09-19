using System;
using System.Collections.Generic;

public enum SoundEntityKind
{
    Bgm,
    CannonFire
}

/// <summary>
/// A deterministic description of a sound on the rewind timeline. It stores no
/// mutable playback cursor: source position is always derived from timeline time.
/// </summary>
public readonly struct SoundEntity
{
    public SoundEntity(ulong id, SoundEntityKind kind, ulong sourceId, long startTimelineSample, long sourceFrameCount, int sourceChannels, bool loop, float gain)
    {
        Id = id;
        Kind = kind;
        SourceId = sourceId;
        StartTimelineSample = startTimelineSample;
        SourceFrameCount = sourceFrameCount;
        SourceChannels = sourceChannels;
        Loop = loop;
        Gain = gain;
    }

    public ulong Id { get; }
    public SoundEntityKind Kind { get; }
    public ulong SourceId { get; }
    public long StartTimelineSample { get; }
    public long SourceFrameCount { get; }
    public int SourceChannels { get; }
    public bool Loop { get; }
    public float Gain { get; }

    public PcmStreamEvent ToPcmEvent() => new(Id, SourceId, StartTimelineSample, SourceFrameCount, SourceChannels, Loop, Gain);
}

/// <summary>Pure, Unity-independent construction of entities visible around a DSP timeline window.</summary>
public static class SoundEntityTimeline
{
    public const ulong BgmEntityId = 1UL;
    public const ulong CannonEntityIdBase = 0x100000000UL;

    public static SoundEntity[] Build(
        long timelineSample,
        int callbackFrames,
        int sampleRate,
        ulong bgmSourceId,
        long bgmFrameCount,
        int bgmChannels,
        float bgmGain,
        ulong cannonSourceId,
        long cannonFrameCount,
        int cannonChannels,
        float cannonGain,
        long cannonSpawnIntervalFrames,
        long publicationMarginFrames = 0L,
        bool generateDeterministicGrid = true,
        IReadOnlyList<SoundEntity> onDemandCannons = null)
    {
        var result = new List<SoundEntity>();
        if (bgmFrameCount > 0)
        {
            result.Add(new SoundEntity(BgmEntityId, SoundEntityKind.Bgm, bgmSourceId, 0L, bgmFrameCount, bgmChannels, true, bgmGain));
        }

        if (cannonFrameCount <= 0 || sampleRate <= 0)
        {
            return result.ToArray();
        }

        cannonSpawnIntervalFrames = Math.Max(1L, cannonSpawnIntervalFrames);
        // The mixer deliberately renders with a two-buffer safety lead. Publish
        // cannon entities across that complete lead plus the next callback so a
        // whole-second onset is present before the audio cursor reaches it.
        var publicationMargin = Math.Max(Math.Max(1, callbackFrames * 3), publicationMarginFrames);
        var windowStart = Math.Max(0L, timelineSample - publicationMargin);
        var windowEndExclusive = Math.Max(windowStart + 1L, timelineSample + publicationMargin + 1L);
        if (generateDeterministicGrid)
        {
            var firstEventIndex = Math.Max(1L, FloorDivide(windowStart - cannonFrameCount, cannonSpawnIntervalFrames) + 1L);
            var lastEventIndex = Math.Max(0L, FloorDivide(windowEndExclusive - 1L, cannonSpawnIntervalFrames));
            for (var eventIndex = firstEventIndex; eventIndex <= lastEventIndex; eventIndex++)
            {
                var start = eventIndex * cannonSpawnIntervalFrames;
                if (start >= windowEndExclusive || start + cannonFrameCount <= windowStart)
                {
                    continue;
                }

                // The start frame is the immutable identity of this timeline event.
                result.Add(new SoundEntity(CannonEntityIdBase + (ulong)start, SoundEntityKind.CannonFire, cannonSourceId, start, cannonFrameCount, cannonChannels, false, cannonGain));
            }
        }

        // On-demand shots are placed by the main thread relative to the audio cursor, so
        // they only need to be present while they overlap the published window.
        if (onDemandCannons != null)
        {
            for (var index = 0; index < onDemandCannons.Count; index++)
            {
                var entity = onDemandCannons[index];
                if (entity.StartTimelineSample >= windowEndExclusive ||
                    entity.StartTimelineSample + entity.SourceFrameCount <= windowStart)
                {
                    continue;
                }

                result.Add(entity);
            }
        }

        return result.ToArray();
    }

    private static long FloorDivide(long dividend, long divisor)
    {
        var quotient = dividend / divisor;
        var remainder = dividend % divisor;
        return remainder < 0 ? quotient - 1L : quotient;
    }
}
