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
/// The player owns only what is BGM specific: resolving "what does this level play", registering the
/// single looping BGM event and applying the A/B switch. The stream, the voice table, the scheduler
/// and the PCM cache all live in the per-level <see cref="PcmAudioService"/> (plan B1, scheme 1).
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(PcmAudioService))]
public sealed class BgmPcmVoicePlayer : MonoBehaviour
{
    /// <summary>BGM starts at the beginning of the level; the timeline is the level's own clock.</summary>
    private const long BgmStartTimelineSample = 0L;

    [Header("Source")]
    [Tooltip("Switch to the PCM path. Off keeps the legacy BackgroundMusicRewindPlayer in charge.")]
    [SerializeField] private bool usePcmBgm;
    [Tooltip("Short looping source (<= 30 s) decoded once at load; long sources stream instead.")]
    [SerializeField] private AudioClip residentClip;
    [Tooltip("StreamingAssets-relative OGG path (e.g. Audio/BGM/downstream.ogg). Empty means 'ask the catalog'.")]
    [SerializeField] private string streamingRelativePath;
    [Tooltip("Explicit source id (decimal or 0x-hex). Empty means 'resolve from the BGM catalog' (plan 3.14).")]
    [SerializeField] private string sourceIdOverride;
    [SerializeField, Range(0f, 1f)] private float volume = 0.75f;
    [Header("Fades (applied once the mixer can retarget a live voice - plan B0/B2)")]
    [SerializeField, Min(0f)] private float fadeInSeconds = 0.5f;
    [SerializeField, Min(0f)] private float fadeOutSeconds = 0.5f;

    private PcmAudioService service;
    private BackgroundMusicRewindPlayer legacyPlayer;
    private PcmSourceRuntime streamingSource;
    private ulong activeSourceId;
    private bool bgmRegistered;
    private bool beginSucceeded;
    private bool lastAppliedUsePcmBgm;
    private bool switchAppliedOnce;
    private string loadError;
    private float fadeGain = 1f;
    private float fadeTarget = 1f;
    private float fadeOutOverrideSeconds = -1f;

    public bool IsPcmActive => usePcmBgm;
    public bool IsBgmRegistered => bgmRegistered;
    public string LoadError => loadError;
    public ulong ActiveSourceId => activeSourceId;
    public double TransportRate => service != null ? service.TransportRate : 1d;
    public long DriftSeekCount => service != null && service.Scheduler != null ? service.Scheduler.DriftSeekCount : 0L;
    public long TransportSeekCount => service != null && service.Scheduler != null ? service.Scheduler.TransportSeekCount : 0L;
    public long RestartedVoiceCount => service != null && service.Scheduler != null ? service.Scheduler.RestartedVoiceCount : 0L;
    public double BgmRate => service != null && service.Scheduler != null ? service.Scheduler.BgmRate : 1d;
    public int CachedBlockCount => streamingSource != null ? streamingSource.Blocks.Count : 0;

    /// <summary>Playhead of the live BGM voice, for verification readouts. False while it is unbound.</summary>
    public bool TryGetBgmPlayhead(out double playheadFrames)
    {
        playheadFrames = 0d;
        return service != null
               && service.Scheduler != null
               && service.Output != null
               && service.Scheduler.TryGetBinding(SoundEntityTimeline.BgmEntityId, out var binding)
               && service.Output.TryGetVoicePlayhead(binding.VoiceId, out playheadFrames);
    }

    /// <summary>Voice id currently bound to the BGM event, or 0 when none is bound.</summary>
    public ulong BgmVoiceId =>
        service != null && service.Scheduler != null && service.Scheduler.TryGetBinding(SoundEntityTimeline.BgmEntityId, out var binding)
            ? binding.VoiceId
            : 0UL;

    private void Awake()
    {
        service = GetComponent<PcmAudioService>();
        legacyPlayer = GetComponent<BackgroundMusicRewindPlayer>();
    }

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

    private void Update()
    {
        // Honour a switch flipped in the inspector while playing.
        if (Application.isPlaying && switchAppliedOnce && usePcmBgm != lastAppliedUsePcmBgm)
        {
            ApplySwitchState();
            if (usePcmBgm && !bgmRegistered)
            {
                BeginPcmPlayback();
            }
        }

        // A registered voice keeps ramping even while the switch is off, so a fade-out can finish.
        if (bgmRegistered)
        {
            ApplyFade();
            return;
        }

        if (!usePcmBgm)
        {
            return;
        }

        if (!beginSucceeded)
        {
            // Start() may have run before the service had a sample rate; keep retrying quietly.
            BeginPcmPlayback();
            return;
        }

        // Streaming: wait for the first cached block before creating the voice, so the opening
        // frames never read an empty cache (plan A5).
        TryRegisterBgm();
        ApplyFade();
    }

    /// <summary>
    /// Ramps the live BGM voice between silence and its configured volume. Fades use unscaled time so
    /// they keep running while the game is frozen or rewinding; the ramp is retargeted, not
    /// restarted, when the desired gain changes.
    /// </summary>
    private void ApplyFade()
    {
        if (!bgmRegistered || service == null || service.Scheduler == null)
        {
            return;
        }

        if (Mathf.Approximately(fadeGain, fadeTarget))
        {
            return;
        }

        var duration = fadeTarget > fadeGain
            ? fadeInSeconds
            : fadeOutOverrideSeconds >= 0f ? fadeOutOverrideSeconds : fadeOutSeconds;
        if (duration <= 0f)
        {
            fadeGain = fadeTarget;
        }

        else
        {
            // Linear ramp in normalised gain: after `duration` seconds the accumulated step reaches 1.
            fadeGain = Mathf.MoveTowards(fadeGain, fadeTarget, Time.unscaledDeltaTime / duration);
        }

        var gain = volume * fadeGain;
        service.TryUpdateVoiceGain(SoundEntityTimeline.BgmEntityId, gain, gain, gain, 0.005f);
    }

    /// <summary>Forces one unconditional re-align on the next frame (pause / focus / device change).</summary>
    public void RequestTransportRealign()
    {
        if (service != null)
        {
            service.RequestTransportRealign();
        }
    }

    /// <summary>
    /// Starts a fade-out that must finish inside the caller's window (level transition), so the BGM
    /// reaches silence before the scene — and its AudioSource — is destroyed. Without it the source is
    /// stopped while the signal is still at full volume, which is an audible click.
    /// </summary>
    public void FadeOutForTransition(float seconds)
    {
        fadeOutOverrideSeconds = Mathf.Max(0f, seconds);
        fadeTarget = 0f;
    }

    /// <summary>Fades out the active level's BGM, if there is one.</summary>
    public static void FadeOutActiveForTransition(float seconds)
    {
        var player = UnityEngine.Object.FindFirstObjectByType<BgmPcmVoicePlayer>();
        if (player != null)
        {
            player.FadeOutForTransition(seconds);
        }
    }

    /// <summary>Starts (or restarts) PCM playback. Public so tooling and tests can drive it.</summary>
    public bool BeginPcmPlayback()
    {
        if (service == null)
        {
            service = GetComponent<PcmAudioService>();
        }

        if (service == null)
        {
            loadError = "PcmAudioService is missing on this GameObject.";
            Debug.LogWarning($"[BgmPcmVoicePlayer] {loadError}", this);
            return false;
        }

        if (!service.IsReady)
        {
            loadError = "PcmAudioService is not ready yet (no output sample rate).";
            return false;
        }

        var source = ResolveSource();
        if (source.Kind == BgmSourceKind.None)
        {
            loadError = "no BGM source configured for this level.";
            return false;
        }

        activeSourceId = source.SourceId;
        streamingSource = null;
        bgmRegistered = false;
        beginSucceeded = false;

        if (source.Kind == BgmSourceKind.ResidentAudioClip)
        {
            residentClip = source.ResidentClip;
            if (service.TryEnsureResidentClip(residentClip, activeSourceId, out _, out _))
            {
                TryRegisterBgm();
            }

            if (!bgmRegistered)
            {
                loadError = $"{residentClip.name}: PCM not ready yet.";
                return false;
            }

            loadError = null;
            beginSucceeded = true;
            return true;
        }

        var path = Path.Combine(Application.streamingAssetsPath, source.StreamingRelativePath.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(path))
        {
            loadError = $"streaming source '{source.StreamingRelativePath}' is missing under StreamingAssets.";
            Debug.LogWarning($"[BgmPcmVoicePlayer] {loadError}", this);
            return false;
        }

        streamingSource = service.RegisterStreamingSource(new PcmSourceRegistration(
            activeSourceId,
            path,
            true,
            BgmStartTimelineSample,
            source.Volume,
            source.StreamingRelativePath));
        loadError = null;
        beginSucceeded = streamingSource != null;
        return streamingSource != null;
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
            if (service != null && service.Output != null && service.Output.HasDedicatedSource)
            {
                var sharedSource = GetComponent<AudioSource>();
                if (sharedSource != null)
                {
                    sharedSource.Stop();
                }
            }

            fadeTarget = 1f;
            return;
        }

        // Leaving the PCM path: ramp the live voice down instead of cutting it.
        fadeTarget = 0f;
        if (legacyPlayer != null)
        {
            legacyPlayer.enabled = true;
        }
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

    private void TryRegisterBgm()
    {
        if (service == null || service.Scheduler == null || service.HasBgm)
        {
            bgmRegistered = service != null && service.HasBgm;
            return;
        }

        PcmSourceInfo info;
        if (streamingSource != null)
        {
            // Streaming waits for the first cached block (plan A5: no silent opening gap).
            if (!streamingSource.IsReady || streamingSource.HasError || streamingSource.Blocks.Count == 0)
            {
                return;
            }

            info = streamingSource.Info;
        }
        else
        {
            if (residentClip == null || !service.TryEnsureResidentClip(residentClip, activeSourceId, out info, out _))
            {
                return;
            }
        }

        if (info.OutputFrameCount <= 0L)
        {
            return;
        }

        // A fade-in starts from silence, so the voice is registered at gain 0 and ramped up by
        // ApplyFade(); without a fade it starts at its configured volume.
        fadeGain = fadeInSeconds > 0f ? 0f : 1f;
        fadeTarget = 1f;
        service.RegisterBgm(new SoundEntity(
            SoundEntityTimeline.BgmEntityId,
            SoundEntityKind.Bgm,
            activeSourceId,
            BgmStartTimelineSample,
            info.OutputFrameCount,
            info.Channels,
            true,
            volume * fadeGain,
            SoundEntityTimeline.BgmPriority));
        bgmRegistered = true;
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

    private static ulong DeriveSourceId(string sourceName)
    {
        // FNV-1a over the source name: stable across sessions, so a rebind (level reload, A/B toggle)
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

    /// <summary>Linear resampler used when a clip's rate differs from the device rate (plan §3.3).</summary>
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
}
