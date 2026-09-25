using System;
using System.Diagnostics;
using System.Threading;
using UnityEngine;

/// <summary>
/// Voice-based PCM stream output.
///
/// The main thread owns the timeline and the event log; it turns "what should be audible now"
/// into <see cref="PcmVoiceCommand"/> batches and publishes them together with the PCM cache and
/// the current transport rate. The audio thread owns the voice table: each voice advances its own
/// playhead by exactly Rate × TransportRate per output frame, so a continuous stream is never
/// skipped or repeated in order to chase the timeline.
///
/// Diagnostics that a caller needs (for example a waveform readout in a validation scene) go through
/// the generic capture hook: <see cref="SetCaptureSourceId"/> / <see cref="CopyCaptureHistory"/>.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(AudioSource))]
public sealed class PcmAudioOutput : MonoBehaviour, IPcmVoiceOutput
{
    private const int OutputChannels = 2;
    private const int InternalChunkMilliseconds = 20;
    private const int DiagnosticHistorySeconds = 1;
    /// <summary>Voice slots. The project caps simultaneous sources at 30; two slots are slack.</summary>
    public const int MaxVoices = 32;
    /// <summary>Command ring size. The main thread publishes a handful of commands per frame.</summary>
    public const int MaxQueuedCommands = 1024;
    private const double MaxTransportRate = 32d;

    [SerializeField, Range(0.05f, 1f)] private float masterGain = 0.25f;
    [SerializeField] private bool autoStart = true;
    [Tooltip("Dedicated AudioSource for the PCM stream. Leave empty to use the AudioSource on this GameObject.")]
    [SerializeField] private AudioSource outputSourceOverride;
    [SerializeField, Tooltip("Hermite interpolation for fractional playback rates. At ±1 the playhead is integral and interpolation is exact either way.")]
    private bool useHermiteInterpolation = true;
    [SerializeField, Tooltip("Generate audio in OnAudioFilterRead instead of streaming an AudioClip. The stream path carries Unity's ~400 ms internal pre-buffer; the filter path does not. Kept as a switch for A/B and rollback.")]
    private bool useFilterReadOutput = true;

    private AudioSource outputSource;
    private AudioClip streamClip;
    private AudioClip filterSilenceClip;

    // ---- published to the audio thread: immutable references and atomic scalars only ----
    private PcmCacheSnapshot cacheSnapshot = PcmCacheSnapshot.Empty;
    private double transportRate = 1d;
    private int publishedTimeSpeed;
    private bool publishedTimelineFrozen;
    private long publishedTimelineSample;
    private bool publishedReverseTransport;

    // ---- shared: lock-free single-producer / single-consumer command ring ----
    private readonly PcmVoiceCommandQueue commandQueue = new(MaxQueuedCommands);

    // ---- main thread only ----
    private long lastTimelineFrameId;
    private bool hasTimelineFrameId;
    private long timelineInvalidFrameCount;

    // ---- audio thread only ----
    private readonly PcmVoice[] voices = new PcmVoice[MaxVoices];
    private long nextStartOrder;
    private float[] diagnosticSourceScratch;
    private float[] diagnosticSourceHistory;
    private int diagnosticHistoryWriteFrame;
    private int diagnosticHistoryFrameCount;
    private int diagnosticHistoryVersion;
    [ThreadStatic] private static long audioThreadAllocationBaseline;

    // ---- cross-thread counters ----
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
    private long diagnosticSourceActiveFrames;
    private long startedVoiceCount;
    private long stoppedVoiceCount;
    private long seekCommandCount;
    private long appliedCommandCount;
    private long stolenVoiceCount;
    private long rejectedVoiceCount;
    private long lastStartedVoiceId;
    private long lastStartedVoiceSourceFrame;
    // Advisory read-back of the audio-thread voice table so the main thread can measure drift.
    // Written only by the audio thread, read only by the main thread, guarded by a seqlock.
    private readonly long[] publishedVoiceIds = new long[MaxVoices];
    private readonly double[] publishedVoicePlayheads = new double[MaxVoices];
    private int publishedVoiceCount;
    private int voiceSnapshotVersion;

    public int SampleRate => sampleRate;
    /// <summary>True when the PCM stream owns its own AudioSource instead of sharing the GameObject's.</summary>
    public bool HasDedicatedSource => outputSourceOverride != null;
    public int DspBufferFrames => dspBufferFrames;
    public int InternalChunkFrames => Mathf.RoundToInt(sampleRate * (InternalChunkMilliseconds / 1000f));
    public int VoiceCapacity => MaxVoices;
    public int ActiveVoiceCount => Volatile.Read(ref activeVoiceCount);
    public long CallbackCount => Interlocked.Read(ref callbackCount);
    public int CallbackAllocatedBytes => Volatile.Read(ref callbackAllocatedBytes);
    public double AverageCallbackMilliseconds => CallbackCount == 0 ? 0d : TicksToMilliseconds(Interlocked.Read(ref totalCallbackTicks)) / CallbackCount;
    public double MaximumCallbackMilliseconds => TicksToMilliseconds(Interlocked.Read(ref maxCallbackTicks));
    public double DspBufferMilliseconds => sampleRate <= 0 ? 0d : dspBufferFrames * 1000d / sampleRate;
    public bool IsOverBudget => DspBufferMilliseconds > 0d && MaximumCallbackMilliseconds > DspBufferMilliseconds * 0.25d;
    public long PublishedTimelineSample => Interlocked.Read(ref publishedTimelineSample);
    /// <summary>True while the game is rewinding; audio plays backwards at the transport rate.</summary>
    public bool IsReverseTransport => Volatile.Read(ref publishedReverseTransport);
    /// <summary>
    /// Discrete time-axis speed published with the timeline: negative rewinds, 0 freezes the time
    /// axis (and therefore the audio), positive plays forward. It is 0 outside a time-control session
    /// as well, where <see cref="IsReverseTransport"/> is false and the transport runs at +1.
    /// </summary>
    public int PublishedTimeSpeed => Volatile.Read(ref publishedTimeSpeed);
    /// <summary>
    /// True while the world simulation is held outside a rewind session (the death freeze). It is
    /// false during a rewind session, so undoing a death by rewinding hands the transport straight
    /// back to the rewind path instead of staying muted.
    /// </summary>
    public bool PublishedTimelineFrozen => Volatile.Read(ref publishedTimelineFrozen);
    public double TransportRate => Volatile.Read(ref transportRate);
    public long MissingCachedFrames => Interlocked.Read(ref missingCachedFrames);
    public long CachedSourceFrames => Interlocked.Read(ref cachedSourceFrames);
    public long StartedVoiceCount => Interlocked.Read(ref startedVoiceCount);
    public long StoppedVoiceCount => Interlocked.Read(ref stoppedVoiceCount);
    /// <summary>Seek commands applied. Normal playback must keep this at zero.</summary>
    public long SeekCommandCount => Interlocked.Read(ref seekCommandCount);
    public long AppliedCommandCount => Interlocked.Read(ref appliedCommandCount);
    /// <summary>
    /// Frames in which the rewind manager had no valid timeline frame. The published timeline
    /// sample deliberately holds its last value on those frames: falling back to
    /// <see cref="Time.frameCount"/> switches to an unrelated scale, which the drift controller
    /// would read as a divergence of tens of seconds and answer with a re-seek.
    /// </summary>
    public long TimelineInvalidFrameCount => Interlocked.Read(ref timelineInvalidFrameCount);
    public long PendingCommandCount => commandQueue.PendingCount;
    public long DroppedCommandCount => commandQueue.DroppedCount;
    public long StolenVoiceCount => Interlocked.Read(ref stolenVoiceCount);
    /// <summary>Starts dropped because every slot already held an equal-or-higher priority voice.</summary>
    public long RejectedVoiceCount => Interlocked.Read(ref rejectedVoiceCount);
    public ulong LastStartedVoiceId => unchecked((ulong)Interlocked.Read(ref lastStartedVoiceId));
    public long LastStartedVoiceSourceFrame => Interlocked.Read(ref lastStartedVoiceSourceFrame);
    /// <summary>Source currently wired to the capture hook (0 = none).</summary>
    public ulong CaptureSourceId => unchecked((ulong)Interlocked.Read(ref diagnosticSourceId));
    /// <summary>Frames in which the captured source was audible. Informational.</summary>
    public long CapturedSourceActiveFrames => Interlocked.Read(ref diagnosticSourceActiveFrames);

    /// <summary>
    /// Reads the playhead the audio thread currently has for a voice. Returns false while the
    /// voice is not active. Values are advisory: they are a seqlock snapshot, not a synchronised read.
    /// </summary>
    public bool TryGetVoicePlayhead(ulong voiceId, out double playheadFrames)
    {
        playheadFrames = 0d;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var versionBefore = Volatile.Read(ref voiceSnapshotVersion);
            if ((versionBefore & 1) != 0)
            {
                continue;
            }

            var count = Math.Min(Volatile.Read(ref publishedVoiceCount), MaxVoices);
            var found = false;
            var value = 0d;
            for (var index = 0; index < count; index++)
            {
                if (unchecked((ulong)publishedVoiceIds[index]) != voiceId)
                {
                    continue;
                }

                value = publishedVoicePlayheads[index];
                found = true;
                break;
            }

            if (Volatile.Read(ref voiceSnapshotVersion) != versionBefore)
            {
                continue;
            }

            playheadFrames = value;
            return found;
        }

        return false;
    }

    private void PublishVoicePlayheadSnapshot()
    {
        Interlocked.Increment(ref voiceSnapshotVersion);
        var count = 0;
        for (var slot = 0; slot < voices.Length && count < MaxVoices; slot++)
        {
            if (!voices[slot].Active)
            {
                continue;
            }

            publishedVoiceIds[count] = unchecked((long)voices[slot].VoiceId);
            publishedVoicePlayheads[count] = voices[slot].PlayheadFrames;
            count++;
        }

        Volatile.Write(ref publishedVoiceCount, count);
        Interlocked.Increment(ref voiceSnapshotVersion);
    }

    private void Awake()
    {
        sampleRate = AudioSettings.outputSampleRate > 0 ? AudioSettings.outputSampleRate : 48000;
        AudioSettings.GetDSPBufferSize(out dspBufferFrames, out _);
        CreateOutput();
        diagnosticSourceScratch = new float[Mathf.Max(1, dspBufferFrames * 8) * OutputChannels];
        diagnosticSourceHistory = new float[Mathf.Max(1, sampleRate * DiagnosticHistorySeconds) * OutputChannels];
    }

    private void Start()
    {
        if (autoStart && outputSource != null)
        {
            outputSource.Play();
        }
    }

    private void Update()
    {
        // The timeline stays frame-quantized, exactly as before, so downstream timeline math
        // (prefetch, velocity, event log) keeps its existing semantics.
        var manager = TimeRewindManager.Instance;
        var frameId = manager != null ? manager.CurrentTimelineFrameId : -1L;
        if (frameId < 0L)
        {
            // The manager has no valid frame yet (before the first capture) or its branch is
            // momentarily invalid. Hold the last sample instead of switching scales.
            Interlocked.Increment(ref timelineInvalidFrameCount);
            frameId = hasTimelineFrameId ? lastTimelineFrameId : Time.frameCount;
        }

        lastTimelineFrameId = frameId;
        hasTimelineFrameId = true;
        var timelineSample = frameId * Mathf.Max(1, Mathf.RoundToInt(Time.fixedDeltaTime * sampleRate));
        Interlocked.Exchange(ref publishedTimelineSample, timelineSample);
        Volatile.Write(ref publishedReverseTransport, manager != null && manager.IsRewindingFor(this));
        Volatile.Write(ref publishedTimeSpeed, manager != null ? manager.CurrentTimeSpeed : 0);
        Volatile.Write(
            ref publishedTimelineFrozen,
            manager != null && manager.IsDeathFreezeActive && !manager.IsRewindingFor(this));
    }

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

        if (filterSilenceClip != null)
        {
            Destroy(filterSilenceClip);
        }
    }

    private void CreateOutput()
    {
        outputSource = outputSourceOverride != null ? outputSourceOverride : GetComponent<AudioSource>();
        if (outputSource == null)
        {
            UnityEngine.Debug.LogError("[PcmAudioOutput] no AudioSource available for the PCM stream.", this);
            enabled = false;
            return;
        }

        outputSource.playOnAwake = false;
        outputSource.loop = true;
        outputSource.spatialBlend = 0f;

        if (useFilterReadOutput)
        {
            // The AudioSource only has to keep producing DSP blocks; the audio is generated in
            // OnAudioFilterRead (through the bridge on this GameObject) and the master gain is applied
            // there, so the source volume stays neutral. A resident (non-streaming) silent clip is
            // enough to keep the source playing, and being resident it has none of the streaming
            // path's ~400 ms pre-buffer.
            outputSource.volume = 1f;
            filterSilenceClip = AudioClip.Create("PCM_FilterSilence", sampleRate, OutputChannels, sampleRate, false);
            outputSource.clip = filterSilenceClip;
            EnsureFilterReadBridge();
            return;
        }

        outputSource.volume = masterGain;
        // Legacy streaming path (kept for A/B and rollback): the clip length only bounds Unity's
        // virtual stream timeline; callback data is generated per DSP request.
        streamClip = AudioClip.Create("KC063_PCM_Stream", sampleRate, OutputChannels, sampleRate, true, OnPcmRead);
        outputSource.clip = streamClip;
    }

    /// <summary>
    /// Unity only calls OnAudioFilterRead on components of the GameObject that owns the AudioSource,
    /// so the bridge is attached to whichever object the output source lives on (the dedicated child
    /// source in the prefab, or this GameObject when no override is set).
    /// </summary>
    private void EnsureFilterReadBridge()
    {
        var bridgeHost = outputSource.gameObject;
        var bridge = bridgeHost.GetComponent<PcmFilterReadBridge>();
        if (bridge == null)
        {
            bridge = bridgeHost.AddComponent<PcmFilterReadBridge>();
        }

        bridge.Bind(this);
    }

    /// <summary>Main-thread cache publication. The supplied snapshot must never be mutated afterwards.</summary>
    public void SetCacheSnapshot(PcmCacheSnapshot cache)
    {
        Volatile.Write(ref cacheSnapshot, cache ?? PcmCacheSnapshot.Empty);
    }

    /// <summary>
    /// Queues one voice command for the audio thread. Returns false only when the ring is full,
    /// which means the audio thread has stopped draining and the caller must retry next frame.
    /// </summary>
    public bool TryEnqueueVoiceCommand(in PcmVoiceCommand command) => commandQueue.TryEnqueue(command);

    /// <summary>Transport rate in output frames per output frame: +1 forward, negative rewind.</summary>
    public void SetTransportRate(double rate)
    {
        if (double.IsNaN(rate) || double.IsInfinity(rate))
        {
            rate = 1d;
        }

        Volatile.Write(ref transportRate, Math.Max(-MaxTransportRate, Math.Min(MaxTransportRate, rate)));
    }

    /// <summary>Configures the source whose post-mix contribution is captured by the opt-in capture hook.</summary>
    public void SetCaptureSourceId(ulong sourceId) => Interlocked.Exchange(ref diagnosticSourceId, unchecked((long)sourceId));

    /// <summary>Legacy streaming entry point (an AudioClip PCM reader). Gain stays on the source volume.</summary>
    private void OnPcmRead(float[] data) => FillBlock(data, OutputChannels, applyMasterGain: false);

    /// <summary>
    /// Filter-read entry point: the bridge on the output AudioSource calls this every DSP block. The
    /// source runs at unity volume, so the master gain is applied here instead.
    /// </summary>
    public void FillOutputBlock(float[] data, int channels) =>
        FillBlock(data, channels > 0 ? channels : OutputChannels, applyMasterGain: true);

    private void FillBlock(float[] data, int destinationChannels, bool applyMasterGain)
    {
        var callbackStartTicks = Stopwatch.GetTimestamp();
        var allocationAtStart = GC.GetAllocatedBytesForCurrentThread();
        if (audioThreadAllocationBaseline == 0)
        {
            audioThreadAllocationBaseline = allocationAtStart;
        }

        var frameCount = destinationChannels > 0 ? data.Length / destinationChannels : 0;
        if (frameCount <= 0)
        {
            return;
        }

        DrainCommands();

        // The waveform capture hook describes the stereo mix, so it only applies while the destination
        // layout matches the mixer's output layout.
        var stereoLayout = destinationChannels == OutputChannels;
        var rate = Volatile.Read(ref transportRate);
        var cache = Volatile.Read(ref cacheSnapshot) ?? PcmCacheSnapshot.Empty;
        var sourceId = unchecked((ulong)Interlocked.Read(ref diagnosticSourceId));
        var active = PcmVoiceMixer.Mix(
            data,
            destinationChannels,
            voices,
            MaxVoices,
            rate,
            cache,
            useHermiteInterpolation,
            sourceId,
            diagnosticSourceScratch,
            out var missingFrames,
            out var stoppedVoices);

        Volatile.Write(ref activeVoiceCount, active);
        if (missingFrames > 0)
        {
            Interlocked.Add(ref missingCachedFrames, missingFrames);
        }

        if (active > 0)
        {
            Interlocked.Add(ref cachedSourceFrames, Math.Max(0, frameCount - missingFrames));
        }

        if (stoppedVoices > 0)
        {
            Interlocked.Add(ref stoppedVoiceCount, stoppedVoices);
        }

        if (sourceId != 0UL && stereoLayout)
        {
            CaptureDiagnosticHistory(frameCount, active);
        }

        if (applyMasterGain)
        {
            ApplyMasterGain(data);
        }

        PublishVoicePlayheadSnapshot();

        var elapsed = Stopwatch.GetTimestamp() - callbackStartTicks;
        Interlocked.Increment(ref callbackCount);
        Interlocked.Add(ref totalCallbackTicks, elapsed);
        UpdateMaximumTicks(elapsed);
        var allocationDelta = GC.GetAllocatedBytesForCurrentThread() - allocationAtStart;
        Volatile.Write(ref callbackAllocatedBytes, allocationDelta > int.MaxValue ? int.MaxValue : (int)allocationDelta);
    }

    /// <summary>
    /// Applies the output gain when the AudioSource itself runs at unity volume (filter-read path).
    /// Done after the mixer's clamp, so the scaled result can never clip — the same net level the
    /// legacy path produces by putting the gain on the source volume.
    /// </summary>
    private void ApplyMasterGain(float[] data)
    {
        var gain = masterGain;
        for (var index = 0; index < data.Length; index++)
        {
            data[index] *= gain;
        }
    }

    private void DrainCommands()
    {
        while (commandQueue.TryDequeue(out var command))
        {
            switch (command.Kind)
            {
                case PcmVoiceCommandKind.StopAll:
                    for (var slot = 0; slot < voices.Length; slot++)
                    {
                        voices[slot].Active = false;
                    }

                    break;
                case PcmVoiceCommandKind.Stop:
                    StopVoice(command.VoiceId);
                    break;
                case PcmVoiceCommandKind.Seek:
                    SeekVoice(command);
                    break;
                case PcmVoiceCommandKind.SetRate:
                    SetVoiceRate(command);
                    break;
                case PcmVoiceCommandKind.SetGain:
                    SetVoiceGain(command);
                    break;
                default:
                    StartVoice(command);
                    break;
            }

            Interlocked.Increment(ref appliedCommandCount);
        }
    }

    private void StartVoice(PcmVoiceCommand command)
    {
        if (!PcmVoiceMixer.TrySelectSlot(voices, MaxVoices, command.Priority, out var slot, out var stolen))
        {
            // Everything playing outranks this Start (BGM is protected this way): drop it, the
            // scheduler's start-grace path will re-issue later if it still matters.
            Interlocked.Increment(ref rejectedVoiceCount);
            return;
        }

        if (stolen)
        {
            Interlocked.Increment(ref stolenVoiceCount);
        }

        voices[slot] = new PcmVoice
        {
            VoiceId = command.VoiceId,
            SourceId = command.SourceId,
            PlayheadFrames = command.PlayheadFrames,
            Rate = command.Rate,
            Channels = command.Channels,
            FrameCount = command.FrameCount,
            Loop = command.Loop,
            Gain = command.Gain,
            Priority = command.Priority,
            GainLeft = command.GainLeft >= 0f && command.GainRight >= 0f ? command.GainLeft : 0f,
            GainRight = command.GainLeft >= 0f && command.GainRight >= 0f ? command.GainRight : 0f,
            Active = true,
            StartSourceFrame = command.StartSourceFrame,
            StartOrder = unchecked(++nextStartOrder)
        };
        Interlocked.Increment(ref startedVoiceCount);
        Interlocked.Exchange(ref lastStartedVoiceId, unchecked((long)command.VoiceId));
        Interlocked.Exchange(ref lastStartedVoiceSourceFrame, command.StartSourceFrame);
    }

    private void StopVoice(ulong voiceId)
    {
        for (var slot = 0; slot < voices.Length; slot++)
        {
            if (voices[slot].Active && voices[slot].VoiceId == voiceId)
            {
                voices[slot].Active = false;
                Interlocked.Increment(ref stoppedVoiceCount);
                return;
            }
        }
    }

    private void SeekVoice(PcmVoiceCommand command)
    {
        for (var slot = 0; slot < voices.Length; slot++)
        {
            if (!voices[slot].Active || voices[slot].VoiceId != command.VoiceId)
            {
                continue;
            }

            voices[slot].PlayheadFrames = command.PlayheadFrames;
            voices[slot].Rate = command.Rate;
            voices[slot].Gain = command.Gain;
            Interlocked.Increment(ref seekCommandCount);
            return;
        }
    }

    private void SetVoiceRate(PcmVoiceCommand command)
    {
        for (var slot = 0; slot < voices.Length; slot++)
        {
            if (voices[slot].Active && voices[slot].VoiceId == command.VoiceId)
            {
                voices[slot].Rate = command.Rate;
                return;
            }
        }
    }

    /// <summary>
    /// Retargets a live voice's per-channel gain without restarting it (plan B0 / §3.8). The
    /// scheduler throttles these commands, so a moving source does not flood the ring.
    /// </summary>
    private void SetVoiceGain(PcmVoiceCommand command)
    {
        if (command.GainLeft < 0f || command.GainRight < 0f)
        {
            return;
        }

        for (var slot = 0; slot < voices.Length; slot++)
        {
            if (voices[slot].Active && voices[slot].VoiceId == command.VoiceId)
            {
                voices[slot].Gain = command.Gain;
                voices[slot].SetStereoGain(command.GainLeft, command.GainRight);
                return;
            }
        }
    }

    private void CaptureDiagnosticHistory(int frameCount, int activeVoices)
    {
        var sourceId = unchecked((ulong)Interlocked.Read(ref diagnosticSourceId));
        if (sourceId == 0UL || diagnosticSourceScratch == null || diagnosticSourceHistory == null ||
            frameCount * OutputChannels > diagnosticSourceScratch.Length)
        {
            return;
        }

        if (activeVoices > 0)
        {
            Interlocked.Add(ref diagnosticSourceActiveFrames, frameCount);
        }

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

    /// <summary>
    /// Copies the newest captured frames for the configured diagnostic source. Main-thread only,
    /// never allocates. Samples are the stereo PCM sent to the streaming AudioClip, after gain.
    /// </summary>
    /// <summary>
    /// Copies the most recent second of the captured source's post-mix contribution (see
    /// <see cref="SetCaptureSourceId"/>). Diagnostic hook; costs nothing while no source is set.
    /// </summary>
    public int CopyCaptureHistory(float[] destination)
    {
        if (destination == null || destination.Length == 0 || diagnosticSourceHistory == null)
        {
            return 0;
        }

        var destinationFrames = destination.Length / OutputChannels;
        var historyFrames = diagnosticSourceHistory.Length / OutputChannels;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var versionBefore = Volatile.Read(ref diagnosticHistoryVersion);
            if ((versionBefore & 1) != 0)
            {
                continue;
            }

            var availableFrames = Mathf.Min(destinationFrames, Volatile.Read(ref diagnosticHistoryFrameCount));
            Array.Clear(destination, 0, destination.Length);
            var firstFrame = diagnosticHistoryWriteFrame - availableFrames;
            if (firstFrame < 0)
            {
                firstFrame += historyFrames;
            }

            for (var frame = 0; frame < availableFrames; frame++)
            {
                var sourceFrame = (firstFrame + frame) % historyFrames;
                var sourceOffset = sourceFrame * OutputChannels;
                var destinationOffset = (destinationFrames - availableFrames + frame) * OutputChannels;
                destination[destinationOffset] = diagnosticSourceHistory[sourceOffset];
                destination[destinationOffset + 1] = diagnosticSourceHistory[sourceOffset + 1];
            }

            var versionAfter = Volatile.Read(ref diagnosticHistoryVersion);
            if (versionBefore == versionAfter)
            {
                return availableFrames;
            }
        }

        return 0;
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
