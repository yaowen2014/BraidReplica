using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Per-level audio service (plan B1, scheme 1): one <see cref="PcmAudioOutput"/>, one
/// <see cref="PcmVoiceScheduler"/> and one <see cref="PcmSourceCache"/> for the whole level, so BGM
/// and sound effects share a single audio stream, a single event table and a single PCM cache.
///
/// Levels that do not have this component keep the old audio path: <see cref="PcmSfx"/> falls back
/// to <c>PlayOneShot</c> when no service is present, so wiring it into a level is opt-in.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(PcmAudioOutput))]
public sealed class PcmAudioService : MonoBehaviour
{
    [Header("PCM cache")]
    [SerializeField, Min(1f)] private float streamingBlockSeconds = 30f;
    [SerializeField, Min(0.25f)] private float streamingPrefetchSeconds = 5f;
    [SerializeField, Min(2)] private int maxResidentBlocks = 2;
    [Header("Sound effects (plan B1)")]
    [Tooltip("Route gameplay sound effects through the PCM voice model. Off keeps PlayOneShot everywhere.")]
    [SerializeField] private bool usePcmSfx;

    private PcmAudioOutput output;
    private PcmVoiceScheduler scheduler;
    private PcmSourceCache cache;
    private readonly PcmTimelineTransport transport = new();
    private readonly Dictionary<ulong, PcmSourceInfo> residentClipInfo = new();
    private static readonly List<PcmAudioService> ActiveServices = new();
    private bool wasRewinding;
    private bool realignRequested;
    private bool lastAppliedUsePcmSfx;
    private long cacheHits;
    private long cacheMisses;

    public PcmAudioOutput Output => output;
    public PcmVoiceScheduler Scheduler => scheduler;
    public PcmSourceCache Cache => cache;
    public bool IsReady => output != null && scheduler != null && cache != null && output.SampleRate > 0;
    public double TransportRate => transport.Rate;
    public long CacheHits => cacheHits;
    public long CacheMisses => cacheMisses;
    /// <summary>Entity id of the most recent sound effect started through this service (0 = none).</summary>
    public ulong LastSfxEntityId { get; private set; }
    public int ActiveVoiceCount => output != null ? output.ActiveVoiceCount : 0;

    /// <summary>
    /// Playhead of the voice bound to an event record, for verification readouts (plan B2: a rewinding
    /// effect must show a decreasing, non-silent contribution).
    /// </summary>
    public bool TryGetVoicePlayhead(ulong entityId, out double playheadFrames)
    {
        playheadFrames = 0d;
        return output != null
               && scheduler != null
               && scheduler.TryGetBinding(entityId, out var binding)
               && output.TryGetVoicePlayhead(binding.VoiceId, out playheadFrames);
    }

    /// <summary>
    /// The service of the active scene, if any. <see cref="PcmSfx"/> uses this to decide between the
    /// PCM path and the legacy one; a level without a service simply keeps using PlayOneShot.
    /// </summary>
    public static bool TryGetActive(out PcmAudioService service)
    {
        var activeScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        for (var index = 0; index < ActiveServices.Count; index++)
        {
            var candidate = ActiveServices[index];
            if (candidate != null && candidate.IsReady && candidate.gameObject.scene == activeScene)
            {
                service = candidate;
                return true;
            }
        }

        for (var index = 0; index < ActiveServices.Count; index++)
        {
            var candidate = ActiveServices[index];
            if (candidate != null && candidate.IsReady)
            {
                service = candidate;
                return true;
            }
        }

        service = null;
        return false;
    }

    private void OnEnable()
    {
        if (!ActiveServices.Contains(this))
        {
            ActiveServices.Add(this);
        }

        ApplySfxSwitch();
    }

    private void OnDisable()
    {
        ActiveServices.Remove(this);

        // Level teardown: stop feeding the audio thread before the scene (and the cache blocks the
        // mixer reads) is torn down, so it can never render a half-released level.
        if (output != null)
        {
            output.SetCacheSnapshot(PcmCacheSnapshot.Empty);
            output.TryEnqueueVoiceCommand(new PcmVoiceCommand(PcmVoiceCommandKind.StopAll, 0UL));
        }
    }

    /// <summary>
    /// A/B switch for the migrated sound effects (plan B1): the level's service owns the choice, so a
    /// level can be compared side by side without touching code.
    /// </summary>
    private void ApplySfxSwitch()
    {
        lastAppliedUsePcmSfx = usePcmSfx;
        PcmSfx.UsePcmPath = usePcmSfx;
    }

    private void Awake()
    {
        output = GetComponent<PcmAudioOutput>();
        scheduler = new PcmVoiceScheduler();
        scheduler.Configure(output);
        CreateCache();
    }

    private void Update()
    {
        // Honour the switch being flipped in the inspector while playing.
        if (Application.isPlaying && usePcmSfx != lastAppliedUsePcmSfx)
        {
            ApplySfxSwitch();
        }

        // Unity does not guarantee that this Awake runs after the output's, so the cache is built
        // lazily on the first frame where the output has a sample rate.
        if (cache == null)
        {
            CreateCache();
        }

        if (!IsReady)
        {
            return;
        }

        cache.DrainCompletedWork();

        var timelineSample = output.PublishedTimelineSample;
        var rewinding = output.IsReverseTransport;
        var commandedSpeed = output.PublishedTimeSpeed;
        var timelineFrozen = output.PublishedTimelineFrozen;
        var transportChanged = rewinding != wasRewinding || realignRequested;
        realignRequested = false;

        var motionSample = transport.Advance(
            timelineSample,
            rewinding,
            commandedSpeed,
            transportChanged,
            Time.unscaledTimeAsDouble,
            output.SampleRate,
            timelineFrozen);
        output.SetTransportRate(transport.Rate);
        scheduler.Update(
            timelineSample,
            motionSample,
            transportChanged,
            output.SampleRate,
            output.TransportRate,
            Time.unscaledTimeAsDouble,
            Time.unscaledDeltaTime);
        output.SetCacheSnapshot(cache.TakeSnapshot());
        cache.SchedulePrefetch(output.TransportRate, scheduler, timelineSample);
        cacheMisses = output.MissingCachedFrames;
        cacheHits = output.CachedSourceFrames;
        wasRewinding = rewinding;
    }

    private void OnApplicationFocus(bool hasFocus) => realignRequested = true;

    private void OnApplicationPause(bool isPaused) => realignRequested = true;

    private void OnAudioConfigurationChanged(bool deviceWasChanged)
    {
        // A device change can change the output sample rate, which invalidates the decoded PCM.
        if (deviceWasChanged)
        {
            CreateCache();
        }

        realignRequested = true;
    }

    /// <summary>Forces one unconditional re-align on the next frame (pause / focus / device change).</summary>
    public void RequestTransportRealign() => realignRequested = true;

    /// <summary>Registers the single looping BGM event. The caller keeps ownership of the entity.</summary>
    public void RegisterBgm(in SoundEntity entity) => scheduler.RegisterBgm(entity);

    public bool HasBgm => scheduler != null && scheduler.HasBgm;

    /// <summary>
    /// Longest remaining playback time among this level's active one-shot effects, in seconds.
    /// Level transitions wait for it so in-flight sounds finish instead of being cut.
    /// </summary>
    public double GetLongestSfxRemainingSeconds() =>
        scheduler != null ? scheduler.GetLongestActiveSfxRemainingSeconds() : 0d;

    /// <summary>Registers a streaming source (BGM / long sources) with the shared cache.</summary>
    public PcmSourceRuntime RegisterStreamingSource(in PcmSourceRegistration registration)
    {
        return cache == null ? null : cache.Register(registration);
    }

    /// <summary>
    /// Decodes a short clip once into a resident block and returns its format. Repeated calls for the
    /// same source id reuse the decoded PCM, so a sound effect that fires hundreds of times only
    /// pays for the decode once (plan B1).
    /// </summary>
    public bool TryEnsureResidentClip(AudioClip clip, ulong sourceId, out PcmSourceInfo info, out PcmCacheBlock block)
    {
        info = default;
        block = null;
        if (clip == null || cache == null || output == null)
        {
            return false;
        }

        if (residentClipInfo.TryGetValue(sourceId, out info))
        {
            block = FindResidentBlock(sourceId, info);
            return block != null;
        }

        if (clip.loadState == AudioDataLoadState.Unloaded && !clip.LoadAudioData())
        {
            return false;
        }

        if (clip.loadState != AudioDataLoadState.Loaded)
        {
            return false;
        }

        var channels = Mathf.Max(1, clip.channels);
        var sourceSamples = new float[clip.samples * channels];
        if (!clip.GetData(sourceSamples, 0))
        {
            Debug.LogWarning($"[PcmAudioService] '{clip.name}': GetData failed (load the clip as Decompress On Load).", this);
            return false;
        }

        var deviceRate = output.SampleRate;
        var samples = clip.frequency == deviceRate
            ? sourceSamples
            : BgmPcmVoicePlayer.ResampleInterleaved(sourceSamples, channels, clip.frequency, deviceRate);
        var frameCount = samples.Length / channels;
        info = new PcmSourceInfo(channels, clip.frequency, frameCount);
        block = new PcmCacheBlock(sourceId, 0, 0L, channels, samples);
        residentClipInfo[sourceId] = info;
        cache.AddResidentBlock(block);
        clip.UnloadAudioData();
        return true;
    }

    /// <summary>
    /// Plays one sound effect through the voice model: decode (once) → event record → Start command.
    /// The per-channel gains come from the caller (plan 3.8 level 1: frozen at trigger time).
    /// </summary>
    public bool TryPlaySfx(AudioClip clip, ulong sourceId, long startTimelineSample, float gain)
    {
        return TryPlaySfx(clip, sourceId, startTimelineSample, gain, -1f, -1f);
    }

    /// <summary>Plays one sound effect with frozen per-channel gains (plan §3.8 level 1).</summary>
    public bool TryPlaySfx(AudioClip clip, ulong sourceId, long startTimelineSample, float gain, float gainLeft, float gainRight)
    {
        if (!IsReady || !TryEnsureResidentClip(clip, sourceId, out var info, out _) || info.OutputFrameCount <= 0L)
        {
            return false;
        }

        var entity = scheduler.Add(
            SoundEntityKind.Sfx,
            sourceId,
            startTimelineSample,
            info.OutputFrameCount,
            info.Channels,
            false,
            gain,
            0,
            gainLeft,
            gainRight);
        LastSfxEntityId = entity.Id;
        return true;
    }

    /// <summary>Retarget the gain of a live event voice (throttled by the scheduler).</summary>
    public bool TryUpdateVoiceGain(ulong entityId, float gain, float gainLeft, float gainRight, float epsilon)
    {
        return scheduler != null && scheduler.TryUpdateVoiceGain(entityId, gain, gainLeft, gainRight, epsilon);
    }

    private PcmCacheBlock FindResidentBlock(ulong sourceId, PcmSourceInfo info)
    {
        var snapshot = cache.TakeSnapshot();
        return snapshot.TryGetBlock(sourceId, 0L, out var block) ? block : null;
    }

    private void CreateCache()
    {
        var sampleRate = output != null ? output.SampleRate : 0;
        if (sampleRate <= 0)
        {
            return;
        }

        cache = new PcmSourceCache(
            new OggPcmSourceDecoder(),
            sampleRate,
            Mathf.Max(1, Mathf.RoundToInt(streamingBlockSeconds * sampleRate)),
            Mathf.Max(1, Mathf.RoundToInt(streamingPrefetchSeconds * sampleRate)),
            Mathf.Max(2, maxResidentBlocks));
        residentClipInfo.Clear();
    }
}
