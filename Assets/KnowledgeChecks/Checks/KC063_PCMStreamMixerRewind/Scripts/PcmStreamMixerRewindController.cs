using System;
using System.Diagnostics;
using System.Threading;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(AudioSource))]
public sealed class PcmStreamMixerRewindController : MonoBehaviour
{
    private const int OutputChannels = 2;
    private const int InternalChunkMilliseconds = 20;
    private const int DiagnosticHistorySeconds = 1;

    private sealed class RenderSnapshot
    {
        public RenderSnapshot(long timelineSample, PcmPlaybackDirection direction, PcmStreamEvent[] events, int eventCount, PcmCacheSnapshot cache)
        {
            TimelineSample = timelineSample;
            Direction = direction;
            Events = events;
            EventCount = eventCount;
            Cache = cache ?? PcmCacheSnapshot.Empty;
        }

        public long TimelineSample { get; }
        public PcmPlaybackDirection Direction { get; }
        public PcmStreamEvent[] Events { get; }
        public int EventCount { get; }
        public PcmCacheSnapshot Cache { get; }
    }

    [SerializeField, Range(0.05f, 1f)] private float masterGain = 0.25f;
    [SerializeField] private bool autoStart = true;
    [SerializeField, Min(1), Tooltip("Phase error, in DSP buffers, above which the audio cursor is nudged toward the timeline.")]
    private int phaseCorrectionThresholdBuffers = 4;
    [SerializeField, Min(1), Tooltip("A correction moves at most frameCount / this value per callback, so it cannot jump over audio.")]
    private int correctionSlewDivisor = 16;

    private AudioSource outputSource;
    private AudioClip streamClip;
    private PcmStreamEvent[] timelineEvents;
    private PcmCacheSnapshot cacheSnapshot;
    private RenderSnapshot publishedSnapshot;
    private long lastPublishedTimelineSample = long.MinValue;
    private PcmPlaybackDirection lastPublishedDirection;
    private long audioCursorSample;
    private RenderSnapshot observedSnapshot;
    private PcmPlaybackDirection observedDirection;
    private int sampleRate;
    private int dspBufferFrames;
    private long callbackCount;
    private long totalCallbackTicks;
    private long maxCallbackTicks;
    private int activeVoiceCount;
    private int callbackAllocatedBytes;
    private long missingCachedFrames;
    private long cachedSourceFrames;
    private long diagnosticSourceId;
    private float[] diagnosticSourceScratch;
    private float[] diagnosticSourceHistory;
    private int diagnosticHistoryWriteFrame;
    private int diagnosticHistoryFrameCount;
    private int diagnosticHistoryVersion;
    private long diagnosticSourceActiveFrames;
    private long diagnosticEventId;
    private long diagnosticEventFirstSourceFrame;
    private long diagnosticEventExpectedNextSourceFrame;
    private long diagnosticEventDiscontinuities;
    [ThreadStatic] private static long audioThreadAllocationBaseline;

    public int SampleRate => sampleRate;
    public int DspBufferFrames => dspBufferFrames;
    public int InternalChunkFrames => Mathf.RoundToInt(sampleRate * (InternalChunkMilliseconds / 1000f));
    public long CallbackCount => Interlocked.Read(ref callbackCount);
    public int ActiveVoiceCount => Volatile.Read(ref activeVoiceCount);
    public int CallbackAllocatedBytes => Volatile.Read(ref callbackAllocatedBytes);
    public double AverageCallbackMilliseconds => CallbackCount == 0 ? 0d : TicksToMilliseconds(Interlocked.Read(ref totalCallbackTicks)) / CallbackCount;
    public double MaximumCallbackMilliseconds => TicksToMilliseconds(Interlocked.Read(ref maxCallbackTicks));
    public double DspBufferMilliseconds => sampleRate <= 0 ? 0d : dspBufferFrames * 1000d / sampleRate;
    public bool IsOverBudget => DspBufferMilliseconds > 0d && MaximumCallbackMilliseconds > DspBufferMilliseconds * 0.25d;
    public long PublishedTimelineSample => publishedSnapshot != null ? publishedSnapshot.TimelineSample : 0;
    /// <summary>
    /// Render position owned by the audio thread. The main thread reads it to place
    /// on-demand events safely ahead of the audio that has already been rendered.
    /// </summary>
    public long AudioCursorSample => Interlocked.Read(ref audioCursorSample);
    public bool IsRenderingReverse => publishedSnapshot != null && publishedSnapshot.Direction == PcmPlaybackDirection.Reverse;
    public long MissingCachedFrames => Interlocked.Read(ref missingCachedFrames);
    public long CachedSourceFrames => Interlocked.Read(ref cachedSourceFrames);
    public PcmPlaybackDirection RenderDirection => publishedSnapshot != null ? publishedSnapshot.Direction : PcmPlaybackDirection.Forward;
    public ulong DiagnosticSourceId => unchecked((ulong)Interlocked.Read(ref diagnosticSourceId));
    public long DiagnosticSourceActiveFrames => Interlocked.Read(ref diagnosticSourceActiveFrames);
    public int PublishedDiagnosticEventCount => publishedSnapshot == null ? 0 : CountSourceEvents(publishedSnapshot.Events, publishedSnapshot.EventCount, DiagnosticSourceId);
    public ulong LastDiagnosticEventId => unchecked((ulong)Interlocked.Read(ref diagnosticEventId));
    public long LastDiagnosticEventFirstSourceFrame => Interlocked.Read(ref diagnosticEventFirstSourceFrame);
    public long DiagnosticEventDiscontinuities => Interlocked.Read(ref diagnosticEventDiscontinuities);

    /// <summary>Configures the source whose post-mix contribution is captured for the KC063 waveform readout.</summary>
    public void SetDiagnosticSourceId(ulong sourceId) => Interlocked.Exchange(ref diagnosticSourceId, unchecked((long)sourceId));

    /// <summary>
    /// Copies the newest captured frames for the configured diagnostic source.
    /// This is main-thread-only and never allocates. Returned samples are the
    /// stereo PCM sent to the streaming AudioClip, after per-sound gain.
    /// </summary>
    public int CopyDiagnosticSourceHistory(float[] destination)
    {
        if (destination == null || destination.Length == 0 || diagnosticSourceHistory == null)
        {
            return 0;
        }

        var destinationFrames = destination.Length / OutputChannels;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var versionBefore = Volatile.Read(ref diagnosticHistoryVersion);
            if ((versionBefore & 1) != 0) continue;
            var availableFrames = Mathf.Min(destinationFrames, Volatile.Read(ref diagnosticHistoryFrameCount));
            Array.Clear(destination, 0, destination.Length);
            var firstFrame = diagnosticHistoryWriteFrame - availableFrames;
            if (firstFrame < 0) firstFrame += diagnosticSourceHistory.Length / OutputChannels;
            for (var frame = 0; frame < availableFrames; frame++)
            {
                var sourceFrame = (firstFrame + frame) % (diagnosticSourceHistory.Length / OutputChannels);
                var sourceOffset = sourceFrame * OutputChannels;
                var destinationOffset = (destinationFrames - availableFrames + frame) * OutputChannels;
                destination[destinationOffset] = diagnosticSourceHistory[sourceOffset];
                destination[destinationOffset + 1] = diagnosticSourceHistory[sourceOffset + 1];
            }
            var versionAfter = Volatile.Read(ref diagnosticHistoryVersion);
            if (versionBefore == versionAfter) return availableFrames;
        }

        return 0;
    }

    private void Awake()
    {
        sampleRate = AudioSettings.outputSampleRate > 0 ? AudioSettings.outputSampleRate : 48000;
        AudioSettings.GetDSPBufferSize(out dspBufferFrames, out _);
        timelineEvents = Array.Empty<PcmStreamEvent>();
        cacheSnapshot = PcmCacheSnapshot.Empty;
        diagnosticSourceScratch = new float[Mathf.Max(4096, dspBufferFrames * 4) * OutputChannels];
        diagnosticSourceHistory = new float[Mathf.Max(1, sampleRate * DiagnosticHistorySeconds) * OutputChannels];
        CreateOutput();
        PublishSnapshot(force: true);
    }

    private void Start()
    {
        if (autoStart && outputSource != null)
        {
            outputSource.Play();
        }
    }

    private void Update() => PublishSnapshot(force: false);

    private void OnDestroy()
    {
        if (outputSource != null)
        {
            outputSource.Stop();
        }

        if (streamClip != null)
        {
            Destroy(streamClip);
        }
    }

    private void CreateOutput()
    {
        outputSource = GetComponent<AudioSource>();
        outputSource.playOnAwake = false;
        outputSource.loop = true;
        outputSource.spatialBlend = 0f;
        outputSource.volume = masterGain;

        // The clip length only bounds Unity's virtual stream timeline. Callback
        // data is generated per DSP request and is independent of this length.
        streamClip = AudioClip.Create("KC063_PCM_Stream", sampleRate, OutputChannels, sampleRate, true, OnPcmRead);
        outputSource.clip = streamClip;
    }

    /// <summary>
    /// Publishes prepared PCM events. This method must be called on Unity's
    /// main thread; callers must never mutate the supplied array afterwards.
    /// </summary>
    public void SetTimelineEvents(PcmStreamEvent[] events)
    {
        timelineEvents = events ?? Array.Empty<PcmStreamEvent>();
        PublishSnapshot(force: true);
    }

    /// <summary>Main-thread cache publication. The supplied block arrays must never be mutated afterwards.</summary>
    public void SetCacheSnapshot(PcmCacheSnapshot cache)
    {
        cacheSnapshot = cache ?? PcmCacheSnapshot.Empty;
        PublishSnapshot(force: true);
    }

    private void PublishSnapshot(bool force)
    {
        var manager = TimeRewindManager.Instance;
        var frameId = manager != null && manager.CurrentTimelineFrameId >= 0 ? manager.CurrentTimelineFrameId : Time.frameCount;
        var timelineSample = frameId * Mathf.Max(1, Mathf.RoundToInt(Time.fixedDeltaTime * sampleRate));
        var direction = manager != null && manager.IsRewindingFor(this)
            ? PcmPlaybackDirection.Reverse
            : PcmPlaybackDirection.Forward;
        if (!force && timelineSample == lastPublishedTimelineSample && direction == lastPublishedDirection)
        {
            return;
        }

        lastPublishedTimelineSample = timelineSample;
        lastPublishedDirection = direction;
        // Allocation is deliberately confined to the main thread. The audio
        // callback observes an immutable reference and never writes it.
        Volatile.Write(ref publishedSnapshot, new RenderSnapshot(timelineSample, direction, timelineEvents, timelineEvents.Length, cacheSnapshot));
    }

    private void OnPcmRead(float[] data)
    {
        var callbackStartTicks = Stopwatch.GetTimestamp();
        var allocationAtStart = GC.GetAllocatedBytesForCurrentThread();
        if (audioThreadAllocationBaseline == 0)
        {
            audioThreadAllocationBaseline = allocationAtStart;
        }

        var snapshot = Volatile.Read(ref publishedSnapshot);
        var frameCount = data.Length / OutputChannels;
        if (snapshot == null)
        {
            Array.Clear(data, 0, data.Length);
            return;
        }

        // The simulation and audio clocks have different cadences. Re-seeking on every
        // fixed frame made the result depend on DSP-buffer phase, so the cursor runs
        // freely while a one-shot is active. A correction must never step over audio:
        // clamping the target to the next un-rendered one-shot onset keeps that event's
        // head intact, and the cursor then slews toward the target in small steps
        // instead of jumping, which used to skip or repeat an audible chunk.
        var safetyFrames = dspBufferFrames * 2L;
        var targetCursor = snapshot.Direction == PcmPlaybackDirection.Forward
            ? Math.Max(0L, snapshot.TimelineSample - safetyFrames)
            : Math.Max(0L, snapshot.TimelineSample + safetyFrames);
        if (snapshot.Direction == PcmPlaybackDirection.Forward)
        {
            var nextOnset = FindNextNonLoopingEventStart(snapshot, audioCursorSample);
            if (nextOnset >= 0L && targetCursor > nextOnset)
            {
                targetCursor = nextOnset;
            }
        }

        var phaseCorrectionThreshold = dspBufferFrames * (long)Mathf.Max(1, phaseCorrectionThresholdBuffers);
        var oneShotIsActive = HasActiveNonLoopingEvent(snapshot, audioCursorSample, frameCount);
        if (observedSnapshot == null || snapshot.Direction != observedDirection)
        {
            audioCursorSample = targetCursor;
        }
        else if (!oneShotIsActive && Math.Abs(targetCursor - audioCursorSample) > phaseCorrectionThreshold)
        {
            var maxStep = Math.Max(1L, frameCount / Math.Max(1, correctionSlewDivisor));
            audioCursorSample = MoveToward(audioCursorSample, targetCursor, maxStep);
        }

        observedSnapshot = snapshot;
        observedDirection = snapshot.Direction;

        var renderStartSample = audioCursorSample;
        var active = PcmMixerCore.MixStreams(data, OutputChannels, renderStartSample, frameCount, snapshot.Direction, snapshot.Events, snapshot.EventCount, snapshot.Cache, out var missingFrames);
        RecordDiagnosticEvent(snapshot, renderStartSample, frameCount);
        CaptureDiagnosticSource(snapshot, renderStartSample, frameCount);
        // TimeRewindManager clamps its history at its oldest captured frame.
        // Mirror that lower bound here so the audio callback cannot drift into
        // negative timeline samples while the rewind key remains held.
        audioCursorSample = Math.Max(0L, audioCursorSample + frameCount * (int)snapshot.Direction);
        Volatile.Write(ref activeVoiceCount, active);
        if (missingFrames > 0)
        {
            Interlocked.Add(ref missingCachedFrames, missingFrames);
        }
        if (active > 0)
        {
            Interlocked.Add(ref cachedSourceFrames, Math.Max(0, frameCount - missingFrames));
        }

        var elapsed = Stopwatch.GetTimestamp() - callbackStartTicks;
        Interlocked.Increment(ref callbackCount);
        Interlocked.Add(ref totalCallbackTicks, elapsed);
        UpdateMaximumTicks(elapsed);
        var allocationDelta = GC.GetAllocatedBytesForCurrentThread() - allocationAtStart;
        Volatile.Write(ref callbackAllocatedBytes, allocationDelta > int.MaxValue ? int.MaxValue : (int)allocationDelta);
    }

    private void CaptureDiagnosticSource(RenderSnapshot snapshot, long renderStartSample, int frameCount)
    {
        var sourceId = unchecked((ulong)Interlocked.Read(ref diagnosticSourceId));
        if (sourceId == 0UL || diagnosticSourceScratch == null || diagnosticSourceHistory == null || frameCount * OutputChannels > diagnosticSourceScratch.Length)
        {
            return;
        }

        var diagnosticActive = PcmMixerCore.MixStreamsForSource(diagnosticSourceScratch, OutputChannels, renderStartSample, frameCount, snapshot.Direction, snapshot.Events, snapshot.EventCount, snapshot.Cache, sourceId, out _);
        if (diagnosticActive > 0) Interlocked.Add(ref diagnosticSourceActiveFrames, frameCount);
        Interlocked.Increment(ref diagnosticHistoryVersion);
        var historyFrames = diagnosticSourceHistory.Length / OutputChannels;
        for (var frame = 0; frame < frameCount; frame++)
        {
            var sourceOffset = frame * OutputChannels;
            var destinationOffset = diagnosticHistoryWriteFrame * OutputChannels;
            diagnosticSourceHistory[destinationOffset] = diagnosticSourceScratch[sourceOffset];
            diagnosticSourceHistory[destinationOffset + 1] = diagnosticSourceScratch[sourceOffset + 1];
            diagnosticHistoryWriteFrame = (diagnosticHistoryWriteFrame + 1) % historyFrames;
        }
        diagnosticHistoryFrameCount = Math.Min(historyFrames, diagnosticHistoryFrameCount + frameCount);
        Interlocked.Increment(ref diagnosticHistoryVersion);
    }

    private void UpdateMaximumTicks(long candidate)
    {
        while (true)
        {
            var current = Interlocked.Read(ref maxCallbackTicks);
            if (candidate <= current || Interlocked.CompareExchange(ref maxCallbackTicks, candidate, current) == current)
            {
                return;
            }
        }
    }

    private static double TicksToMilliseconds(long ticks) => ticks * 1000d / Stopwatch.Frequency;

    private static long MoveToward(long current, long target, long maxStep)
    {
        var delta = target - current;
        if (Math.Abs(delta) <= maxStep)
        {
            return target;
        }

        return current + (delta > 0L ? maxStep : -maxStep);
    }

    /// <summary>
    /// Start sample of the earliest non-looping event that begins after the cursor, or -1
    /// when no one-shot is pending. A forward correction is clamped to this value so the
    /// head of an upcoming event is always rendered instead of being stepped over.
    /// </summary>
    private static long FindNextNonLoopingEventStart(RenderSnapshot snapshot, long cursorSample)
    {
        var next = -1L;
        for (var index = 0; index < snapshot.EventCount && index < snapshot.Events.Length; index++)
        {
            var sound = snapshot.Events[index];
            if (sound.Loop || sound.SourceFrameCount <= 0L || sound.StartSample <= cursorSample)
            {
                continue;
            }

            if (next < 0L || sound.StartSample < next)
            {
                next = sound.StartSample;
            }
        }

        return next;
    }

    private static bool HasActiveNonLoopingEvent(RenderSnapshot snapshot, long timelineStartSample, int frameCount)
    {
        var direction = (int)snapshot.Direction;
        var timelineEndSample = timelineStartSample + Math.Max(0, frameCount - 1) * direction;
        var lower = Math.Min(timelineStartSample, timelineEndSample);
        var upper = Math.Max(timelineStartSample, timelineEndSample);
        for (var index = 0; index < snapshot.EventCount && index < snapshot.Events.Length; index++)
        {
            var sound = snapshot.Events[index];
            if (!sound.Loop && sound.SourceFrameCount > 0 && sound.StartSample <= upper && sound.StartSample + sound.SourceFrameCount - 1 >= lower)
            {
                return true;
            }
        }
        return false;
    }

    private void RecordDiagnosticEvent(RenderSnapshot snapshot, long renderStartSample, int frameCount)
    {
        var sourceId = unchecked((ulong)Interlocked.Read(ref diagnosticSourceId));
        if (sourceId == 0UL) return;
        var direction = (int)snapshot.Direction;
        var renderEndSample = renderStartSample + Math.Max(0, frameCount - 1) * direction;
        var lower = Math.Min(renderStartSample, renderEndSample);
        var upper = Math.Max(renderStartSample, renderEndSample);
        for (var index = 0; index < snapshot.EventCount && index < snapshot.Events.Length; index++)
        {
            var sound = snapshot.Events[index];
            if (sound.SourceId != sourceId || sound.Loop || sound.StartSample > upper || sound.StartSample + sound.SourceFrameCount - 1 < lower) continue;
            var firstTimelineSample = direction == 1 ? Math.Max(renderStartSample, sound.StartSample) : Math.Min(renderStartSample, sound.StartSample + sound.SourceFrameCount - 1);
            var firstSourceFrame = firstTimelineSample - sound.StartSample;
            var id = unchecked((long)sound.EventId);
            if (Interlocked.Read(ref diagnosticEventId) != id)
            {
                Interlocked.Exchange(ref diagnosticEventId, id);
                Interlocked.Exchange(ref diagnosticEventFirstSourceFrame, firstSourceFrame);
            }
            else if (firstSourceFrame != Interlocked.Read(ref diagnosticEventExpectedNextSourceFrame))
            {
                Interlocked.Increment(ref diagnosticEventDiscontinuities);
            }
            var eventEndSample = sound.StartSample + sound.SourceFrameCount - 1;
            var lastTimelineSample = direction == 1
                ? Math.Min(renderEndSample, eventEndSample)
                : Math.Max(renderEndSample, sound.StartSample);
            Interlocked.Exchange(ref diagnosticEventExpectedNextSourceFrame, lastTimelineSample - sound.StartSample + direction);
            return;
        }
    }

    private static int CountSourceEvents(PcmStreamEvent[] events, int eventCount, ulong sourceId)
    {
        var count = 0;
        for (var index = 0; events != null && index < Math.Min(eventCount, events.Length); index++) if (events[index].SourceId == sourceId) count++;
        return count;
    }
}
