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

    private sealed class RenderSnapshot
    {
        public RenderSnapshot(long timelineSample, PcmPlaybackDirection direction, PcmSoundEvent[] events, int eventCount)
        {
            TimelineSample = timelineSample;
            Direction = direction;
            Events = events;
            EventCount = eventCount;
        }

        public long TimelineSample { get; }
        public PcmPlaybackDirection Direction { get; }
        public PcmSoundEvent[] Events { get; }
        public int EventCount { get; }
    }

    [SerializeField, Range(0.05f, 1f)] private float masterGain = 0.25f;
    [SerializeField] private bool autoStart = true;

    private AudioSource outputSource;
    private AudioClip streamClip;
    private PcmSoundEvent[] timelineEvents;
    private RenderSnapshot publishedSnapshot;
    private long lastPublishedTimelineSample = long.MinValue;
    private PcmPlaybackDirection lastPublishedDirection;
    private long audioCursorSample;
    private RenderSnapshot observedSnapshot;
    private int sampleRate;
    private int dspBufferFrames;
    private long callbackCount;
    private long totalCallbackTicks;
    private long maxCallbackTicks;
    private int activeVoiceCount;
    private int callbackAllocatedBytes;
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
    public bool IsRenderingReverse => publishedSnapshot != null && publishedSnapshot.Direction == PcmPlaybackDirection.Reverse;

    private void Awake()
    {
        sampleRate = AudioSettings.outputSampleRate > 0 ? AudioSettings.outputSampleRate : 48000;
        AudioSettings.GetDSPBufferSize(out dspBufferFrames, out _);
        timelineEvents = Array.Empty<PcmSoundEvent>();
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
    public void SetTimelineEvents(PcmSoundEvent[] events)
    {
        timelineEvents = events ?? Array.Empty<PcmSoundEvent>();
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
        Volatile.Write(ref publishedSnapshot, new RenderSnapshot(timelineSample, direction, timelineEvents, timelineEvents.Length));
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

        if (!ReferenceEquals(snapshot, observedSnapshot))
        {
            observedSnapshot = snapshot;
            audioCursorSample = snapshot.TimelineSample;
        }

        var active = PcmMixerCore.Mix(data, OutputChannels, audioCursorSample, frameCount, snapshot.Events, snapshot.EventCount);
        // TimeRewindManager clamps its history at its oldest captured frame.
        // Mirror that lower bound here so the audio callback cannot drift into
        // negative timeline samples while the rewind key remains held.
        audioCursorSample = Math.Max(0L, audioCursorSample + frameCount * (int)snapshot.Direction);
        Volatile.Write(ref activeVoiceCount, active);

        var elapsed = Stopwatch.GetTimestamp() - callbackStartTicks;
        Interlocked.Increment(ref callbackCount);
        Interlocked.Add(ref totalCallbackTicks, elapsed);
        UpdateMaximumTicks(elapsed);
        var allocationDelta = GC.GetAllocatedBytesForCurrentThread() - allocationAtStart;
        Volatile.Write(ref callbackAllocatedBytes, allocationDelta > int.MaxValue ? int.MaxValue : (int)allocationDelta);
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
}
