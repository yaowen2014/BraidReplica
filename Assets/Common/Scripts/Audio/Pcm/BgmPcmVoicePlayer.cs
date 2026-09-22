using System;
using System.IO;
using UnityEngine;

/// <summary>
/// Production BGM player for the voice model.
///
/// One instance lives on the per-level <c>BackgroundMusic</c> prefab next to the legacy
/// <see cref="BackgroundMusicRewindPlayer"/>; the serialized <c>usePcmBgm</c> switch decides which
/// one is active, so the integration can be rolled back per prefab (plan §3.7).
///
/// The player owns only what is BGM specific: loading the source into PCM, registering the single
/// looping BGM event, and driving the transport. The timeline, the voice table and the audio stream
/// belong to <see cref="PcmAudioOutput"/>, and the scheduling rules belong to
/// <see cref="PcmVoiceScheduler"/>, so this component stays small.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(PcmAudioOutput))]
public sealed class BgmPcmVoicePlayer : MonoBehaviour
{
    /// <summary>BGM starts at the beginning of the level; the timeline is the level's own clock.</summary>
    private const long BgmStartTimelineSample = 0L;

    [Header("Source")]
    [Tooltip("Switch to the PCM path. Off keeps the legacy BackgroundMusicRewindPlayer in charge.")]
    [SerializeField] private bool usePcmBgm;
    [Tooltip("Short looping source (<= 30 s) decoded once at load; long sources stream instead (A5).")]
    [SerializeField] private AudioClip residentClip;
    [Tooltip("StreamingAssets-relative OGG path (e.g. Audio/BGM/downstream.ogg). Empty means 'ask the catalog'.")]
    [SerializeField] private string streamingRelativePath;
    [Tooltip("Explicit source id (decimal or 0x-hex). Empty means 'resolve from the BGM catalog' (see plan 3.14).")]
    [SerializeField] private string sourceIdOverride;
    [SerializeField, Range(0f, 1f)] private float volume = 0.75f;
    [Header("Fades (applied once the mixer can retarget a live voice - plan B0)")]
    [SerializeField, Min(0f)] private float fadeInSeconds = 0.5f;
    [SerializeField, Min(0f)] private float fadeOutSeconds = 0.5f;
    [Header("Streaming (plan A5)")]
    [SerializeField, Min(1f)] private float streamingBlockSeconds = 30f;
    [SerializeField, Min(0.25f)] private float streamingPrefetchSeconds = 5f;

    private PcmAudioOutput output;
    private BackgroundMusicRewindPlayer legacyPlayer;
    private bool lastAppliedUsePcmBgm;
    private bool switchAppliedOnce;
    private PcmSourceCache cache;
    private PcmVoiceScheduler scheduler;
    private readonly PcmTimelineTransport transport = new();
    private bool bgmRegistered;
    private bool wasRewinding;
    private bool realignRequested;
    private string loadError;

    public bool IsPcmActive => usePcmBgm;
    public bool IsBgmRegistered => bgmRegistered;
    public string LoadError => loadError;
    public ulong ActiveSourceId { get; private set; }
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

    public double TransportRate => transport.Rate;
    public long DriftSeekCount => scheduler?.DriftSeekCount ?? 0L;
    public long TransportSeekCount => scheduler?.TransportSeekCount ?? 0L;
    public long RestartedVoiceCount => scheduler?.RestartedVoiceCount ?? 0L;
    public double BgmRate => scheduler?.BgmRate ?? 1d;

    private void Awake()
    {
        output = GetComponent<PcmAudioOutput>();
        legacyPlayer = GetComponent<BackgroundMusicRewindPlayer>();
    }

    private void OnApplicationFocus(bool hasFocus) => realignRequested = true;

    private void OnApplicationPause(bool isPaused) => realignRequested = true;

    private void OnAudioConfigurationChanged(bool deviceWasChanged) => realignRequested = true;

    /// <summary>Forces one unconditional re-align on the next frame (pause / focus / device change).</summary>
    public void RequestTransportRealign() => realignRequested = true;

    /// <summary>Playhead of the live BGM voice, for verification readouts. False while it is unbound.</summary>
    public bool TryGetBgmPlayhead(out double playheadFrames)
    {
        playheadFrames = 0d;
        return scheduler != null
               && scheduler.TryGetBinding(SoundEntityTimeline.BgmEntityId, out var binding)
               && output != null
               && output.TryGetVoicePlayhead(binding.VoiceId, out playheadFrames);
    }

    /// <summary>Voice id currently bound to the BGM event, or 0 when none is bound.</summary>
    public ulong BgmVoiceId =>
        scheduler != null && scheduler.TryGetBinding(SoundEntityTimeline.BgmEntityId, out var binding) ? binding.VoiceId : 0UL;

    private void Start()
    {
        if (!usePcmBgm)
        {
            // The legacy player is still the audible path; nothing to do.
            return;
        }

        ApplySwitchState();
        BeginPcmPlayback();
    }

    /// <summary>
    /// A/B switch (plan §3.7): exactly one player may drive audio. Without this the legacy player
    /// keeps playing on the shared AudioSource and the PCM stream is heard "underneath" it.
    /// </summary>
    private void ApplySwitchState()
    {
        lastAppliedUsePcmBgm = usePcmBgm;
        switchAppliedOnce = true;
        if (usePcmBgm)
        {
            if (legacyPlayer != null)
            {
                legacyPlayer.enabled = false;
            }

            // The legacy player uses the AudioSource on this GameObject; the PCM stream has its own
            // (outputSourceOverride), so stopping the shared one is safe and necessary.
            if (output != null && output.HasDedicatedSource)
            {
                var sharedSource = GetComponent<AudioSource>();
                if (sharedSource != null)
                {
                    sharedSource.Stop();
                }
            }

            return;
        }

        if (legacyPlayer != null)
        {
            legacyPlayer.enabled = true;
        }
    }

    private void Update()
    {
        // Honour a switch flipped in the inspector while playing.
        if (Application.isPlaying && switchAppliedOnce && usePcmBgm != lastAppliedUsePcmBgm)
        {
            ApplySwitchState();
            if (usePcmBgm && !IsBgmRegistered)
            {
                BeginPcmPlayback();
            }
        }

        if (!usePcmBgm || cache == null || scheduler == null || output == null)
        {
            return;
        }

        cache.DrainCompletedWork();
        if (!bgmRegistered)
        {
            TryRegisterBgm();
        }

        var timelineSample = output.PublishedTimelineSample;
        var rewinding = output.IsReverseTransport;
        // Pause/resume, focus changes and audio device changes all invalidate the transport clock:
        // each one forces exactly one unconditional re-align (plan §二 "传输切换").
        var transportChanged = rewinding != wasRewinding || realignRequested;
        realignRequested = false;
        var motionSample = transport.Advance(
            timelineSample,
            rewinding,
            transportChanged,
            Time.unscaledTimeAsDouble,
            output.SampleRate);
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
        // Prefetch follows the live voice, so it has to run after the scheduler has decided it.
        cache.SchedulePrefetch(output.TransportRate, scheduler, timelineSample);
        wasRewinding = rewinding;
    }

    /// <summary>Starts (or restarts) PCM playback. Public so tooling and tests can drive it.</summary>
    public bool BeginPcmPlayback()
    {
        if (output == null)
        {
            output = GetComponent<PcmAudioOutput>();
        }

        if (output == null)
        {
            loadError = "PcmAudioOutput is missing on this GameObject.";
            Debug.LogError($"[BgmPcmVoicePlayer] {loadError}", this);
            return false;
        }

        // Source selection (plan §3.14): something configured on this instance wins (that is the
        // "override" case), otherwise the catalog answers for the active scene.
        var source = ResolveSource();
        if (source.Kind == BgmSourceKind.None)
        {
            loadError = "no BGM source configured for this level.";
            return false;
        }

        if (source.Kind == BgmSourceKind.ResidentAudioClip)
        {
            residentClip = source.ResidentClip;
            if (!TryLoadResidentClip(out var info, out var block))
            {
                return false;
            }

            ActiveSourceId = source.SourceId;
            cache = new PcmSourceCache(
                new ResidentSourceDecoder(info, block, ActiveSourceId),
                output.SampleRate,
                blockFrames: (int)Math.Max(1L, info.OutputFrameCount),
                prefetchMarginFrames: 1,
                maxResidentBlocks: 2);
            cache.Register(new PcmSourceRegistration(ActiveSourceId, $"resident://{residentClip.name}", true, BgmStartTimelineSample, source.Volume, residentClip.name));
        }
        else
        {
            ActiveSourceId = source.SourceId;
            var path = Path.Combine(Application.streamingAssetsPath, source.StreamingRelativePath.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(path))
            {
                loadError = $"streaming source '{source.StreamingRelativePath}' is missing under StreamingAssets.";
                Debug.LogWarning($"[BgmPcmVoicePlayer] {loadError}", this);
                return false;
            }

            cache = new PcmSourceCache(
                new OggPcmSourceDecoder(),
                output.SampleRate,
                blockFrames: Mathf.Max(1, Mathf.RoundToInt(streamingBlockSeconds * output.SampleRate)),
                prefetchMarginFrames: Mathf.Max(1, Mathf.RoundToInt(streamingPrefetchSeconds * output.SampleRate)),
                // 60 s resident window = two 30 s blocks (plan §3.2).
                maxResidentBlocks: 2);
            cache.Register(new PcmSourceRegistration(ActiveSourceId, path, true, BgmStartTimelineSample, source.Volume, source.StreamingRelativePath));
        }

        scheduler = new PcmVoiceScheduler();
        scheduler.Configure(output);
        // A level's BGM is a single looping event; there is nothing old to forget.
        scheduler.EventLogRetentionSeconds = 0f;
        transport.Reset();
        wasRewinding = false;
        loadError = null;
        return true;
    }

    /// <summary>Resolved source for this level: instance fields first, then the catalog (plan §3.14).</summary>
    private ResolvedSource ResolveSource()
    {
        var overrideId = TryParseSourceId(sourceIdOverride, out var parsedId) ? parsedId : 0UL;
        if (!string.IsNullOrWhiteSpace(streamingRelativePath))
        {
            return new ResolvedSource(BgmSourceKind.StreamingOgg, overrideId != 0UL ? overrideId : DeriveSourceId(streamingRelativePath), null, streamingRelativePath, volume);
        }

        if (residentClip != null)
        {
            return new ResolvedSource(BgmSourceKind.ResidentAudioClip, overrideId != 0UL ? overrideId : DeriveSourceId(residentClip.name), residentClip, string.Empty, volume);
        }

        var catalog = BgmCatalog.LoadDefault();
        if (catalog == null)
        {
            return default;
        }

        var resolved = catalog.Resolve(new SceneFlowBgmLevelKeySource(), UnityEngine.SceneManagement.SceneManager.GetActiveScene().path, sourceIdOverride);
        if (resolved.Resolution != BgmSourceResolution.CatalogEntry || resolved.Entry == null)
        {
            return default;
        }

        var entry = resolved.Entry;
        var sourceId = entry.TryGetSourceId(out var catalogId) ? catalogId : DeriveSourceId(entry.StreamingRelativePath ?? string.Empty);
        return new ResolvedSource(entry.SourceKind, sourceId, entry.ResidentClip, entry.StreamingRelativePath, entry.Volume);
    }

    private readonly struct ResolvedSource
    {
        public ResolvedSource(BgmSourceKind kind, ulong sourceId, AudioClip clip, string streamingPath, float volume)
        {
            Kind = kind;
            SourceId = sourceId;
            ResidentClip = clip;
            StreamingRelativePath = streamingPath ?? string.Empty;
            Volume = volume;
        }

        public BgmSourceKind Kind { get; }
        public ulong SourceId { get; }
        public AudioClip ResidentClip { get; }
        public string StreamingRelativePath { get; }
        public float Volume { get; }
    }

    /// <summary>Parses a configured source id: decimal, 0x-hex, or empty (meaning "resolve from the catalog").</summary>
    public static bool TryParseSourceId(string value, out ulong sourceId)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            sourceId = 0UL;
            return false;
        }

        var text = value.Trim();
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            return ulong.TryParse(text.Substring(2), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out sourceId);
        }

        return ulong.TryParse(text, out sourceId);
    }

    private ulong DeriveSourceId() => DeriveSourceId(residentClip != null ? residentClip.name : string.Empty);

    private static ulong DeriveSourceId(string sourceName)
    {
        // FNV-1a over the clip name: stable across sessions, so a rebind (level reload, A/B toggle)
        // reuses the same source identity instead of looking like a new source every time.
        const ulong offset = 0xCBF29CE484222325UL;
        const ulong prime = 0x100000001B3UL;
        var hash = offset;
        var name = sourceName ?? string.Empty;
        for (var index = 0; index < name.Length; index++)
        {
            hash ^= name[index];
            hash *= prime;
        }

        return 0xB6000000UL | (hash & 0x00FFFFFFUL);
    }

    private bool TryLoadResidentClip(out PcmSourceInfo info, out PcmCacheBlock block)
    {
        info = default;
        block = null;
        if (residentClip.loadState == AudioDataLoadState.Unloaded && !residentClip.LoadAudioData())
        {
            loadError = $"{residentClip.name}: LoadAudioData failed.";
            return false;
        }

        if (residentClip.loadState != AudioDataLoadState.Loaded)
        {
            // Loading is asynchronous; the next frame's BeginPcmPlayback (or the caller) retries.
            loadError = $"{residentClip.name}: audio data is still loading.";
            return false;
        }

        var channels = Mathf.Max(1, residentClip.channels);
        var sourceSamples = new float[residentClip.samples * channels];
        if (!residentClip.GetData(sourceSamples, 0))
        {
            loadError = $"{residentClip.name}: GetData failed (load the clip as Decompress On Load).";
            return false;
        }

        var deviceRate = output.SampleRate;
        var samples = residentClip.frequency == deviceRate
            ? sourceSamples
            : ResampleInterleaved(sourceSamples, channels, residentClip.frequency, deviceRate);
        var frameCount = samples.Length / channels;
        info = new PcmSourceInfo(channels, residentClip.frequency, frameCount);
        block = new PcmCacheBlock(0UL, 0, 0L, channels, samples);
        return true;
    }

    private void TryRegisterBgm()
    {
        if (cache == null || scheduler == null || cache.Sources.Count == 0)
        {
            return;
        }

        var source = cache.Sources[0];
        if (!source.IsReady || source.HasError || source.Info.OutputFrameCount <= 0L || source.Blocks.Count == 0)
        {
            return;
        }

        scheduler.RegisterBgm(new SoundEntity(
            SoundEntityTimeline.BgmEntityId,
            SoundEntityKind.Bgm,
            ActiveSourceId,
            BgmStartTimelineSample,
            source.Info.OutputFrameCount,
            source.Info.Channels,
            true,
            volume,
            SoundEntityTimeline.BgmPriority));
        bgmRegistered = true;
    }

    /// <summary>Linear resampler used when the clip's rate differs from the device rate (plan §3.3).</summary>
    public static float[] ResampleInterleaved(float[] source, int channels, int sourceRate, int outputRate)
    {
        if (source == null || source.Length == 0 || channels <= 0 || sourceRate <= 0 || outputRate <= 0)
        {
            return Array.Empty<float>();
        }

        if (sourceRate == outputRate)
        {
            return source;
        }

        var sourceFrames = source.Length / channels;
        var targetFrames = Mathf.Max(1, Mathf.RoundToInt(sourceFrames * (outputRate / (float)sourceRate)));
        var result = new float[targetFrames * channels];
        var step = sourceRate / (double)outputRate;
        for (var targetFrame = 0; targetFrame < targetFrames; targetFrame++)
        {
            var position = targetFrame * step;
            var first = Math.Min(sourceFrames - 1, (int)position);
            var second = Math.Min(sourceFrames - 1, first + 1);
            var blend = (float)(position - Math.Floor(position));
            for (var channel = 0; channel < channels; channel++)
            {
                var a = source[first * channels + channel];
                var b = source[second * channels + channel];
                result[targetFrame * channels + channel] = a + (b - a) * blend;
            }
        }

        return result;
    }

    /// <summary>Serves the PCM that was decoded (and resampled) once at load time.</summary>
    private sealed class ResidentSourceDecoder : IPcmSourceDecoder
    {
        private readonly PcmSourceInfo info;
        private readonly PcmCacheBlock template;
        private readonly ulong sourceId;

        public ResidentSourceDecoder(PcmSourceInfo info, PcmCacheBlock template, ulong sourceId)
        {
            this.info = info;
            this.template = template;
            this.sourceId = sourceId;
        }

        public PcmSourceInfo ReadInfo(string path, int outputSampleRate) => info;

        public PcmCacheBlock DecodeBlock(
            string path,
            ulong requestedSourceId,
            int blockIndex,
            long startOutputFrame,
            int outputFrameCount,
            int outputSampleRate)
        {
            var samples = template.Samples;
            if (startOutputFrame == 0L && samples.Length <= outputFrameCount * template.Channels)
            {
                return new PcmCacheBlock(sourceId, blockIndex, 0L, template.Channels, samples);
            }

            var frameCount = (int)Math.Max(0L, Math.Min(outputFrameCount, info.OutputFrameCount - startOutputFrame));
            var slice = new float[frameCount * template.Channels];
            var offset = (int)(startOutputFrame * template.Channels);
            Array.Copy(samples, offset, slice, 0, Math.Min(slice.Length, samples.Length - offset));
            return new PcmCacheBlock(sourceId, blockIndex, startOutputFrame, template.Channels, slice);
        }
    }
}
