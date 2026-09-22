public enum SoundEntityKind
{
    Bgm,
    CannonFire,
    /// <summary>One-shot gameplay sound effect registered by the production audio service (plan B1).</summary>
    Sfx
}

/// <summary>
/// A deterministic description of a sound on the rewind timeline: where it starts, which source
/// it reads, how long that source is and how loud it is. It stores no playback cursor — the
/// cursor lives in the audio thread's voice table and the source position is always derived
/// from timeline time.
/// </summary>
public readonly struct SoundEntity
{
    public SoundEntity(
        ulong id,
        SoundEntityKind kind,
        ulong sourceId,
        long startTimelineSample,
        long sourceFrameCount,
        int sourceChannels,
        bool loop,
        float gain,
        int priority = 0,
        float gainLeft = -1f,
        float gainRight = -1f)
    {
        Id = id;
        Kind = kind;
        SourceId = sourceId;
        StartTimelineSample = startTimelineSample;
        SourceFrameCount = sourceFrameCount;
        SourceChannels = sourceChannels;
        Loop = loop;
        Gain = gain;
        Priority = priority;
        GainLeft = gainLeft;
        GainRight = gainRight;
    }

    public ulong Id { get; }
    public SoundEntityKind Kind { get; }
    public ulong SourceId { get; }
    public long StartTimelineSample { get; }
    public long SourceFrameCount { get; }
    public int SourceChannels { get; }
    public bool Loop { get; }
    public float Gain { get; }
    /// <summary>
    /// Preemption weight used by the voice table (plan B0). Sound effects use the default; BGM is
    /// registered with <see cref="SoundEntityTimeline.BgmPriority"/> so it is never stolen.
    /// </summary>
    public int Priority { get; }
    /// <summary>Per-channel gains frozen at trigger time; negative means "use <see cref="Gain"/>".</summary>
    public float GainLeft { get; }
    public float GainRight { get; }
}

/// <summary>
/// Pure, Unity-independent timeline predicates. The main thread uses them to answer
/// "which events should be audible at this timeline position?", which is the only question
/// the voice model ever asks of the timeline.
/// </summary>
public static class SoundEntityTimeline
{
    public const ulong BgmEntityId = 1UL;
    public const ulong CannonEntityIdBase = 0x100000000UL;

    /// <summary>Highest weight in the voice table: nothing may preempt the BGM voice.</summary>
    public const int BgmPriority = int.MaxValue;

    /// <summary>True while the event's timeline interval contains <paramref name="timelineSample"/>.</summary>
    public static bool IsActiveAt(in SoundEntity entity, long timelineSample)
    {
        if (timelineSample < entity.StartTimelineSample)
        {
            return false;
        }

        // A looping source is audible from its start until it is stopped, forever.
        return entity.Loop || timelineSample < entity.StartTimelineSample + entity.SourceFrameCount;
    }
}
