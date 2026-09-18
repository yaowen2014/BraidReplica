using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class PcmMixerClipEntry
{
    [Tooltip("Optional name shown in the KC diagnostics.")]
    public string displayName;
    public AudioClip clip;
    public bool enabled = true;
    [Min(0f), Tooltip("Timeline time in seconds at which this clip becomes active.")]
    public float startTimeSeconds;
    public bool loop;
    [Range(0f, 1f)] public float gain = 0.75f;
}

/// <summary>
/// Inspector-facing experiment source. It owns all AudioClip access and PCM
/// conversion on Unity's main thread; the mixer receives only immutable float
/// arrays and therefore never calls AudioClip.GetData from its DSP callback.
/// </summary>
[DisallowMultipleComponent]
public sealed class PcmMixerAudioExperiment : MonoBehaviour
{
    [SerializeField] private PcmStreamMixerRewindController mixer;
    [SerializeField] private PcmMixerClipEntry[] clips = Array.Empty<PcmMixerClipEntry>();

    private readonly List<string> loadMessages = new();

    public int ConfiguredClipCount => clips?.Length ?? 0;
    public int LoadedClipCount { get; private set; }
    public int FailedClipCount { get; private set; }
    public string LoadSummary => loadMessages.Count == 0 ? "No clips configured." : string.Join("\n", loadMessages);

    public void Configure(PcmStreamMixerRewindController outputMixer)
    {
        mixer = outputMixer;
    }

    /// <summary>Convenience API for runtime probes; Inspector editing uses the serialized array.</summary>
    public void SetClips(PcmMixerClipEntry[] entries)
    {
        clips = entries ?? Array.Empty<PcmMixerClipEntry>();
        RebuildAndPublish();
    }

    private void Start() => RebuildAndPublish();

    [ContextMenu("Rebuild PCM Events From Inspector Clips")]
    public void RebuildAndPublish()
    {
        mixer ??= FindFirstObjectByType<PcmStreamMixerRewindController>();
        if (mixer == null)
        {
            Debug.LogError("[KC063] PCM Audio Experiment has no PCM Stream Mixer.", this);
            return;
        }

        LoadedClipCount = 0;
        FailedClipCount = 0;
        loadMessages.Clear();
        var events = new List<PcmSoundEvent>(ConfiguredClipCount);
        var outputRate = mixer.SampleRate;
        for (var index = 0; index < ConfiguredClipCount; index++)
        {
            var entry = clips[index];
            if (entry == null || !entry.enabled)
            {
                continue;
            }

            if (entry.clip == null)
            {
                FailedClipCount++;
                loadMessages.Add($"[{index}] Missing AudioClip.");
                continue;
            }

            if (!TryDecode(entry.clip, outputRate, out var samples, out var sourceChannels, out var message))
            {
                FailedClipCount++;
                loadMessages.Add($"[{index}] {entry.clip.name}: {message}");
                Debug.LogWarning($"[KC063] {entry.clip.name}: {message}", this);
                continue;
            }

            var startSample = Math.Max(0L, (long)Math.Round(entry.startTimeSeconds * outputRate));
            events.Add(new PcmSoundEvent((ulong)(index + 1), samples, sourceChannels, startSample, entry.loop, entry.gain, PcmPlaybackDirection.Forward));
            LoadedClipCount++;
            var label = string.IsNullOrWhiteSpace(entry.displayName) ? entry.clip.name : entry.displayName;
            loadMessages.Add($"[{index}] {label}: {entry.clip.frequency} Hz/{entry.clip.channels} ch -> {outputRate} Hz/{sourceChannels} ch, {samples.Length / sourceChannels} frames.");
        }

        mixer.SetTimelineEvents(events.ToArray());
    }

    public static bool TryDecode(AudioClip clip, int outputRate, out float[] samples, out int channels, out string message)
    {
        samples = null;
        channels = 0;
        message = null;
        if (clip == null)
        {
            message = "AudioClip is null.";
            return false;
        }

        if (clip.loadState == AudioDataLoadState.Unloaded)
        {
            clip.LoadAudioData();
        }

        if (clip.loadState == AudioDataLoadState.Failed)
        {
            message = "Audio data failed to load. Use a non-streaming clip with readable PCM audio data.";
            return false;
        }

        channels = Mathf.Max(1, clip.channels);
        var source = new float[clip.samples * channels];
        if (!clip.GetData(source, 0))
        {
            message = "AudioClip.GetData failed. The clip may be configured as Streaming; set Load Type to Decompress On Load for this KC.";
            return false;
        }

        if (clip.frequency == outputRate)
        {
            samples = source;
            message = "Loaded without resampling.";
            return true;
        }

        samples = ResampleInterleaved(source, channels, clip.frequency, outputRate);
        message = $"Loaded and linearly resampled from {clip.frequency} Hz to {outputRate} Hz.";
        return true;
    }

    /// <summary>Main-thread linear resampler. It is intentionally outside the audio callback.</summary>
    public static float[] ResampleInterleaved(float[] source, int channels, int sourceRate, int outputRate)
    {
        if (source == null || source.Length == 0 || channels <= 0 || sourceRate <= 0 || outputRate <= 0)
        {
            return Array.Empty<float>();
        }

        var sourceFrames = source.Length / channels;
        var targetFrames = Mathf.Max(1, Mathf.RoundToInt(sourceFrames * (outputRate / (float)sourceRate)));
        var result = new float[targetFrames * channels];
        var step = sourceRate / (double)outputRate;
        for (var targetFrame = 0; targetFrame < targetFrames; targetFrame++)
        {
            var sourcePosition = targetFrame * step;
            var firstFrame = Math.Min(sourceFrames - 1, (int)sourcePosition);
            var secondFrame = Math.Min(sourceFrames - 1, firstFrame + 1);
            var fraction = (float)(sourcePosition - firstFrame);
            for (var channel = 0; channel < channels; channel++)
            {
                var first = source[firstFrame * channels + channel];
                var second = source[secondFrame * channels + channel];
                result[targetFrame * channels + channel] = first + (second - first) * fraction;
            }
        }

        return result;
    }
}
