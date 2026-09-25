using System;
using System.Collections.Generic;

/// <summary>
/// The voice output a scheduler publishes commands to. Implemented by the production output
/// component; faked in Edit tests. The scheduler never touches Unity, so the interface is the only
/// thing that ties it to the audio thread's voice table.
/// </summary>
public interface IPcmVoiceOutput
{
    /// <summary>Queues one voice command. False means the ring is full and the caller must retry.</summary>
    bool TryEnqueueVoiceCommand(in PcmVoiceCommand command);

    /// <summary>Reads the playhead the audio thread currently has for a voice (advisory).</summary>
    bool TryGetVoicePlayhead(ulong voiceId, out double playheadFrames);
}

/// <summary>Main-thread bookkeeping for one live voice. The playhead itself lives on the audio thread.</summary>
public sealed class PcmVoiceBinding
{
    public ulong VoiceId;
    public double Rate = 1d;
    public double BoundAtSeconds;
    public double SmoothedDriftFrames;
    public double SeekSettleUntilSeconds;
    /// <summary>Last per-channel gain sent to the voice; used to throttle SetGain (plan B0).</summary>
    public float GainLeft = -1f;
    public float GainRight = -1f;
}

/// <summary>
/// Turns "what should be audible at this timeline position" into voice commands.
///
/// This is the production scheduler: the event log, the voice bindings and the drift controller. It
/// is pure logic — the clock (<c>nowSeconds</c> / <c>deltaSeconds</c>), the sample rate and the
/// transport rate are passed in, and commands go out through <see cref="IPcmVoiceOutput"/>, so the
/// whole active-set / drift / restart behaviour can be unit-tested without an audio device.
///
/// Steady state never repositions a voice: a voice that drifts is bent back by a rate correction
/// (imperceptible, ~1.5% ceiling) and only a transport change or a large sustained drift is
/// answered with a seek, because a seek is audible.
/// </summary>
public sealed class PcmVoiceScheduler : IPcmPlayheadSource
{
    /// <summary>Rough per-record footprint used to turn the memory budget into a record count.</summary>
    public const int EventRecordBytes = 64;

    /// <summary>
    /// Memory budget for the retained event log (plan 3.11 / B1). The log has no time limit: it keeps
    /// whatever fits, and reclaims the oldest records once it does not. 4 MiB covers a 60 minute level
    /// at roughly 18 events per second.
    /// </summary>
    public const long DefaultEventLogMemoryBudgetBytes = 4L * 1024L * 1024L;

    /// <summary>Last-resort drift bound. A re-seek repositions the stream and is audible.</summary>
    public const double DefaultDriftSeekThresholdSeconds = 20d;

    /// <summary>
    /// Drift controller time constant: the rate is bent by <c>drift / (T × transport)</c> so the
    /// offset decays with time constant T without ever moving the playhead.
    /// </summary>
    public const double DefaultChaseTimeConstantSeconds = 2d;

    /// <summary>Rate correction ceiling. 1.5% is about 26 cents: inaudible inside a game mix.</summary>
    public const double DefaultMaxChaseRateDeviation = 0.015d;

    /// <summary>Smallest rate change worth a command (0.1% ≈ 1.7 cents).</summary>
    public const double DefaultChaseRateEpsilon = 0.001d;

    /// <summary>Below this the transport is treated as stopped, so the correction uses a forward sign.</summary>
    public const double DefaultMinimumTransportMagnitude = 0.05d;

    /// <summary>
    /// How long a voice is left alone after a seek. The audio thread republishes its playhead once
    /// per callback, so seeking on the very next frame would read the pre-seek position and fire
    /// another seek: a storm that turns into a stream of audible jumps.
    /// </summary>
    public const double DefaultSeekSettleSeconds = 0.5d;

    /// <summary>
    /// Low-pass time constant for the measured drift. The timeline advances in whole fixed frames
    /// while the playhead is continuous, so a raw drift reading is a sawtooth; smoothing leaves only
    /// the real offset.
    /// </summary>
    public const double DefaultDriftSmoothingSeconds = 0.5d;

    /// <summary>
    /// How long a bound voice may stay missing from the audio thread before it is re-issued. Longer
    /// than one DSP callback, so a voice that was just started is not restarted.
    /// </summary>
    public const double DefaultVoiceStartGraceSeconds = 0.5d;

    private readonly List<SoundEntity> eventLog = new();
    private readonly Dictionary<ulong, PcmVoiceBinding> voiceBindings = new();
    private readonly double chaseTimeConstantSeconds;
    private readonly double maxChaseRateDeviation;
    private readonly double chaseRateEpsilon;
    private readonly double minimumTransportMagnitude;
    private readonly double driftSeekThresholdSeconds;
    private readonly double seekSettleSeconds;
    private readonly double driftSmoothingSeconds;
    private readonly double voiceStartGraceSeconds;

    private IPcmVoiceOutput output;
    private long eventLogMemoryBudgetBytes = DefaultEventLogMemoryBudgetBytes;
    private long reclaimedEventCount;
    private int memoryBudgetWarningCount;
    private long lastAbsoluteTimelineSample;
    private bool hasLastAbsoluteTimelineSample;
    private int lastSampleRate;
    private bool timelineAdvancing;
    private ulong nextVoiceId = 1UL;
    private bool bgmRegistered;
    private SoundEntity bgmEntity;
    private double lastBgmDriftFrames;

    public PcmVoiceScheduler(
        double driftSeekThresholdSeconds = DefaultDriftSeekThresholdSeconds,
        double chaseTimeConstantSeconds = DefaultChaseTimeConstantSeconds,
        double maxChaseRateDeviation = DefaultMaxChaseRateDeviation,
        double chaseRateEpsilon = DefaultChaseRateEpsilon,
        double minimumTransportMagnitude = DefaultMinimumTransportMagnitude,
        double seekSettleSeconds = DefaultSeekSettleSeconds,
        double driftSmoothingSeconds = DefaultDriftSmoothingSeconds,
        double voiceStartGraceSeconds = DefaultVoiceStartGraceSeconds)
    {
        this.driftSeekThresholdSeconds = Math.Max(0d, driftSeekThresholdSeconds);
        this.chaseTimeConstantSeconds = Math.Max(0.001d, chaseTimeConstantSeconds);
        this.maxChaseRateDeviation = Math.Max(0d, maxChaseRateDeviation);
        this.chaseRateEpsilon = Math.Max(0d, chaseRateEpsilon);
        this.minimumTransportMagnitude = Math.Max(0d, minimumTransportMagnitude);
        this.seekSettleSeconds = Math.Max(0d, seekSettleSeconds);
        this.driftSmoothingSeconds = Math.Max(0.001d, driftSmoothingSeconds);
        this.voiceStartGraceSeconds = Math.Max(0d, voiceStartGraceSeconds);
    }

    /// <summary>Drift bound in frames; exposed so diagnostics can show the threshold in seconds.</summary>
    public double DriftSeekThresholdSeconds => driftSeekThresholdSeconds;

    /// <summary>Memory budget for the retained event log. Records are reclaimed oldest-first when exceeded.</summary>
    public long EventLogMemoryBudgetBytes
    {
        get => eventLogMemoryBudgetBytes;
        set => eventLogMemoryBudgetBytes = Math.Max(EventRecordBytes, value);
    }

    /// <summary>Records dropped because the budget was exceeded. A level should normally stay at zero.</summary>
    public long ReclaimedEventCount => reclaimedEventCount;

    /// <summary>How often the budget warning fired (once per exceeded window).</summary>
    public int MemoryBudgetWarningCount => memoryBudgetWarningCount;

    /// <summary>Approximate bytes the retained event log occupies.</summary>
    public long RetainedEventBytes => (long)eventLog.Count * EventRecordBytes;

    public bool HasBgm => bgmRegistered;
    public int EventCount => eventLog.Count;
    public int BindingCount => voiceBindings.Count;
    public long StartedVoiceCount { get; private set; }
    public long StoppedVoiceCount { get; private set; }
    public long RestartedVoiceCount { get; private set; }
    public long TransportSeekCount { get; private set; }
    public long DriftSeekCount { get; private set; }
    public double LastBgmDriftFrames => lastBgmDriftFrames;

    /// <summary>Rate the drift controller currently asks the BGM voice to run at (1 = nominal).</summary>
    public double BgmRate => bgmRegistered && voiceBindings.TryGetValue(bgmEntity.Id, out var binding) ? binding.Rate : 1d;

    /// <summary>BGM entity, valid once <see cref="HasBgm"/> is true.</summary>
    public SoundEntity BgmEntity => bgmEntity;

    /// <summary>
    /// Longest remaining playback time of any active non-BGM event, in seconds (0 when nothing is
    /// pending). Level transitions use it to let in-flight sounds finish before the scene is torn
    /// down — cutting a one-shot mid-clip is an audible click.
    /// </summary>
    public double GetLongestActiveSfxRemainingSeconds()
    {
        if (!hasLastAbsoluteTimelineSample || lastSampleRate <= 0)
        {
            return 0d;
        }

        var longest = 0d;
        for (var index = 0; index < eventLog.Count; index++)
        {
            var entity = eventLog[index];
            if (entity.Loop || entity.Kind == SoundEntityKind.Bgm)
            {
                continue;
            }

            if (!SoundEntityTimeline.IsActiveAt(entity, lastAbsoluteTimelineSample))
            {
                continue;
            }

            var remaining = (entity.StartTimelineSample + entity.SourceFrameCount - lastAbsoluteTimelineSample) /
                            (double)lastSampleRate;
            if (remaining > longest)
            {
                longest = remaining;
            }
        }

        return longest;
    }

    public void Configure(IPcmVoiceOutput voiceOutput) => output = voiceOutput;

    /// <summary>Forgets every event and binding. Called when the level/stream restarts.</summary>
    public void Reset()
    {
        eventLog.Clear();
        voiceBindings.Clear();
        reclaimedEventCount = 0L;
        memoryBudgetWarningCount = 0;
        hasLastAbsoluteTimelineSample = false;
        nextVoiceId = 1UL;
        bgmRegistered = false;
        bgmEntity = default;
        lastBgmDriftFrames = 0d;
        StartedVoiceCount = 0L;
        StoppedVoiceCount = 0L;
        RestartedVoiceCount = 0L;
        TransportSeekCount = 0L;
        DriftSeekCount = 0L;
    }

    /// <summary>Appends a one-shot event and returns it with its assigned id.</summary>
    public SoundEntity Add(
        SoundEntityKind kind,
        ulong sourceId,
        long startTimelineSample,
        long frameCount,
        int channels,
        bool loop,
        float gain,
        int priority = 0,
        float gainLeft = -1f,
        float gainRight = -1f)
    {
        // Deterministic id from (source, start sample): re-adding the same logical event after a
        // branch rebuilds the identical record instead of a duplicate one (plan 3.11, beta).
        var id = DeriveEventId(sourceId, Math.Max(0L, startTimelineSample));
        if (ContainsEvent(id))
        {
            return FindEvent(id);
        }

        var entity = new SoundEntity(
            id,
            kind,
            sourceId,
            Math.Max(0L, startTimelineSample),
            frameCount,
            Math.Max(1, channels),
            loop,
            gain,
            priority,
            gainLeft,
            gainRight);
        eventLog.Add(entity);
        EnforceMemoryBudget();
        return entity;
    }

    /// <summary>Id derived from the source and its start position, so it is stable across branches.</summary>
    public static ulong DeriveEventId(ulong sourceId, long startTimelineSample)
    {
        unchecked
        {
            var hash = 1469598103934665603UL;
            hash = (hash ^ sourceId) * 1099511628211UL;
            hash = (hash ^ (ulong)startTimelineSample) * 1099511628211UL;
            return hash == 0UL ? 1UL : hash;
        }
    }

    private bool ContainsEvent(ulong id)
    {
        for (var index = eventLog.Count - 1; index >= 0; index--)
        {
            if (eventLog[index].Id == id)
            {
                return true;
            }

            // The log is sorted by start position, so once we walk past the same start we can stop.
            if (eventLog[index].Id < id && index < eventLog.Count - 1)
            {
                break;
            }
        }

        return false;
    }

    private SoundEntity FindEvent(ulong id)
    {
        for (var index = 0; index < eventLog.Count; index++)
        {
            if (eventLog[index].Id == id)
            {
                return eventLog[index];
            }
        }

        return default;
    }

    /// <summary>
    /// Reclaims the oldest records when the log outgrows its budget (plan 3.11 / B1): voices still
    /// bound to a reclaimed record are stopped first, and the oldest 10% is dropped in one pass so
    /// the cost is amortised instead of paid every Add.
    /// </summary>
    private void EnforceMemoryBudget()
    {
        if (RetainedEventBytes <= eventLogMemoryBudgetBytes)
        {
            return;
        }

        var target = eventLogMemoryBudgetBytes * 9L / 10L / EventRecordBytes;
        var removeCount = 0;
        while (removeCount < eventLog.Count && eventLog.Count - removeCount > target)
        {
            var entity = eventLog[removeCount];
            if (voiceBindings.TryGetValue(entity.Id, out var binding))
            {
                if (output == null || !output.TryEnqueueVoiceCommand(new PcmVoiceCommand(PcmVoiceCommandKind.Stop, binding.VoiceId)))
                {
                    break;
                }

                voiceBindings.Remove(entity.Id);
                StoppedVoiceCount++;
            }

            removeCount++;
        }

        if (removeCount > 0)
        {
            eventLog.RemoveRange(0, removeCount);
            reclaimedEventCount += removeCount;
            memoryBudgetWarningCount++;
            UnityEngine.Debug.LogWarning(
                $"[PcmVoiceScheduler] event log exceeded its {eventLogMemoryBudgetBytes / (1024f * 1024f):F1} MiB budget: " +
                $"reclaimed {removeCount} oldest records, {RetainedEventBytes / (1024f * 1024f):F2} MiB retained. " +
                "Leave and re-enter the level to recover the full history.");
        }
    }

    /// <summary>Registers the single always-present looping BGM event.</summary>
    public void RegisterBgm(in SoundEntity entity)
    {
        bgmEntity = entity;
        bgmRegistered = true;
    }

    /// <summary>True when the given entity is audible at the given absolute timeline sample.</summary>
    public bool IsActive(in SoundEntity entity, long timelineSample) => SoundEntityTimeline.IsActiveAt(entity, timelineSample);

    /// <summary>Number of audible events (BGM included) at the given timeline sample.</summary>
    public int CountActive(long timelineSample)
    {
        var count = bgmRegistered && SoundEntityTimeline.IsActiveAt(bgmEntity, timelineSample) ? 1 : 0;
        for (var index = 0; index < eventLog.Count; index++)
        {
            if (SoundEntityTimeline.IsActiveAt(eventLog[index], timelineSample))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Retained one-shot events of one kind. Replaces the LINQ the experiment used to run.</summary>
    public int CountRetainedEvents(SoundEntityKind kind)
    {
        var count = 0;
        for (var index = 0; index < eventLog.Count; index++)
        {
            if (eventLog[index].Kind == kind)
            {
                count++;
            }
        }

        return count;
    }

    public bool TryGetBinding(ulong entityId, out PcmVoiceBinding binding) => voiceBindings.TryGetValue(entityId, out binding);

    /// <summary>
    /// Retargets a live voice's gain/pan, throttled: a command is only queued when at least one
    /// channel moved by more than <paramref name="epsilon"/> (plan B0 / §3.8). Returns true when a
    /// command was queued.
    /// </summary>
    public bool TryUpdateVoiceGain(ulong entityId, float gain, float gainLeft, float gainRight, float epsilon)
    {
        if (output == null || !voiceBindings.TryGetValue(entityId, out var binding))
        {
            return false;
        }

        var threshold = Math.Max(0f, epsilon);
        if (binding.GainLeft >= 0f && binding.GainRight >= 0f &&
            Math.Abs(binding.GainLeft - gainLeft) <= threshold &&
            Math.Abs(binding.GainRight - gainRight) <= threshold)
        {
            return false;
        }

        if (!output.TryEnqueueVoiceCommand(new PcmVoiceCommand(
                PcmVoiceCommandKind.SetGain,
                binding.VoiceId,
                gain: gain,
                gainLeft: gainLeft,
                gainRight: gainRight)))
        {
            // Ring full: keep the previous values so the next frame retries.
            return false;
        }

        binding.GainLeft = gainLeft;
        binding.GainRight = gainRight;
        return true;
    }

    /// <summary>
    /// Playhead of whichever live voice is playing the given source, used to decide which PCM block
    /// a stream should prefetch next.
    /// </summary>
    public bool TryGetSourcePlayhead(ulong sourceId, out double playheadFrames)
    {
        playheadFrames = 0d;
        if (output == null)
        {
            return false;
        }

        for (var index = 0; index < eventLog.Count; index++)
        {
            var entity = eventLog[index];
            if (entity.SourceId != sourceId || !voiceBindings.TryGetValue(entity.Id, out var binding))
            {
                continue;
            }

            if (output.TryGetVoicePlayhead(binding.VoiceId, out playheadFrames))
            {
                return true;
            }
        }

        if (bgmRegistered && bgmEntity.SourceId == sourceId &&
            voiceBindings.TryGetValue(bgmEntity.Id, out var bgmBinding) &&
            output.TryGetVoicePlayhead(bgmBinding.VoiceId, out playheadFrames))
        {
            return true;
        }

        return false;
    }

    /// <summary>
    /// One main-thread step: prune, then decide Start / Stop / Seek / SetRate for every event.
    /// </summary>
    /// <param name="absoluteTimelineSample">Scheduling clock: events and seeks use this.</param>
    /// <param name="continuousTimelineSample">Jump-free clock: drift is measured against this.</param>
    /// <param name="transportChanged">True on the frame the direction changed (unconditional re-align).</param>
    /// <param name="sampleRate">Output sample rate.</param>
    /// <param name="transportRate">
    /// Rate currently published to the audio thread. Zero means the time axis is frozen: nothing
    /// advances, so the scheduler holds every binding instead of starting, stopping or re-seeking.
    /// </param>
    /// <param name="nowSeconds">Monotonic wall clock; injected so tests control grace/settle windows.</param>
    /// <param name="deltaSeconds">Wall-clock delta of this frame (drift smoothing).</param>
    public void Update(
        long absoluteTimelineSample,
        double continuousTimelineSample,
        bool transportChanged,
        int sampleRate,
        double transportRate,
        double nowSeconds,
        double deltaSeconds)
    {
        if (output == null || sampleRate <= 0)
        {
            return;
        }

        // A frozen time axis (speed 0) publishes a zero transport rate. Nothing in the world moves, so
        // no event may start, stop, seek or chase drift; only the bookkeeping that keeps the resume
        // path from reading the freeze as a stall is refreshed.
        if (transportRate == 0d)
        {
            timelineAdvancing = false;
            lastAbsoluteTimelineSample = absoluteTimelineSample;
            hasLastAbsoluteTimelineSample = true;
            lastSampleRate = sampleRate;
            return;
        }

        // Rewind direction comes from the published transport (the service passes a negative rate).
        var rewinding = transportRate < 0d;
        DiscardFutureEventsOnBranch(absoluteTimelineSample, rewinding, transportChanged);
        // A stalled clock (scene load, editor hitch) must not look like a lost voice: the restart
        // path below stays off until the timeline moves again.
        timelineAdvancing = !hasLastAbsoluteTimelineSample || absoluteTimelineSample > lastAbsoluteTimelineSample;
        lastAbsoluteTimelineSample = absoluteTimelineSample;
        hasLastAbsoluteTimelineSample = true;
        lastSampleRate = sampleRate;
        var driftSeekFrames = (long)Math.Round(driftSeekThresholdSeconds * sampleRate);

        if (bgmRegistered)
        {
            UpdateEventVoice(bgmEntity, absoluteTimelineSample, continuousTimelineSample, transportChanged, driftSeekFrames, transportRate, sampleRate, nowSeconds, deltaSeconds);
        }

        for (var index = 0; index < eventLog.Count; index++)
        {
            UpdateEventVoice(eventLog[index], absoluteTimelineSample, continuousTimelineSample, transportChanged, driftSeekFrames, transportRate, sampleRate, nowSeconds, deltaSeconds);
        }
    }

    /// <summary>
    /// Branch discard (plan 3.11): when a rewind ends and playback continues forward, the records
    /// that pointed at the abandoned future are dropped, so the timeline never replays sounds from a
    /// branch the player did not take.
    /// </summary>
    private void DiscardFutureEventsOnBranch(long absoluteTimelineSample, bool rewinding, bool transportChanged)
    {
        // Only a branch - rewind finished, playback continues forward - abandons the records ahead of
        // the cursor. While the cursor is still rewinding those records are exactly the ones the
        // timeline is about to re-enter, and their voices have to play backwards (plan B2).
        if (rewinding || !transportChanged || !hasLastAbsoluteTimelineSample || absoluteTimelineSample >= lastAbsoluteTimelineSample)
        {
            return;
        }

        // Events are appended in start order, so records from the abandoned future are the tail.
        var removeCount = 0;
        for (var index = eventLog.Count - 1; index >= 0; index--)
        {
            var entity = eventLog[index];
            if (entity.StartTimelineSample <= absoluteTimelineSample)
            {
                break;
            }

            if (voiceBindings.TryGetValue(entity.Id, out var binding))
            {
                // A voice bound to an abandoned record has to be stopped first; if the ring is full
                // the record stays and the next Update retries (the branch point does not move).
                if (output == null || !output.TryEnqueueVoiceCommand(new PcmVoiceCommand(PcmVoiceCommandKind.Stop, binding.VoiceId)))
                {
                    break;
                }

                voiceBindings.Remove(entity.Id);
                StoppedVoiceCount++;
            }

            removeCount++;
        }

        if (removeCount > 0)
        {
            eventLog.RemoveRange(eventLog.Count - removeCount, removeCount);
        }
    }

    private void UpdateEventVoice(
        in SoundEntity entity,
        long absoluteTimelineSample,
        double continuousTimelineSample,
        bool transportChanged,
        long driftSeekFrames,
        double transportRate,
        int sampleRate,
        double nowSeconds,
        double deltaSeconds)
    {
        var isActive = SoundEntityTimeline.IsActiveAt(entity, absoluteTimelineSample);
        var hasBinding = voiceBindings.TryGetValue(entity.Id, out var binding);
        var actualPlayhead = 0d;
        var hasVoicePlayhead = hasBinding && output.TryGetVoicePlayhead(binding.VoiceId, out actualPlayhead);

        if (isActive && !hasVoicePlayhead)
        {
            if (!hasBinding)
            {
                StartEventVoice(entity, absoluteTimelineSample, nowSeconds);
                return;
            }

            // The audio thread does not have this voice any more: its Start was rejected, or its
            // slot was stolen by a newer sound. Re-issuing after a short grace period means a dropped
            // command can delay a sound but never silence it.
            // While the clock is stalled (scene load) the event can still look active although its
            // one-shot already played out; restarting there replays the clip's tail, so wait for the
            // timeline to move again before re-issuing.
            if (timelineAdvancing && nowSeconds - binding.BoundAtSeconds >= voiceStartGraceSeconds)
            {
                RestartEventVoice(entity, binding, absoluteTimelineSample, nowSeconds);
            }

            return;
        }

        if (!isActive && hasBinding)
        {
            if (output.TryEnqueueVoiceCommand(new PcmVoiceCommand(PcmVoiceCommandKind.Stop, binding.VoiceId)))
            {
                voiceBindings.Remove(entity.Id);
                StoppedVoiceCount++;
            }

            return;
        }

        if (!isActive || !hasBinding)
        {
            return;
        }

        // Seeks aim at the game's absolute timeline; drift is measured against the continuous one,
        // so a timeline discontinuity does not read as an offset that needs a reposition.
        var expectedPlayhead = (double)(absoluteTimelineSample - entity.StartTimelineSample);
        var chasePlayhead = continuousTimelineSample - entity.StartTimelineSample;
        var settling = nowSeconds < binding.SeekSettleUntilSeconds;
        // A transport change always realigns: it is the one moment where the stream position is
        // observable. The settle window must never swallow it.
        if (transportChanged)
        {
            // Every active voice realigns, one-shots included: this is what makes the reversal of an
            // in-flight effect line up when the transport flips (plan B2).
            TransportSeekCount++;
            SeekVoice(binding, entity, expectedPlayhead, nowSeconds);
            return;
        }

        // Positive drift means the voice is behind the timeline (it must speed up slightly).
        var driftFrames = chasePlayhead - actualPlayhead;
        if (entity.Loop && entity.SourceFrameCount > 0L)
        {
            // A looping voice reports a wrapped playhead, so compare over the shortest arc.
            var period = (double)entity.SourceFrameCount;
            driftFrames -= Math.Round(driftFrames / period) * period;
        }

        if (entity.Id == SoundEntityTimeline.BgmEntityId)
        {
            lastBgmDriftFrames = driftFrames;
        }

        // Smooth before reacting: the sawtooth from the frame-quantised timeline is measurement
        // noise, not a real offset, and reacting to it would make the rate jitter audibly.
        var smoothing = Math.Min(1d, deltaSeconds / driftSmoothingSeconds);
        binding.SmoothedDriftFrames += (driftFrames - binding.SmoothedDriftFrames) * smoothing;

        // A re-seek repositions the audible stream, so it is a last resort that reacts to the
        // smoothed offset (never to the sawtooth) and is deliberately loose.
        if (!settling && Math.Abs(binding.SmoothedDriftFrames) >= driftSeekFrames)
        {
            DriftSeekCount++;
            SeekVoice(binding, entity, expectedPlayhead, nowSeconds);
            return;
        }

        // Proportional controller: bend the rate instead of moving the playhead. The correction is
        // divided by the transport rate because rewinding reverses which direction closes the gap.
        var transportMagnitude = Math.Abs(transportRate) < minimumTransportMagnitude ? 1d : Math.Abs(transportRate);
        var signedTransport = transportRate < 0d ? -transportMagnitude : transportMagnitude;
        var correction = binding.SmoothedDriftFrames / (sampleRate * chaseTimeConstantSeconds * signedTransport);
        correction = correction > maxChaseRateDeviation ? maxChaseRateDeviation
            : correction < -maxChaseRateDeviation ? -maxChaseRateDeviation
            : correction;
        var rate = 1d + correction;
        if (Math.Abs(rate - binding.Rate) > chaseRateEpsilon)
        {
            if (output.TryEnqueueVoiceCommand(new PcmVoiceCommand(PcmVoiceCommandKind.SetRate, binding.VoiceId, 0UL, 0d, rate)))
            {
                binding.Rate = rate;
            }
        }
    }

    private void StartEventVoice(in SoundEntity entity, long timelineSample, double nowSeconds)
    {
        var playhead = (double)(timelineSample - entity.StartTimelineSample);
        var voiceId = nextVoiceId++;
        if (!output.TryEnqueueVoiceCommand(BuildStartCommand(entity, voiceId, playhead)))
        {
            // Queue full: retry next frame rather than binding a voice the audio thread never sees.
            return;
        }

            voiceBindings[entity.Id] = new PcmVoiceBinding
            {
                VoiceId = voiceId,
                Rate = 1d,
                BoundAtSeconds = nowSeconds,
                GainLeft = entity.GainLeft >= 0f ? entity.GainLeft : entity.Gain,
                GainRight = entity.GainRight >= 0f ? entity.GainRight : entity.Gain
            };
        StartedVoiceCount++;
    }

    private void RestartEventVoice(in SoundEntity entity, PcmVoiceBinding binding, long timelineSample, double nowSeconds)
    {
        // Drop whatever the audio thread may still hold under the old id, then start afresh.
        output.TryEnqueueVoiceCommand(new PcmVoiceCommand(PcmVoiceCommandKind.Stop, binding.VoiceId));
        var playhead = (double)(timelineSample - entity.StartTimelineSample);
        var voiceId = nextVoiceId++;
        if (!output.TryEnqueueVoiceCommand(BuildStartCommand(entity, voiceId, playhead)))
        {
            return;
        }

        binding.VoiceId = voiceId;
        binding.Rate = 1d;
        binding.BoundAtSeconds = nowSeconds;
        binding.SeekSettleUntilSeconds = nowSeconds + seekSettleSeconds;
        binding.SmoothedDriftFrames = 0d;
        binding.GainLeft = entity.GainLeft >= 0f ? entity.GainLeft : entity.Gain;
        binding.GainRight = entity.GainRight >= 0f ? entity.GainRight : entity.Gain;
        RestartedVoiceCount++;
    }

    private void SeekVoice(PcmVoiceBinding binding, in SoundEntity entity, double expectedPlayhead, double nowSeconds)
    {
        if (!output.TryEnqueueVoiceCommand(new PcmVoiceCommand(
                PcmVoiceCommandKind.Seek,
                binding.VoiceId,
                entity.SourceId,
                expectedPlayhead,
                1d,
                entity.SourceChannels,
                (int)Math.Min(int.MaxValue, entity.SourceFrameCount),
                entity.Loop,
                entity.Gain,
                (long)expectedPlayhead,
                entity.Priority,
                entity.GainLeft,
                entity.GainRight)))
        {
            // Retry next frame: the transport change and the drift are both still true.
            return;
        }

        binding.Rate = 1d;
        binding.BoundAtSeconds = nowSeconds;
        binding.SeekSettleUntilSeconds = nowSeconds + seekSettleSeconds;
        binding.SmoothedDriftFrames = 0d;
    }

    private static PcmVoiceCommand BuildStartCommand(in SoundEntity entity, ulong voiceId, double playhead)
    {
        return new PcmVoiceCommand(
            PcmVoiceCommandKind.Start,
            voiceId,
            entity.SourceId,
            playhead,
            1d,
            entity.SourceChannels,
            (int)Math.Min(int.MaxValue, entity.SourceFrameCount),
            entity.Loop,
            entity.Gain,
            (long)playhead,
            entity.Priority,
            entity.GainLeft,
            entity.GainRight);
    }
}
