using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;

[Serializable]
public sealed class PcmMixerClipEntry
{
    public string displayName;
    [Tooltip("Path relative to StreamingAssets; the compressed source, not an AudioClip.")]
    public string streamingAssetsRelativePath;
    public bool enabled = true;
    [Min(0f)] public float startTimeSeconds;
    public bool loop = true;
    [Range(0f, 1f)] public float gain = 0.75f;
}

/// <summary>
/// Main-thread side of the voice model.
///
/// It owns the timeline, the event log ("every sound that exists on the timeline") and the
/// cache. Each frame it works out which events must be audible at the current timeline
/// position and publishes the difference as voice commands. The audio thread owns the
/// playheads; the main thread only ever asks, it never derives playback position.
/// </summary>
[DisallowMultipleComponent]
public sealed class PcmMixerAudioExperiment : MonoBehaviour
{
    private const ulong CannonSourceId = 0xC0000001UL;
    /// <summary>Window used to measure how fast the timeline itself is moving.</summary>
    private const double TransportWindowSeconds = 0.3d;
    /// <summary>Below this the timeline is treated as paused, so the last known speed is kept.</summary>
    private const double MinimumMeasurableRate = 0.02d;
    private const double MinimumRewindRate = 0.5d;
    /// <summary>
    /// Drift controller time constant. The voice rate is bent by <c>c = drift / (T × transport)</c>
    /// so the offset decays with time constant T without ever moving the playhead. A residual
    /// clock mismatch settles at <c>mismatch × T</c>: the audio and game clocks agree to ~0.05%,
    /// which parks the drift in the low milliseconds instead of walking into a seek.
    /// </summary>
    private const double ChaseTimeConstantSeconds = 2d;
    /// <summary>Rate correction ceiling. 1.5% is about 26 cents: inaudible inside a game mix.</summary>
    private const double MaxChaseRateDeviation = 0.015d;
    /// <summary>
    /// Smallest rate change worth a command, so the controller does not publish one every frame.
    /// 0.1% is roughly 1.7 cents: inaudible as a quantisation step.
    /// </summary>
    private const double ChaseRateEpsilon = 0.001d;
    /// <summary>Below this the transport is treated as stopped, so the correction uses forward sign.</summary>
    private const double MinimumTransportMagnitude = 0.05d;
    /// <summary>
    /// How long a voice is left alone after a seek. The audio thread only republishes its playhead
    /// once per callback, so seeking again on the very next frame would re-read the pre-seek
    /// position and fire another seek: a storm that turns into a stream of audible jumps.
    /// </summary>
    private const double SeekSettleSeconds = 0.5d;
    /// <summary>
    /// Low-pass time constant for the measured drift. The timeline advances in whole fixed frames
    /// (960 samples here) while the playhead is continuous, so a raw drift reading is a 20 ms
    /// sawtooth. Feeding that straight into the controller would wobble the rate tens of times a
    /// second; smoothing first leaves only the real offset.
    /// </summary>
    private const double DriftSmoothingSeconds = 0.5d;
    /// <summary>
    /// A single frame that advances the timeline by more than this is a discontinuity, not motion.
    /// Unity catches fixed steps up in bursts, and the game timeline has been measured jumping
    /// 615,360 samples (12.8 s) inside one frame after heavy rewind work. The jump is subtracted
    /// out of the clock the audio follows, so the music keeps playing at its own speed instead of
    /// being fast-forwarded or repositioned; the next transport change re-syncs exactly.
    /// </summary>
    private const double TimelineJumpThresholdSeconds = 1d;
    /// <summary>
    /// How long a bound voice may stay missing from the audio thread before it is re-issued.
    /// Longer than one DSP callback, so a voice that was just started is not restarted.
    /// </summary>
    private const double VoiceStartGraceSeconds = 0.5d;

    private sealed class StreamRuntime
    {
        public PcmMixerClipEntry Entry;
        public ulong SourceId;
        public long StartTimelineSample;
        public OggPcmStreamInfo Info;
        public bool IsReady;
        public string Error;
        public readonly Dictionary<int, PcmCacheBlock> Blocks = new();
        public readonly HashSet<int> PendingBlocks = new();
        public int DecodeRequests, DuplicateRequests, CompletedDecodes;
        public long DecodeTicks;
    }

    private readonly struct InfoResult
    {
        public InfoResult(StreamRuntime runtime, OggPcmStreamInfo info, Exception error) { Runtime = runtime; Info = info; Error = error; }
        public StreamRuntime Runtime { get; }
        public OggPcmStreamInfo Info { get; }
        public Exception Error { get; }
    }

    private readonly struct BlockResult
    {
        public BlockResult(StreamRuntime runtime, int blockIndex, PcmCacheBlock block, long ticks, Exception error) { Runtime = runtime; BlockIndex = blockIndex; Block = block; Ticks = ticks; Error = error; }
        public StreamRuntime Runtime { get; }
        public int BlockIndex { get; }
        public PcmCacheBlock Block { get; }
        public long Ticks { get; }
        public Exception Error { get; }
    }

    /// <summary>Main-thread bookkeeping for one live voice. The playhead itself lives on the audio thread.</summary>
    private sealed class VoiceBinding
    {
        public ulong VoiceId;
        public double Rate = 1d;
        public double BoundAtUnscaledTime;
        public double SmoothedDriftFrames;
        public double SeekSettleUntil;
    }

    [SerializeField] private PcmStreamMixerRewindController mixer;
    [SerializeField] private PcmMixerClipEntry[] clips = Array.Empty<PcmMixerClipEntry>();
    [SerializeField, Min(1f)] private float cacheWindowSeconds = 60f;
    [SerializeField, Min(1f)] private float blockSeconds = 30f;
    [SerializeField, Min(0.25f)] private float prefetchMarginSeconds = 5f;
    [SerializeField] private AudioClip cannonFireClip;
    [SerializeField, Range(0f, 1f)] private float cannonFireGain = 0.7f;
    [SerializeField, Min(0.05f), Tooltip("Timeline interval between deterministic cannon events. Only used when the grid is enabled.")]
    private float cannonSpawnIntervalSeconds = 3f;
    [SerializeField, Tooltip("Keep firing the deterministic cannon grid on CannonSpawnIntervalSeconds. Off by default: cannon shots are fired on demand with Space.")]
    private bool useDeterministicCannonGrid;
    [SerializeField, Min(0.1f), Tooltip("Drift controller time constant. The voice rate is nudged by −drift/T, capped by the chase deviation.")]
    private float driftChaseTimeConstantSeconds = 2f;
    [SerializeField, Range(0.001f, 0.05f), Tooltip("Largest rate deviation the drift controller may use. Normal playback seeks nothing; it only bends the rate.")]
    private float maxChaseRateDeviation = 0.015f;
    [SerializeField, Min(0.5f), Tooltip("Last-resort drift bound. A re-seek repositions the stream and is audible, so this is deliberately far above anything the rate controller and the transport re-alignment leave behind.")]
    private float driftSeekThresholdSeconds = 20f;
    [SerializeField, Min(1f), Tooltip("How far back one-shot events are kept so rewind can rebuild voices.")]
    private float eventLogRetentionSeconds = 60f;

    private readonly List<string> loadMessages = new();
    private readonly List<StreamRuntime> streams = new();
    private readonly ConcurrentQueue<InfoResult> completedInfo = new();
    private readonly ConcurrentQueue<BlockResult> completedBlocks = new();
    /// <summary>One-shot events only. BGM is a single always-present looping event.</summary>
    private readonly List<SoundEntity> eventLog = new();
    private readonly Dictionary<ulong, VoiceBinding> voiceBindings = new();
    private int outputRate, cacheBlockFrames, prefetchMarginFrames;
    private long cacheHits, cacheMisses;
    private PcmCacheBlock cannonBlock;
    private long cannonFrameCount;
    private int cannonChannels;
    private bool cannonLoadRequested;
    private string cannonError;
    private int firedCannonCount;
    private int restartedVoiceCount;
    private int transportSeekCount;
    private int driftSeekCount;
    private bool bgmRegistered;
    private SoundEntity bgmEntity;
    private ulong nextEventId = 1UL;
    private ulong nextVoiceId = 1UL;
    private bool wasRewinding;
    private long gridEventIndex = 1L;
    private double transportWindowStartTime;
    private double transportWindowStartSample;
    private bool hasTransportWindow;
    private double lastMeasuredRate = 1d;
    /// <summary>
    /// Sum of the timeline discontinuities the audio deliberately did not follow. Subtracting it
    /// from the published sample gives the clock the voices track: the game timeline's motion
    /// without its catch-up jumps. Reset whenever the transport changes, because that is when the
    /// voices are re-aligned to the absolute timeline anyway.
    /// </summary>
    private double timelineJumpOffsetFrames;
    private long lastAbsoluteTimelineSample;
    private bool hasLastAbsoluteTimelineSample;
    private long timelineJumpCount;
    /// <summary>Last measured BGM drift, kept as a readout: it is the quantity drift chasing must bound.</summary>
    private double lastBgmDriftFrames;

    public int ConfiguredClipCount => clips?.Length ?? 0;
    public int LoadedClipCount => streams.Count(stream => stream.IsReady);
    public int FailedClipCount => streams.Count(stream => !string.IsNullOrEmpty(stream.Error));
    public string LoadSummary => loadMessages.Count == 0 ? "Waiting for stream metadata." : string.Join("\n", loadMessages);
    public int CachedBlockCount => streams.Sum(stream => stream.Blocks.Count);
    // One current block plus one direction-prefetch block are the minimum viable ring window.
    public int MaxResidentBlockCount => Mathf.Max(2, Mathf.FloorToInt(cacheWindowSeconds / blockSeconds));
    public double CachedPcmMiB => streams.Sum(stream => stream.Blocks.Values.Sum(block => block.Samples.LongLength * sizeof(float))) / (1024d * 1024d);
    public long CacheHits => cacheHits;
    public long CacheMisses => cacheMisses;
    public int DecodeRequestCount => streams.Sum(stream => stream.DecodeRequests);
    public int DuplicateRequestCount => streams.Sum(stream => stream.DuplicateRequests);
    public double AverageDecodeMilliseconds
    {
        get { var completed = streams.Sum(stream => stream.CompletedDecodes); return completed == 0 ? 0d : streams.Sum(stream => stream.DecodeTicks) * 1000d / System.Diagnostics.Stopwatch.Frequency / completed; }
    }
    public int EventLogCount => eventLog.Count;
    public int BoundVoiceCount => voiceBindings.Count;
    public int ActiveEventCount
    {
        get
        {
            var timelineSample = mixer == null ? 0L : mixer.PublishedTimelineSample;
            var count = bgmRegistered && SoundEntityTimeline.IsActiveAt(bgmEntity, timelineSample) ? 1 : 0;
            for (var index = 0; index < eventLog.Count; index++)
            {
                if (SoundEntityTimeline.IsActiveAt(eventLog[index], timelineSample)) count++;
            }

            return count;
        }
    }
    public string LastCannonEntityId => firedCannonCount == 0 ? "None" : $"fired#{firedCannonCount}";
    public bool IsBgmEnabled => clips != null && clips.Any(entry => entry != null && entry.enabled);
    public bool IsBgmReady => streams.Any(stream => stream.IsReady && string.IsNullOrEmpty(stream.Error));
    public double BgmTimelinePositionSeconds => outputRate <= 0 || mixer == null ? 0d : mixer.PublishedTimelineSample / (double)outputRate;
    public double CannonPcmMiB => cannonBlock == null ? 0d : cannonBlock.Samples.LongLength * sizeof(float) / (1024d * 1024d);
    public string CannonLoadError => cannonError;
    public float CannonSpawnIntervalSeconds => Mathf.Max(0.05f, cannonSpawnIntervalSeconds);
    public bool UseDeterministicCannonGrid => useDeterministicCannonGrid;
    public int FiredCannonCount => firedCannonCount;
    /// <summary>Voices re-issued because the audio thread had lost them. Must stay 0 normally.</summary>
    public int RestartedVoiceCount => restartedVoiceCount;
    /// <summary>Seeks issued because the transport changed direction. Expected: one per voice per change.</summary>
    public int TransportSeekCount => transportSeekCount;
    /// <summary>Seeks issued because the drift crossed the hard bound. Normal play must keep this at 0.</summary>
    public int DriftSeekCount => driftSeekCount;
    public int RetainedCannonEventCount => eventLog.Count(entity => entity.Kind == SoundEntityKind.CannonFire);
    public float EventLogRetentionSeconds => Mathf.Max(1f, eventLogRetentionSeconds);
    public float DriftChaseTimeConstantSeconds => Mathf.Max(0.1f, driftChaseTimeConstantSeconds);
    public float ChaseRateDeviationLimit => Mathf.Clamp(maxChaseRateDeviation, 0.001f, 0.05f);
    public float DriftSeekThresholdSeconds => Mathf.Max(0.5f, driftSeekThresholdSeconds);
    public double BgmDriftSeconds => outputRate <= 0 ? 0d : lastBgmDriftFrames / outputRate;
    /// <summary>Rate the drift controller currently asks the BGM voice to run at (1 = nominal).</summary>
    public double BgmVoiceRate => bgmRegistered && voiceBindings.TryGetValue(bgmEntity.Id, out var binding) ? binding.Rate : 1d;
    /// <summary>Timeline discontinuities the audio deliberately did not follow. Informational.</summary>
    public long TimelineJumpCount => timelineJumpCount;
    public int CannonFrameCount => (int)Math.Min(int.MaxValue, cannonFrameCount);
    public int CannonChannels => cannonChannels;
    public string CacheRanges => string.Join(" | ", streams.Where(stream => stream.IsReady).Select(stream => $"{DisplayName(stream)}: {string.Join(", ", stream.Blocks.Values.OrderBy(block => block.BlockIndex).Select(block => $"{block.StartFrame / (double)outputRate:F1}-{block.EndFrameExclusive / (double)outputRate:F1}s"))}"));

    public void Configure(PcmStreamMixerRewindController outputMixer) => mixer = outputMixer;
    public void ConfigureCannonFireClip(AudioClip clip) => cannonFireClip = clip;
    public void SetClips(PcmMixerClipEntry[] entries)
    {
        clips = entries ?? Array.Empty<PcmMixerClipEntry>();
        if (Application.isPlaying) BeginStreams();
    }

    private void Start()
    {
        BeginStreams();
        KC063CannonWaveformDisplay.EnsureRuntimeDisplay(this, mixer);
    }

    private void OnDestroy() => streams.Clear();

    private void Update()
    {
        DrainCompletedWork();
        if (mixer == null) return;
        TryLoadCannonPcm();
        HandleOnDemandCannonInput();
        RegisterBgmEvent();

        var timelineSample = mixer.PublishedTimelineSample;
        var rewinding = mixer.IsReverseTransport;
        // Captured before the transport is republished, so the first frame after a
        // direction change is the one that re-seeks every live voice.
        var transportChanged = rewinding != wasRewinding;

        AccumulateTimelineJumps(timelineSample, transportChanged);
        var motionTimelineSample = timelineSample - timelineJumpOffsetFrames;
        UpdateTransport(motionTimelineSample, rewinding, transportChanged);
        // Event placement and the active set stay in absolute timeline time: that is the clock the
        // game schedules sounds on. Only the voices follow the jump-free clock.
        AppendScheduledGridEvents(timelineSample, rewinding);
        PublishVoiceCommands(timelineSample, motionTimelineSample, transportChanged);
        PublishCacheSnapshot();
        if (streams.Count > 0) ScheduleForPlaybackCursor();
        wasRewinding = rewinding;
    }

    private void HandleOnDemandCannonInput()
    {
        var keyboard = Keyboard.current;
        if (keyboard == null || !keyboard.spaceKey.wasPressedThisFrame)
        {
            return;
        }

        FireCannon();
    }

    /// <summary>
    /// Fires one cannon shot at the current timeline position. The voice model needs no lead:
    /// a voice plays whatever the timeline says, so the shot starts now and is audible within
    /// one DSP block (the accepted 40ms start quantisation).
    /// </summary>
    public void FireCannon()
    {
        if (mixer == null || cannonBlock == null || cannonFrameCount <= 0L || cannonChannels <= 0 || outputRate <= 0)
        {
            return;
        }

        // Reverse playback would start the shot already half-played; keep Space inert while rewinding.
        if (mixer.IsReverseTransport)
        {
            return;
        }

        AddEvent(
            SoundEntityKind.CannonFire,
            CannonSourceId,
            mixer.PublishedTimelineSample,
            cannonFrameCount,
            cannonChannels,
            false,
            cannonFireGain);
        firedCannonCount++;
    }

    private SoundEntity AddEvent(
        SoundEntityKind kind,
        ulong sourceId,
        long startTimelineSample,
        long frameCount,
        int channels,
        bool loop,
        float gain)
    {
        var entity = new SoundEntity(
            SoundEntityTimeline.CannonEntityIdBase + nextEventId++,
            kind,
            sourceId,
            Math.Max(0L, startTimelineSample),
            frameCount,
            Math.Max(1, channels),
            loop,
            gain);
        eventLog.Add(entity);
        return entity;
    }

    private void RegisterBgmEvent()
    {
        if (bgmRegistered || outputRate <= 0)
        {
            return;
        }

        for (var index = 0; index < streams.Count; index++)
        {
            var stream = streams[index];
            // Wait for the first cached block too, otherwise the voice spends its opening
            // frames reading an empty cache and the BGM starts with a silent gap.
            if (!stream.IsReady || !string.IsNullOrEmpty(stream.Error) || stream.Info.OutputFrameCount <= 0 || stream.Blocks.Count == 0)
            {
                continue;
            }

            bgmEntity = new SoundEntity(
                SoundEntityTimeline.BgmEntityId,
                SoundEntityKind.Bgm,
                stream.SourceId,
                Math.Max(0L, stream.StartTimelineSample),
                stream.Info.OutputFrameCount,
                stream.Info.Channels,
                true,
                stream.Entry.gain);
            bgmRegistered = true;
            return;
        }
    }

    /// <summary>
    /// A transport change re-syncs everything to the absolute timeline, so any discontinuity
    /// accumulated before it becomes irrelevant. Everything else accumulates the difference.
    /// </summary>
    private void AccumulateTimelineJumps(long timelineSample, bool transportChanged)
    {
        if (transportChanged || !hasLastAbsoluteTimelineSample)
        {
            timelineJumpOffsetFrames = 0d;
            lastAbsoluteTimelineSample = timelineSample;
            hasLastAbsoluteTimelineSample = true;
            return;
        }

        var delta = timelineSample - lastAbsoluteTimelineSample;
        lastAbsoluteTimelineSample = timelineSample;
        if (Math.Abs(delta) > outputRate * TimelineJumpThresholdSeconds)
        {
            // A whole simulation jump landed inside one frame: keep it out of the audio clock.
            timelineJumpOffsetFrames += delta;
            timelineJumpCount++;
        }
    }

    /// <summary>
    /// Publishes the transport rate the audio thread multiplies into every voice rate.
    /// Forward playback is exactly +1 so the stream free-runs against the audio clock;
    /// rewind speed is measured from the timeline, so any rewind rate works without
    /// hard-coding one, and the sound is heard running backwards.
    /// </summary>
    private void UpdateTransport(double timelineSample, bool rewinding, bool transportChanged)
    {
        if (transportChanged || !hasTransportWindow)
        {
            hasTransportWindow = true;
            transportWindowStartTime = Time.unscaledTimeAsDouble;
            transportWindowStartSample = timelineSample;
        }

        var now = Time.unscaledTimeAsDouble;
        var elapsed = now - transportWindowStartTime;
        if (elapsed >= TransportWindowSeconds && mixer.SampleRate > 0)
        {
            var measured = (timelineSample - transportWindowStartSample) / (elapsed * mixer.SampleRate);
            transportWindowStartTime = now;
            transportWindowStartSample = timelineSample;
            // The timeline is frame-quantised, so a single window can read as zero even
            // mid-rewind; only a settled window is allowed to replace the known speed.
            if (Math.Abs(measured) >= MinimumMeasurableRate)
            {
                lastMeasuredRate = measured;
            }
        }

        var rate = rewinding ? -Math.Max(MinimumRewindRate, Math.Abs(lastMeasuredRate)) : 1d;
        mixer.SetTransportRate(rate);
    }

    /// <summary>Turns the deterministic grid into ordinary events as the timeline reaches them.</summary>
    private void AppendScheduledGridEvents(long timelineSample, bool rewinding)
    {
        if (rewinding || !useDeterministicCannonGrid || cannonBlock == null || cannonFrameCount <= 0L || outputRate <= 0)
        {
            return;
        }

        var interval = Math.Max(1L, (long)Math.Round(Mathf.Max(0.05f, cannonSpawnIntervalSeconds) * outputRate));
        while (gridEventIndex * interval <= timelineSample)
        {
            AddEvent(
                SoundEntityKind.CannonFire,
                CannonSourceId,
                gridEventIndex * interval,
                cannonFrameCount,
                cannonChannels,
                false,
                cannonFireGain);
            gridEventIndex++;
        }
    }

    /// <summary>
    /// Drops events that fell out of the rewind window. Must run after the command buffer is
    /// cleared so a voice that is somehow still bound can be stopped instead of leaked.
    /// </summary>
    private void PruneEventLog(long timelineSample)
    {
        var retentionFrames = (long)Math.Round(EventLogRetentionSeconds * outputRate);
        var oldestAllowed = timelineSample - retentionFrames;
        var removeCount = 0;
        while (removeCount < eventLog.Count &&
               eventLog[removeCount].StartTimelineSample + eventLog[removeCount].SourceFrameCount < oldestAllowed)
        {
            var entity = eventLog[removeCount];
            if (voiceBindings.TryGetValue(entity.Id, out var binding))
            {
                // A voice that is still bound has to be stopped before its event is forgotten;
                // if the command cannot be queued the event is kept and retried next frame.
                if (!mixer.TryEnqueueVoiceCommand(new PcmVoiceCommand(PcmVoiceCommandKind.Stop, binding.VoiceId)))
                {
                    break;
                }

                voiceBindings.Remove(entity.Id);
            }

            removeCount++;
        }

        if (removeCount > 0)
        {
            eventLog.RemoveRange(0, removeCount);
        }
    }

    /// <summary>
    /// Turns "what should be audible at this timeline position" into voice commands. A voice is
    /// re-seeked only when the transport changed or the drift exceeds the hard bound; the
    /// steady-state correction is a rate nudge, which never skips or repeats a sample.
    /// </summary>
    private void PublishVoiceCommands(long absoluteTimelineSample, double continuousTimelineSample, bool transportChanged)
    {
        PruneEventLog(absoluteTimelineSample);
        var driftSeekFrames = (long)Math.Round(DriftSeekThresholdSeconds * outputRate);
        var transportRate = mixer.TransportRate;

        if (bgmRegistered)
        {
            UpdateEventVoice(bgmEntity, absoluteTimelineSample, continuousTimelineSample, transportChanged, driftSeekFrames, transportRate);
        }

        for (var index = 0; index < eventLog.Count; index++)
        {
            UpdateEventVoice(eventLog[index], absoluteTimelineSample, continuousTimelineSample, transportChanged, driftSeekFrames, transportRate);
        }
    }

    private void UpdateEventVoice(
        in SoundEntity entity,
        long absoluteTimelineSample,
        double continuousTimelineSample,
        bool transportChanged,
        long driftSeekFrames,
        double transportRate)
    {
        var isActive = SoundEntityTimeline.IsActiveAt(entity, absoluteTimelineSample);
        var hasBinding = voiceBindings.TryGetValue(entity.Id, out var binding);
        var actualPlayhead = 0d;
        var hasVoicePlayhead = hasBinding && mixer.TryGetVoicePlayhead(binding.VoiceId, out actualPlayhead);

        if (isActive && !hasVoicePlayhead)
        {
            if (!hasBinding)
            {
                StartEventVoice(entity, absoluteTimelineSample);
                return;
            }

            // The audio thread does not have this voice any more. Its Start was rejected, or its
            // slot was stolen by a newer sound. Re-issuing after a short grace period means a
            // dropped command can delay a sound but never silence it.
            if (Time.unscaledTimeAsDouble - binding.BoundAtUnscaledTime >= VoiceStartGraceSeconds)
            {
                RestartEventVoice(entity, binding, absoluteTimelineSample);
            }

            return;
        }

        if (!isActive && hasBinding)
        {
            if (mixer.TryEnqueueVoiceCommand(new PcmVoiceCommand(PcmVoiceCommandKind.Stop, binding.VoiceId)))
            {
                voiceBindings.Remove(entity.Id);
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
        var settling = Time.unscaledTimeAsDouble < binding.SeekSettleUntil;
        // A transport change always realigns: it is the one moment where the stream position is
        // observable (the music has to be at the timeline's position when a rewind starts, and it
        // has to be back in step when the rewind ends). The settle window must never swallow it.
        if (transportChanged)
        {
            transportSeekCount++;
            SeekVoice(binding, entity, expectedPlayhead);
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
        var smoothing = Mathf.Min(1f, Time.unscaledDeltaTime / (float)DriftSmoothingSeconds);
        binding.SmoothedDriftFrames += (driftFrames - binding.SmoothedDriftFrames) * smoothing;

        // A re-seek repositions the audible stream, so it is a last resort that reacts to the
        // smoothed offset (never to the frame-quantised sawtooth) and is deliberately loose:
        // after heavy rewind work Unity's fixed-step catch-up can run the game clock several
        // percent fast for a while, and repositioning the music to chase that is worse than
        // letting the offset live until the next transport change re-aligns it exactly.
        if (!settling && Math.Abs(binding.SmoothedDriftFrames) >= driftSeekFrames)
        {
            driftSeekCount++;
            SeekVoice(binding, entity, expectedPlayhead);
            return;
        }

        // Proportional controller: bend the rate instead of moving the playhead. The correction
        // is divided by the transport rate because rewinding reverses which direction closes the
        // gap: while running backwards a voice that is behind has to rewind faster, not slower.
        // Because the audible stream is never repositioned, this is what keeps normal playback
        // at zero seeks even though the audio clock and the game timeline disagree slightly.
        var transportMagnitude = Math.Abs(transportRate) < MinimumTransportMagnitude ? 1d : Math.Abs(transportRate);
        var signedTransport = transportRate < 0d ? -transportMagnitude : transportMagnitude;
        var correction = binding.SmoothedDriftFrames / (outputRate * DriftChaseTimeConstantSeconds * signedTransport);
        var limit = MaxChaseRateDeviation;
        correction = correction > limit ? limit : correction < -limit ? -limit : correction;
        var rate = 1d + correction;
        if (Math.Abs(rate - binding.Rate) > ChaseRateEpsilon)
        {
            if (mixer.TryEnqueueVoiceCommand(new PcmVoiceCommand(PcmVoiceCommandKind.SetRate, binding.VoiceId, 0UL, 0d, rate)))
            {
                binding.Rate = rate;
            }
        }
    }

    private void StartEventVoice(in SoundEntity entity, long timelineSample)
    {
        var playhead = (double)(timelineSample - entity.StartTimelineSample);
        var voiceId = nextVoiceId++;
        if (!mixer.TryEnqueueVoiceCommand(BuildStartCommand(entity, voiceId, playhead)))
        {
            // Queue full: retry next frame rather than binding a voice the audio thread never sees.
            return;
        }

        voiceBindings[entity.Id] = new VoiceBinding
        {
            VoiceId = voiceId,
            Rate = 1d,
            BoundAtUnscaledTime = Time.unscaledTimeAsDouble
        };
    }

    private void RestartEventVoice(in SoundEntity entity, VoiceBinding binding, long timelineSample)
    {
        // Drop whatever the audio thread may still hold under the old id, then start afresh.
        mixer.TryEnqueueVoiceCommand(new PcmVoiceCommand(PcmVoiceCommandKind.Stop, binding.VoiceId));
        var playhead = (double)(timelineSample - entity.StartTimelineSample);
        var voiceId = nextVoiceId++;
        if (!mixer.TryEnqueueVoiceCommand(BuildStartCommand(entity, voiceId, playhead)))
        {
            return;
        }

        binding.VoiceId = voiceId;
        binding.Rate = 1d;
        binding.BoundAtUnscaledTime = Time.unscaledTimeAsDouble;
        binding.SeekSettleUntil = Time.unscaledTimeAsDouble + SeekSettleSeconds;
        binding.SmoothedDriftFrames = 0d;
        restartedVoiceCount++;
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
            (long)playhead);
    }

    private void SeekVoice(VoiceBinding binding, in SoundEntity entity, double expectedPlayhead)
    {
        if (!mixer.TryEnqueueVoiceCommand(new PcmVoiceCommand(
                PcmVoiceCommandKind.Seek,
                binding.VoiceId,
                entity.SourceId,
                expectedPlayhead,
                1d,
                entity.SourceChannels,
                (int)Math.Min(int.MaxValue, entity.SourceFrameCount),
                entity.Loop,
                entity.Gain,
                (long)expectedPlayhead)))
        {
            // Retry next frame: the transport change and the drift are both still true.
            return;
        }

        binding.Rate = 1d;
        binding.BoundAtUnscaledTime = Time.unscaledTimeAsDouble;
        binding.SeekSettleUntil = Time.unscaledTimeAsDouble + SeekSettleSeconds;
        binding.SmoothedDriftFrames = 0d;
    }

    private void PublishCacheSnapshot()
    {
        var blocks = new List<PcmCacheBlock>();
        for (var index = 0; index < streams.Count; index++)
        {
            foreach (var block in streams[index].Blocks.Values)
            {
                blocks.Add(block);
            }
        }

        if (cannonBlock != null)
        {
            blocks.Add(cannonBlock);
        }

        mixer.SetCacheSnapshot(new PcmCacheSnapshot(blocks.ToArray()));
        cacheMisses = mixer.MissingCachedFrames;
        cacheHits = mixer.CachedSourceFrames;
    }

    private void BeginStreams()
    {
        mixer ??= FindFirstObjectByType<PcmStreamMixerRewindController>();
        if (mixer == null) { Debug.LogError("[KC063] PCM Audio Experiment has no PCM Stream Mixer.", this); return; }
        streams.Clear(); loadMessages.Clear();
        outputRate = mixer.SampleRate;
        cacheBlockFrames = Mathf.Max(1, Mathf.RoundToInt(blockSeconds * outputRate));
        prefetchMarginFrames = Mathf.Max(1, Mathf.RoundToInt(prefetchMarginSeconds * outputRate));
        cacheHits = cacheMisses = 0;
        cannonBlock = null;
        cannonFrameCount = 0L;
        cannonChannels = 0;
        cannonLoadRequested = false;
        cannonError = null;
        firedCannonCount = 0;
        eventLog.Clear();
        voiceBindings.Clear();
        bgmRegistered = false;
        bgmEntity = default;
        nextEventId = 1UL;
        nextVoiceId = 1UL;
        gridEventIndex = 1L;
        hasTransportWindow = false;
        lastMeasuredRate = 1d;
        wasRewinding = false;
        for (var index = 0; index < ConfiguredClipCount; index++)
        {
            var entry = clips[index];
            if (entry == null || !entry.enabled) continue;
            if (string.IsNullOrWhiteSpace(entry.streamingAssetsRelativePath)) { loadMessages.Add($"[{index}] Missing StreamingAssets OGG path."); continue; }
            var runtime = new StreamRuntime { Entry = entry, SourceId = (ulong)(index + 1), StartTimelineSample = Math.Max(0L, (long)Math.Round(entry.startTimeSeconds * outputRate)) };
            streams.Add(runtime);
            StartInfoRead(runtime);
        }
        // Clear anything left over from a previous run before the new voice ids start.
        mixer.TryEnqueueVoiceCommand(new PcmVoiceCommand(PcmVoiceCommandKind.StopAll, 0UL));
        mixer.SetCacheSnapshot(PcmCacheSnapshot.Empty);
    }

    private void StartInfoRead(StreamRuntime runtime)
    {
        var path = SourcePath(runtime);
        Task.Run(() => { try { completedInfo.Enqueue(new InfoResult(runtime, OggPcmChunkDecoder.ReadInfo(path, outputRate), null)); } catch (Exception exception) { completedInfo.Enqueue(new InfoResult(runtime, default, exception)); } });
    }

    private void DrainCompletedWork()
    {
        while (completedInfo.TryDequeue(out var result))
        {
            if (!streams.Contains(result.Runtime)) continue;
            if (result.Error != null) { result.Runtime.Error = result.Error.Message; loadMessages.Add($"{DisplayName(result.Runtime)}: metadata failed — {result.Error.Message}"); continue; }
            result.Runtime.Info = result.Info;
            result.Runtime.IsReady = result.Info.OutputFrameCount > 0;
            if (!result.Runtime.IsReady) result.Runtime.Error = "OGG has no decoded PCM frames.";
            else { loadMessages.Add($"{DisplayName(result.Runtime)}: {result.Info.SourceSampleRate} Hz/{result.Info.Channels} ch, {result.Info.OutputFrameCount / (double)outputRate:F2}s."); }
        }
        while (completedBlocks.TryDequeue(out var result))
        {
            if (!streams.Contains(result.Runtime)) continue;
            result.Runtime.PendingBlocks.Remove(result.BlockIndex);
            if (result.Error != null) { result.Runtime.Error = result.Error.Message; loadMessages.Add($"{DisplayName(result.Runtime)}: block {result.BlockIndex} failed — {result.Error.Message}"); continue; }
            result.Runtime.DecodeTicks += result.Ticks; result.Runtime.CompletedDecodes++;
            result.Runtime.Blocks[result.BlockIndex] = result.Block;
        }
    }

    /// <summary>
    /// Prefetch follows the voices that are actually reading, not the timeline. A voice plays
    /// at <c>rate × transportRate</c>, so the look-ahead window is scaled by the transport
    /// speed: the 5 second margin is 5 seconds of audio but only 0.625 s of wall clock at 8×.
    /// </summary>
    private void ScheduleForPlaybackCursor()
    {
        var transportRate = mixer.TransportRate;
        var direction = transportRate < 0d ? -1 : 1;
        var marginFrames = (long)Math.Round(prefetchMarginFrames * Math.Max(1d, Math.Abs(transportRate)));
        for (var index = 0; index < streams.Count; index++)
        {
            var stream = streams[index];
            if (!stream.IsReady || !string.IsNullOrEmpty(stream.Error)) continue;
            var frameCount = stream.Info.OutputFrameCount;
            if (frameCount <= 0L) continue;
            var sourceFrame = ResolveStreamPlayheadFrame(stream, frameCount);
            if (sourceFrame < 0L || sourceFrame >= frameCount) continue;
            var currentBlock = (int)(sourceFrame / cacheBlockFrames);
            var blockCount = Mathf.Max(1, Mathf.CeilToInt(frameCount / (float)cacheBlockFrames));
            var adjacentBlock = direction > 0 ? currentBlock + 1 : currentBlock - 1;
            adjacentBlock = stream.Entry.loop ? PositiveModulo(adjacentBlock, blockCount) : Mathf.Clamp(adjacentBlock, 0, blockCount - 1);
            RequestBlock(stream, currentBlock, currentBlock);
            var distance = direction > 0
                ? (currentBlock + 1L) * cacheBlockFrames - sourceFrame
                : sourceFrame - currentBlock * (long)cacheBlockFrames;
            if (distance <= marginFrames || !stream.Blocks.ContainsKey(adjacentBlock)) RequestBlock(stream, adjacentBlock, currentBlock);
        }
    }

    /// <summary>The read position of a source, taken from a live voice whenever one exists.</summary>
    private long ResolveStreamPlayheadFrame(StreamRuntime stream, long frameCount)
    {
        for (var index = 0; index < eventLog.Count; index++)
        {
            var entity = eventLog[index];
            if (entity.SourceId != stream.SourceId || !voiceBindings.TryGetValue(entity.Id, out var binding)) continue;
            if (!mixer.TryGetVoicePlayhead(binding.VoiceId, out var playhead)) continue;
            return WrapSourceFrame((long)Math.Floor(playhead), frameCount, stream.Entry.loop);
        }

        if (bgmRegistered && bgmEntity.SourceId == stream.SourceId &&
            voiceBindings.TryGetValue(bgmEntity.Id, out var bgmBinding) &&
            mixer.TryGetVoicePlayhead(bgmBinding.VoiceId, out var bgmPlayhead))
        {
            return WrapSourceFrame((long)Math.Floor(bgmPlayhead), frameCount, stream.Entry.loop);
        }

        var localFrame = mixer.PublishedTimelineSample - stream.StartTimelineSample;
        return localFrame < 0L ? -1L : WrapSourceFrame(localFrame, frameCount, stream.Entry.loop);
    }

    private static long WrapSourceFrame(long frame, long frameCount, bool loop)
    {
        if (loop) return PositiveModulo(frame, frameCount);
        return frame < 0L || frame >= frameCount ? -1L : frame;
    }

    private void RequestBlock(StreamRuntime stream, int blockIndex, int currentBlock)
    {
        if (stream.Blocks.ContainsKey(blockIndex)) return;
        if (stream.PendingBlocks.Contains(blockIndex)) { stream.DuplicateRequests++; return; }
        if (stream.Blocks.Count >= MaxResidentBlockCount)
        {
            var victim = stream.Blocks.Keys.Where(index => index != currentBlock).OrderByDescending(index => Math.Abs(index - currentBlock)).FirstOrDefault();
            if (victim == currentBlock && stream.Blocks.Count > 1) return;
            stream.Blocks.Remove(victim);
        }
        stream.PendingBlocks.Add(blockIndex); stream.DecodeRequests++;
        var path = SourcePath(stream); var startFrame = blockIndex * (long)cacheBlockFrames;
        Task.Run(() =>
        {
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            try { var block = OggPcmChunkDecoder.DecodeBlock(path, stream.SourceId, blockIndex, startFrame, cacheBlockFrames, outputRate); stopwatch.Stop(); completedBlocks.Enqueue(new BlockResult(stream, blockIndex, block, stopwatch.ElapsedTicks, null)); }
            catch (Exception exception) { stopwatch.Stop(); completedBlocks.Enqueue(new BlockResult(stream, blockIndex, null, stopwatch.ElapsedTicks, exception)); }
        });
    }

    private void TryLoadCannonPcm()
    {
        if (cannonBlock != null || !string.IsNullOrEmpty(cannonError)) return;
        if (cannonFireClip == null)
        {
            cannonError = "Cannon fire AudioClip is not configured.";
            return;
        }
        if (!cannonLoadRequested && cannonFireClip.loadState == AudioDataLoadState.Unloaded)
        {
            cannonLoadRequested = cannonFireClip.LoadAudioData();
            return;
        }
        if (cannonFireClip.loadState == AudioDataLoadState.Loading) return;
        if (cannonFireClip.loadState == AudioDataLoadState.Failed)
        {
            cannonError = "Cannon fire AudioClip failed to load.";
            return;
        }

        cannonChannels = Mathf.Max(1, cannonFireClip.channels);
        var source = new float[cannonFireClip.samples * cannonChannels];
        if (!cannonFireClip.GetData(source, 0))
        {
            cannonError = "Cannon fire GetData failed. Configure this short WAV as Decompress On Load.";
            return;
        }
        var samples = cannonFireClip.frequency == outputRate
            ? source
            : ResampleInterleaved(source, cannonChannels, cannonFireClip.frequency, outputRate);
        cannonFrameCount = samples.Length / cannonChannels;
        cannonBlock = new PcmCacheBlock(CannonSourceId, 0, 0L, cannonChannels, samples);
        mixer.SetDiagnosticSourceId(CannonSourceId);
        cannonFireClip.UnloadAudioData();
        loadMessages.Add($"Cannon fire: {cannonFrameCount / (double)outputRate:F3}s static PCM.");
    }

    private string SourcePath(StreamRuntime runtime) => Path.Combine(Application.streamingAssetsPath, runtime.Entry.streamingAssetsRelativePath.Replace('/', Path.DirectorySeparatorChar));
    private static string DisplayName(StreamRuntime runtime) => string.IsNullOrWhiteSpace(runtime.Entry.displayName) ? runtime.Entry.streamingAssetsRelativePath : runtime.Entry.displayName;
    /// <summary>Kept public for the PCM core tests; production OGG blocks resample in OggPcmChunkDecoder.</summary>
    public static float[] ResampleInterleaved(float[] source, int channels, int sourceRate, int outputRate)
    {
        if (source == null || source.Length == 0 || channels <= 0 || sourceRate <= 0 || outputRate <= 0) return Array.Empty<float>();
        var sourceFrames = source.Length / channels;
        var targetFrames = Mathf.Max(1, Mathf.RoundToInt(sourceFrames * (outputRate / (float)sourceRate)));
        var result = new float[targetFrames * channels];
        var step = sourceRate / (double)outputRate;
        for (var targetFrame = 0; targetFrame < targetFrames; targetFrame++)
        {
            var position = targetFrame * step;
            var first = Math.Min(sourceFrames - 1, (int)position);
            var second = Math.Min(sourceFrames - 1, first + 1);
            var blend = (float)(position - first);
            for (var channel = 0; channel < channels; channel++)
            {
                var a = source[first * channels + channel];
                result[targetFrame * channels + channel] = a + (source[second * channels + channel] - a) * blend;
            }
        }
        return result;
    }
    private static long PositiveModulo(long value, long modulo) { var result = value % modulo; return result < 0 ? result + modulo : result; }
    private static int PositiveModulo(int value, int modulo) { var result = value % modulo; return result < 0 ? result + modulo : result; }

    /// <summary>Copies a downsampled mono representation of the source cannon PCM for UI diagnostics.</summary>
    public int CopyCannonWaveform(float[] destination)
    {
        if (destination == null || destination.Length == 0 || cannonBlock == null || cannonFrameCount <= 0)
        {
            return 0;
        }

        for (var outputFrame = 0; outputFrame < destination.Length; outputFrame++)
        {
            var sourceFrame = Math.Min(cannonFrameCount - 1L, outputFrame * cannonFrameCount / destination.Length);
            var offset = (int)sourceFrame * cannonChannels;
            var sum = 0f;
            for (var channel = 0; channel < cannonChannels; channel++) sum += cannonBlock.Samples[offset + channel];
            destination[outputFrame] = sum / cannonChannels;
        }
        return destination.Length;
    }
}
