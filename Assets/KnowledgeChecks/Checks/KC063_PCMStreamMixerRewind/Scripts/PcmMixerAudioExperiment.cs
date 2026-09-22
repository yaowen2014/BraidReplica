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
    // The transport window / measurable-rate / minimum-rewind-rate / jump-threshold constants now
    // live in the production transport (see PcmTimelineTransport defaults).
    // The drift-controller constants (chase time constant, rate ceiling, rate epsilon, minimum
    // transport magnitude, seek settle, drift smoothing, voice start grace) now live in the
    // production scheduler (see PcmVoiceScheduler defaults). The panel's serialized tuning fields
    // below are forwarded to it in Awake.

    [SerializeField] private PcmAudioOutput mixer;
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

    /// <summary>
    /// Event log, voice bindings and drift controller: the production scheduler
    /// (see <see cref="PcmVoiceScheduler"/>). This script only decides *which* events exist.
    /// Created in <c>Awake</c> so the panel's tuning fields feed it.
    /// </summary>
    private PcmVoiceScheduler scheduler;
    /// <summary>PCM that is resident for playback: the production cache (see <see cref="PcmSourceCache"/>).</summary>
    private PcmSourceCache cache;
    private int outputRate;
    private long cacheHits, cacheMisses;
    private PcmCacheBlock cannonBlock;
    private long cannonFrameCount;
    private int cannonChannels;
    private bool cannonLoadRequested;
    private string cannonError;
    private int firedCannonCount;
    private bool wasRewinding;
    private long gridEventIndex = 1L;
    /// <summary>
    /// Published transport: timeline → rate, with simulator catch-up jumps kept out of the audio
    /// clock. The production component owns this logic (<see cref="PcmTimelineTransport"/>); this
    /// script only feeds it the current sample and forwards the resulting rate to the mixer.
    /// </summary>
    private readonly PcmTimelineTransport transport = new();
    public int ConfiguredClipCount => clips?.Length ?? 0;
    public int LoadedClipCount => cache == null ? 0 : cache.Sources.Count(source => source.IsReady);
    public int FailedClipCount => cache == null ? 0 : cache.Sources.Count(source => source.HasError);
    public string LoadSummary => cache == null || cache.LoadMessages.Count == 0 ? "Waiting for stream metadata." : string.Join("\n", cache.LoadMessages);
    public int CachedBlockCount
    {
        get
        {
            var total = 0;
            if (cache != null)
            {
                for (var index = 0; index < cache.Sources.Count; index++)
                {
                    total += cache.Sources[index].Blocks.Count;
                }
            }

            return total;
        }
    }

    // One current block plus one direction-prefetch block are the minimum viable ring window.
    public int MaxResidentBlockCount => Mathf.Max(2, Mathf.FloorToInt(cacheWindowSeconds / blockSeconds));
    public double CachedPcmMiB
    {
        get
        {
            var floats = 0L;
            if (cache != null)
            {
                for (var index = 0; index < cache.Sources.Count; index++)
                {
                    foreach (var block in cache.Sources[index].Blocks.Values)
                    {
                        floats += block.Samples.LongLength;
                    }
                }
            }

            return floats * sizeof(float) / (1024d * 1024d);
        }
    }

    public long CacheHits => cacheHits;
    public long CacheMisses => cacheMisses;
    public int DecodeRequestCount => cache == null ? 0 : cache.DecodeRequestCount;
    public int DuplicateRequestCount => cache == null ? 0 : cache.DuplicateRequestCount;
    public double AverageDecodeMilliseconds => cache == null ? 0d : cache.AverageDecodeMilliseconds;
    public int EventLogCount => scheduler.EventCount;
    public int BoundVoiceCount => scheduler.BindingCount;
    public int ActiveEventCount
    {
        get
        {
            var timelineSample = mixer == null ? 0L : mixer.PublishedTimelineSample;
            return scheduler.CountActive(timelineSample);
        }
    }
    public string LastCannonEntityId => firedCannonCount == 0 ? "None" : $"fired#{firedCannonCount}";
    public bool IsBgmEnabled => clips != null && clips.Any(entry => entry != null && entry.enabled);
    public bool IsBgmReady => cache != null && cache.Sources.Any(source => source.IsReady && !source.HasError);
    public double BgmTimelinePositionSeconds => outputRate <= 0 || mixer == null ? 0d : mixer.PublishedTimelineSample / (double)outputRate;
    public double CannonPcmMiB => cannonBlock == null ? 0d : cannonBlock.Samples.LongLength * sizeof(float) / (1024d * 1024d);
    public string CannonLoadError => cannonError;
    public float CannonSpawnIntervalSeconds => Mathf.Max(0.05f, cannonSpawnIntervalSeconds);
    public bool UseDeterministicCannonGrid => useDeterministicCannonGrid;
    public int FiredCannonCount => firedCannonCount;
    /// <summary>Voices re-issued because the audio thread had lost them. Must stay 0 normally.</summary>
    public int RestartedVoiceCount => (int)scheduler.RestartedVoiceCount;
    /// <summary>Seeks issued because the transport changed direction. Expected: one per voice per change.</summary>
    public int TransportSeekCount => (int)scheduler.TransportSeekCount;
    /// <summary>Seeks issued because the drift crossed the hard bound. Normal play must keep this at 0.</summary>
    public int DriftSeekCount => (int)scheduler.DriftSeekCount;
    public int RetainedCannonEventCount => scheduler.CountRetainedEvents(SoundEntityKind.CannonFire);
    public float EventLogRetentionSeconds => Mathf.Max(1f, eventLogRetentionSeconds);
    public float DriftChaseTimeConstantSeconds => Mathf.Max(0.1f, driftChaseTimeConstantSeconds);
    public float ChaseRateDeviationLimit => Mathf.Clamp(maxChaseRateDeviation, 0.001f, 0.05f);
    public float DriftSeekThresholdSeconds => Mathf.Max(0.5f, driftSeekThresholdSeconds);
    public double BgmDriftSeconds => outputRate <= 0 ? 0d : scheduler.LastBgmDriftFrames / outputRate;
    /// <summary>Rate the drift controller currently asks the BGM voice to run at (1 = nominal).</summary>
    public double BgmVoiceRate => scheduler.BgmRate;
    /// <summary>Timeline discontinuities the audio deliberately did not follow. Informational.</summary>
    public long TimelineJumpCount => transport.TimelineJumpCount;
    /// <summary>The production transport driving the audio clock (see PcmTimelineTransport).</summary>
    public PcmTimelineTransport Transport => transport;
    public int CannonFrameCount => (int)Math.Min(int.MaxValue, cannonFrameCount);
    public int CannonChannels => cannonChannels;
    public string CacheRanges => cache == null
        ? string.Empty
        : string.Join(" | ", cache.Sources.Where(source => source.IsReady).Select(source => $"{source.Registration.DisplayName}: {string.Join(", ", source.Blocks.Values.OrderBy(block => block.BlockIndex).Select(block => $"{block.StartFrame / (double)outputRate:F1}-{block.EndFrameExclusive / (double)outputRate:F1}s"))}"));

    public void Configure(PcmAudioOutput outputMixer)
    {
        mixer = outputMixer;
        scheduler.Configure(outputMixer);
    }
    public void ConfigureCannonFireClip(AudioClip clip) => cannonFireClip = clip;
    public void SetClips(PcmMixerClipEntry[] entries)
    {
        clips = entries ?? Array.Empty<PcmMixerClipEntry>();
        if (Application.isPlaying) BeginStreams();
    }

    private void Start()
    {
        EnsureScheduler();
        BeginStreams();
        KC063CannonWaveformDisplay.EnsureRuntimeDisplay(this, mixer);
    }

    private void Awake() => EnsureScheduler();

    /// <summary>
    /// Creates the production scheduler and points it at the mixer. The mixer is a serialized
    /// reference here (the scene wires it), so the scheduler cannot rely on <see cref="Configure"/>
    /// being called at runtime.
    /// </summary>
    private void EnsureScheduler()
    {
        if (scheduler == null)
        {
            scheduler = new PcmVoiceScheduler(
                driftSeekThresholdSeconds: DriftSeekThresholdSeconds,
                chaseTimeConstantSeconds: DriftChaseTimeConstantSeconds,
                maxChaseRateDeviation: ChaseRateDeviationLimit);
        }

        scheduler.Configure(mixer);
    }

    private void OnDestroy() => cache?.Clear();

    private void Update()
    {
        cache?.DrainCompletedWork();
        if (mixer == null) return;
        TryLoadCannonPcm();
        HandleOnDemandCannonInput();
        RegisterBgmEvent();

        var timelineSample = mixer.PublishedTimelineSample;
        var rewinding = mixer.IsReverseTransport;
        // Captured before the transport is republished, so the first frame after a
        // direction change is the one that re-seeks every live voice.
        var transportChanged = rewinding != wasRewinding;

        var motionTimelineSample = transport.Advance(
            timelineSample,
            rewinding,
            transportChanged,
            Time.unscaledTimeAsDouble,
            outputRate);
        mixer.SetTransportRate(transport.Rate);
        // Event placement and the active set stay in absolute timeline time: that is the clock the
        // game schedules sounds on. Only the voices follow the jump-free clock.
        AppendScheduledGridEvents(timelineSample, rewinding);
        scheduler.Update(
            timelineSample,
            motionTimelineSample,
            transportChanged,
            outputRate,
            mixer.TransportRate,
            Time.unscaledTimeAsDouble,
            Time.unscaledDeltaTime);
        mixer.SetCacheSnapshot(cache.TakeSnapshot());
        cache.SchedulePrefetch(mixer.TransportRate, scheduler, mixer.PublishedTimelineSample);
        cacheMisses = mixer.MissingCachedFrames;
        cacheHits = mixer.CachedSourceFrames;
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
        return scheduler.Add(kind, sourceId, startTimelineSample, frameCount, channels, loop, gain);
    }

    private void RegisterBgmEvent()
    {
        if (scheduler.HasBgm || outputRate <= 0)
        {
            return;
        }

        if (cache == null)
        {
            return;
        }

        for (var index = 0; index < cache.Sources.Count; index++)
        {
            var source = cache.Sources[index];
            // Wait for the first cached block too, otherwise the voice spends its opening
            // frames reading an empty cache and the BGM starts with a silent gap.
            if (!source.IsReady || source.HasError || source.Info.OutputFrameCount <= 0 || source.Blocks.Count == 0)
            {
                continue;
            }

            scheduler.RegisterBgm(new SoundEntity(
                SoundEntityTimeline.BgmEntityId,
                SoundEntityKind.Bgm,
                source.SourceId,
                Math.Max(0L, source.Registration.StartTimelineSample),
                source.Info.OutputFrameCount,
                source.Info.Channels,
                true,
                source.Registration.Gain,
                SoundEntityTimeline.BgmPriority));
            return;
        }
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

    private void BeginStreams()
    {
        mixer ??= FindFirstObjectByType<PcmAudioOutput>();
        if (mixer == null) { Debug.LogError("[KC063] PCM Audio Experiment has no PCM Stream Mixer.", this); return; }
        outputRate = mixer.SampleRate;
        cache = new PcmSourceCache(
            new OggPcmSourceDecoder(),
            outputRate,
            Mathf.Max(1, Mathf.RoundToInt(blockSeconds * outputRate)),
            Mathf.Max(1, Mathf.RoundToInt(prefetchMarginSeconds * outputRate)),
            Mathf.Max(2, Mathf.FloorToInt(cacheWindowSeconds / blockSeconds)));
        cacheHits = cacheMisses = 0;
        cannonBlock = null;
        cannonFrameCount = 0L;
        cannonChannels = 0;
        cannonLoadRequested = false;
        cannonError = null;
        firedCannonCount = 0;
        EnsureScheduler();
        // Retention is budget-driven now (plan 3.11 / B1): the panel's legacy seconds field no longer feeds the scheduler.
        scheduler.Reset();
        gridEventIndex = 1L;
        transport.Reset();
        wasRewinding = false;
        for (var index = 0; index < ConfiguredClipCount; index++)
        {
            var entry = clips[index];
            if (entry == null || !entry.enabled) continue;
            if (string.IsNullOrWhiteSpace(entry.streamingAssetsRelativePath))
            {
                cache.AddLoadMessage($"[{index}] Missing StreamingAssets OGG path.");
                continue;
            }

            cache.Register(new PcmSourceRegistration(
                (ulong)(index + 1),
                SourcePath(entry),
                entry.loop,
                Math.Max(0L, (long)Math.Round(entry.startTimeSeconds * outputRate)),
                entry.gain,
                DisplayName(entry)));
        }
        // Clear anything left over from a previous run before the new voice ids start.
        mixer.TryEnqueueVoiceCommand(new PcmVoiceCommand(PcmVoiceCommandKind.StopAll, 0UL));
        mixer.SetCacheSnapshot(PcmCacheSnapshot.Empty);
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
        cache?.AddResidentBlock(cannonBlock);
        mixer.SetCaptureSourceId(CannonSourceId);
        cannonFireClip.UnloadAudioData();
        cache?.AddLoadMessage($"Cannon fire: {cannonFrameCount / (double)outputRate:F3}s static PCM.");
    }

    private static string SourcePath(PcmMixerClipEntry entry) => Path.Combine(Application.streamingAssetsPath, entry.streamingAssetsRelativePath.Replace('/', Path.DirectorySeparatorChar));
    private static string DisplayName(PcmMixerClipEntry entry) => string.IsNullOrWhiteSpace(entry.displayName) ? entry.streamingAssetsRelativePath : entry.displayName;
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
