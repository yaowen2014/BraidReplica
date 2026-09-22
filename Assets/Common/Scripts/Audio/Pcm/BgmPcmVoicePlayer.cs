using System;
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
    [Tooltip("StreamingAssets-relative OGG path. Streaming playback lands in A5.")]
    [SerializeField] private string streamingRelativePath;
    [Tooltip("Explicit source id (decimal or 0x-hex). Empty means 'resolve from the BGM catalog' (see plan 3.14).")]
    [SerializeField] private string sourceIdOverride;
    [SerializeField, Range(0f, 1f)] private float volume = 0.75f;
    [Header("Fades (applied once the mixer can retarget a live voice - plan B0)")]
    [SerializeField, Min(0f)] private float fadeInSeconds = 0.5f;
    [SerializeField, Min(0f)] private float fadeOutSeconds = 0.5f;

    private PcmAudioOutput output;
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

        BeginPcmPlayback();
    }

    private void Update()
    {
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

        if (!string.IsNullOrWhiteSpace(streamingRelativePath) && residentClip == null)
        {
            // Streaming is A5; refusing loudly keeps a half-wired prefab from playing silence.
            loadError = "streaming BGM is not wired yet (plan A5); assign a short Resident Clip for now.";
            Debug.LogWarning($"[BgmPcmVoicePlayer] {loadError}", this);
            return false;
        }

        if (residentClip == null)
        {
            loadError = "no BGM source configured.";
            return false;
        }

        if (!TryLoadResidentClip(out var info, out var block))
        {
            return false;
        }

        ActiveSourceId = TryParseSourceId(sourceIdOverride, out var overrideId) ? overrideId : DeriveSourceId();
        cache = new PcmSourceCache(
            new ResidentSourceDecoder(info, block, ActiveSourceId),
            output.SampleRate,
            blockFrames: (int)Math.Max(1L, info.OutputFrameCount),
            prefetchMarginFrames: 1,
            maxResidentBlocks: 2);
        cache.Register(new PcmSourceRegistration(ActiveSourceId, $"resident://{residentClip.name}", true, BgmStartTimelineSample, volume, residentClip.name));
        scheduler = new PcmVoiceScheduler();
        scheduler.Configure(output);
        // A level's BGM is a single looping event; there is nothing old to forget.
        scheduler.EventLogRetentionSeconds = 0f;
        transport.Reset();
        wasRewinding = false;
        loadError = null;
        return true;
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

    private ulong DeriveSourceId()
    {
        // FNV-1a over the clip name: stable across sessions, so a rebind (level reload, A/B toggle)
        // reuses the same source identity instead of looking like a new source every time.
        const ulong offset = 0xCBF29CE484222325UL;
        const ulong prime = 0x100000001B3UL;
        var hash = offset;
        var name = residentClip.name;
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
            volume));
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
