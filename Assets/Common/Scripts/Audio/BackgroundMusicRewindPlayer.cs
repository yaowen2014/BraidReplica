using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(AudioSource))]
public sealed class BackgroundMusicRewindPlayer : MonoBehaviour, IRewindable
{
    private const float LoopDetectionToleranceSeconds = 0.05f;
    private const float AudioSeekToleranceSeconds = 0.01f;
    private const float ReverseClipEndEpsilonSeconds = 0.001f;

    private struct Snapshot
    {
        public float CumulativePlaybackSeconds;
        public bool WasPlaying;
    }

    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip bgmClip;
    [SerializeField] private bool playOnStart = true;
    [SerializeField, Range(0f, 1f)] private float volume = 0.75f;

    private RewindBuffer<Snapshot> buffer;
    private AudioClip runtimeReversedBgmClip;
    private float cumulativePlaybackSeconds;
    private float lastObservedClipLocalSeconds;
    private bool hasObservedPlaybackTime;
    private bool reverseClipLoadRequested;
    private bool reverseClipFailureLogged;
    private bool pausedByWorldFreeze;
    private bool wasPlayingAtCurrentHistoryPoint;

    private void Reset()
    {
        EnsureAudioSource();
        ApplyBaseAudioSourceConfiguration();
    }

    private void Awake()
    {
        EnsureAudioSource();
        ApplyBaseAudioSourceConfiguration();
        ResetPlaybackState();
        EnsureBuffer();
    }

    private void Start()
    {
        if (Application.isPlaying && playOnStart)
        {
            StartPlayback();
        }
    }

    private void OnEnable()
    {
        var manager = TimeRewindManager.Instance;
        if (manager != null)
        {
            manager.Register(this);
            EnsureBuffer();
        }
    }

    private void OnDisable()
    {
        if (TimeRewindManager.Instance != null)
        {
            TimeRewindManager.Instance.Unregister(this);
        }
    }

    private void OnValidate()
    {
        volume = Mathf.Clamp01(volume);
        EnsureAudioSource();
        ApplyBaseAudioSourceConfiguration();
    }

    private void Update()
    {
        if (!Application.isPlaying)
        {
            return;
        }

        EnsureRuntimeReversedClip();
        var manager = TimeRewindManager.Instance;
        if (manager != null && manager.IsRewindingFor(this))
        {
            pausedByWorldFreeze = false;
            UpdateRewindPlayback(manager);
            return;
        }

        if (manager != null && manager.IsDeathFreezeActive)
        {
            if (!pausedByWorldFreeze)
            {
                UpdateNaturalPlaybackTracking();
                PauseForWorldFreeze();
            }

            return;
        }

        if (pausedByWorldFreeze)
        {
            ResumeAfterWorldFreeze();
        }

        UpdateNaturalPlaybackTracking();
    }

    [ContextMenu("Start Playback")]
    public void StartPlayback()
    {
        EnsureAudioSource();
        ApplyBaseAudioSourceConfiguration();
        if (!CanPlayForwardClip())
        {
            wasPlayingAtCurrentHistoryPoint = false;
            return;
        }

        ApplyPlaybackState(bgmClip, MapForwardPlaybackTime(cumulativePlaybackSeconds, bgmClip.length), 1f, true);
        wasPlayingAtCurrentHistoryPoint = true;
        lastObservedClipLocalSeconds = audioSource.time;
        hasObservedPlaybackTime = true;
    }

    [ContextMenu("Stop Playback")]
    public void StopPlayback()
    {
        EnsureAudioSource();
        if (audioSource == null)
        {
            return;
        }

        audioSource.Stop();
        cumulativePlaybackSeconds = 0f;
        lastObservedClipLocalSeconds = 0f;
        hasObservedPlaybackTime = false;
        pausedByWorldFreeze = false;
        wasPlayingAtCurrentHistoryPoint = false;
    }

    public void CaptureSnapshot()
    {
        EnsureBuffer();
        if (buffer == null)
        {
            return;
        }

        UpdateNaturalPlaybackTracking();
        buffer.Push(new Snapshot
        {
            CumulativePlaybackSeconds = cumulativePlaybackSeconds,
            WasPlaying = wasPlayingAtCurrentHistoryPoint
        });
    }

    public void StepBackward()
    {
        if (buffer == null || !buffer.TryStepBackward(out var snapshot))
        {
            return;
        }

        ApplySnapshot(snapshot);
    }

    public void StepForward()
    {
        if (buffer == null || !buffer.TryStepForward(out var snapshot))
        {
            return;
        }

        ApplySnapshot(snapshot);
    }

    public void OnRewindStart()
    {
        var manager = TimeRewindManager.Instance;
        if (manager == null)
        {
            return;
        }

        UpdateRewindPlayback(manager);
    }

    public void OnRewindEnd()
    {
        EnsureAudioSource();
        if (audioSource == null)
        {
            return;
        }

        ApplyPlaybackState(
            bgmClip,
            CanPlayForwardClip() ? MapForwardPlaybackTime(cumulativePlaybackSeconds, bgmClip.length) : 0f,
            1f,
            wasPlayingAtCurrentHistoryPoint && CanPlayForwardClip());
        lastObservedClipLocalSeconds = audioSource.time;
        hasObservedPlaybackTime = true;
    }

    private void ApplySnapshot(in Snapshot snapshot)
    {
        EnsureAudioSource();
        cumulativePlaybackSeconds = Mathf.Max(0f, snapshot.CumulativePlaybackSeconds);
        wasPlayingAtCurrentHistoryPoint = snapshot.WasPlaying && CanPlayForwardClip();

        ApplyPlaybackTime(
            audioSource != null && audioSource.clip == runtimeReversedBgmClip && CanPlayReverseClip()
                ? runtimeReversedBgmClip
                : bgmClip,
            cumulativePlaybackSeconds);
        if (audioSource != null)
        {
            lastObservedClipLocalSeconds = audioSource.time;
            hasObservedPlaybackTime = true;
        }

        var manager = TimeRewindManager.Instance;
        if (manager != null && manager.IsRewindingFor(this))
        {
            UpdateRewindPlayback(manager);
        }
    }

    private void UpdateNaturalPlaybackTracking()
    {
        EnsureAudioSource();
        if (audioSource == null)
        {
            return;
        }

        ApplyBaseAudioSourceConfiguration();
        if (!CanPlayForwardClip())
        {
            cumulativePlaybackSeconds = 0f;
            lastObservedClipLocalSeconds = 0f;
            hasObservedPlaybackTime = false;
            wasPlayingAtCurrentHistoryPoint = false;
            return;
        }

        var isNaturallyPlaying = audioSource.isPlaying;
        var currentLocalSeconds = audioSource.time;
        if (!hasObservedPlaybackTime)
        {
            lastObservedClipLocalSeconds = currentLocalSeconds;
            hasObservedPlaybackTime = true;
        }

        if (isNaturallyPlaying &&
            currentLocalSeconds + LoopDetectionToleranceSeconds < lastObservedClipLocalSeconds)
        {
            cumulativePlaybackSeconds += bgmClip.length;
        }

        cumulativePlaybackSeconds = Mathf.Max(0f, cumulativePlaybackSeconds);
        cumulativePlaybackSeconds = GetLoopBaseSeconds(cumulativePlaybackSeconds, bgmClip.length) + currentLocalSeconds;
        lastObservedClipLocalSeconds = currentLocalSeconds;
        wasPlayingAtCurrentHistoryPoint = isNaturallyPlaying;
    }

    private void UpdateRewindPlayback(TimeRewindManager manager)
    {
        EnsureAudioSource();
        ApplyBaseAudioSourceConfiguration();
        if (audioSource == null)
        {
            return;
        }

        if (!wasPlayingAtCurrentHistoryPoint || !CanPlayForwardClip())
        {
            audioSource.Pause();
            return;
        }

        var rewindSpeed = manager.CurrentTimeSpeed;
        if (rewindSpeed == 0)
        {
            audioSource.Pause();
            return;
        }

        var playbackRate = Mathf.Max(1f, Mathf.Abs(rewindSpeed));
        if (rewindSpeed < 0)
        {
            if (!CanPlayReverseClip())
            {
                audioSource.Pause();
                return;
            }

            ApplyPlaybackState(
                runtimeReversedBgmClip,
                MapReversePlaybackTime(cumulativePlaybackSeconds, bgmClip.length),
                playbackRate,
                true);
            return;
        }

        ApplyPlaybackState(
            bgmClip,
            MapForwardPlaybackTime(cumulativePlaybackSeconds, bgmClip.length),
            playbackRate,
            true);
    }

    private void ApplyPlaybackTime(AudioClip targetClip, float totalSeconds)
    {
        if (audioSource == null)
        {
            return;
        }

        if (targetClip == null || targetClip.length <= Mathf.Epsilon)
        {
            audioSource.clip = targetClip;
            audioSource.time = 0f;
            return;
        }

        var mappedLocalSeconds = targetClip == runtimeReversedBgmClip
            ? MapReversePlaybackTime(totalSeconds, targetClip.length)
            : MapForwardPlaybackTime(totalSeconds, targetClip.length);
        var maxPlayableTime = Mathf.Max(0f, targetClip.length - ReverseClipEndEpsilonSeconds);

        if (audioSource.clip != targetClip)
        {
            audioSource.clip = targetClip;
            audioSource.time = Mathf.Clamp(mappedLocalSeconds, 0f, maxPlayableTime);
            return;
        }

        if (Mathf.Abs(audioSource.time - mappedLocalSeconds) > AudioSeekToleranceSeconds)
        {
            audioSource.time = Mathf.Clamp(mappedLocalSeconds, 0f, maxPlayableTime);
            return;
        }

        audioSource.time = Mathf.Clamp(mappedLocalSeconds, 0f, maxPlayableTime);
    }

    private void ApplyPlaybackState(AudioClip targetClip, float localSeconds, float pitch, bool shouldPlay)
    {
        if (audioSource == null)
        {
            return;
        }

        ApplyBaseAudioSourceConfiguration();
        audioSource.pitch = Mathf.Max(0.01f, pitch);

        var clipChanged = audioSource.clip != targetClip;
        var maxPlayableTime = targetClip != null
            ? Mathf.Max(0f, targetClip.length - ReverseClipEndEpsilonSeconds)
            : 0f;
        var clampedTime = Mathf.Clamp(localSeconds, 0f, maxPlayableTime);
        if (clipChanged)
        {
            audioSource.clip = targetClip;
            audioSource.time = clampedTime;
        }
        else if (Mathf.Abs(audioSource.time - clampedTime) > AudioSeekToleranceSeconds)
        {
            audioSource.time = clampedTime;
        }

        if (!shouldPlay || targetClip == null)
        {
            audioSource.Pause();
            return;
        }

        if (clipChanged || !audioSource.isPlaying)
        {
            audioSource.Play();
        }
    }

    private void ApplyBaseAudioSourceConfiguration()
    {
        if (audioSource == null)
        {
            return;
        }

        audioSource.playOnAwake = false;
        audioSource.loop = true;
        audioSource.spatialBlend = 0f;
        audioSource.volume = volume;
    }

    private void EnsureAudioSource()
    {
        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>();
        }
    }

    private void EnsureBuffer()
    {
        if (buffer != null)
        {
            return;
        }

        var manager = TimeRewindManager.Instance;
        if (manager != null)
        {
            buffer = new RewindBuffer<Snapshot>(manager.BufferCapacity);
        }
    }

    private void ResetPlaybackState()
    {
        cumulativePlaybackSeconds = 0f;
        lastObservedClipLocalSeconds = 0f;
        hasObservedPlaybackTime = false;
        pausedByWorldFreeze = false;
        reverseClipLoadRequested = false;
        reverseClipFailureLogged = false;
        wasPlayingAtCurrentHistoryPoint = false;
    }

    private void PauseForWorldFreeze()
    {
        if (audioSource == null)
        {
            return;
        }

        audioSource.Pause();
        pausedByWorldFreeze = true;
    }

    private void ResumeAfterWorldFreeze()
    {
        if (audioSource == null)
        {
            pausedByWorldFreeze = false;
            return;
        }

        ApplyPlaybackState(
            bgmClip,
            CanPlayForwardClip() ? MapForwardPlaybackTime(cumulativePlaybackSeconds, bgmClip.length) : 0f,
            1f,
            wasPlayingAtCurrentHistoryPoint && CanPlayForwardClip());
        lastObservedClipLocalSeconds = audioSource.time;
        hasObservedPlaybackTime = true;
        pausedByWorldFreeze = false;
    }

    private bool CanPlayForwardClip()
    {
        return audioSource != null && bgmClip != null && bgmClip.length > Mathf.Epsilon;
    }

    private bool CanPlayReverseClip()
    {
        return audioSource != null && runtimeReversedBgmClip != null && runtimeReversedBgmClip.length > Mathf.Epsilon;
    }

    private void EnsureRuntimeReversedClip()
    {
        if (!Application.isPlaying || runtimeReversedBgmClip != null || bgmClip == null)
        {
            return;
        }

        if (bgmClip.loadState == AudioDataLoadState.Unloaded)
        {
            if (!reverseClipLoadRequested)
            {
                bgmClip.LoadAudioData();
                reverseClipLoadRequested = true;
            }

            return;
        }

        if (bgmClip.loadState != AudioDataLoadState.Loaded)
        {
            return;
        }

        if (TryBuildRuntimeReversedClip() || reverseClipFailureLogged)
        {
            return;
        }

        Debug.LogWarning(
            $"[BackgroundMusicRewindPlayer] Failed to build reversed runtime clip for {bgmClip.name}.",
            this);
        reverseClipFailureLogged = true;
    }

    private bool TryBuildRuntimeReversedClip()
    {
        if (bgmClip == null)
        {
            return false;
        }

        var totalSampleCount = bgmClip.samples * bgmClip.channels;
        if (totalSampleCount <= 0)
        {
            return false;
        }

        var sourceSamples = new float[totalSampleCount];
        if (!bgmClip.GetData(sourceSamples, 0))
        {
            return false;
        }

        var reversedSamples = new float[totalSampleCount];
        var frameCount = bgmClip.samples;
        var channelCount = bgmClip.channels;
        for (var frameIndex = 0; frameIndex < frameCount; frameIndex++)
        {
            var sourceOffset = (frameCount - 1 - frameIndex) * channelCount;
            var destinationOffset = frameIndex * channelCount;
            System.Array.Copy(sourceSamples, sourceOffset, reversedSamples, destinationOffset, channelCount);
        }

        runtimeReversedBgmClip = AudioClip.Create(
            $"{bgmClip.name}_Reversed_Runtime",
            frameCount,
            channelCount,
            bgmClip.frequency,
            false);
        runtimeReversedBgmClip.SetData(reversedSamples, 0);
        return true;
    }

    private void OnDestroy()
    {
        if (runtimeReversedBgmClip != null)
        {
            Destroy(runtimeReversedBgmClip);
        }
    }

    private static float GetLoopBaseSeconds(float totalSeconds, float clipLength)
    {
        if (clipLength <= Mathf.Epsilon)
        {
            return 0f;
        }

        return Mathf.Floor(Mathf.Max(0f, totalSeconds) / clipLength) * clipLength;
    }

    private static float MapForwardPlaybackTime(float totalSeconds, float clipLength)
    {
        if (clipLength <= Mathf.Epsilon)
        {
            return 0f;
        }

        return Mathf.Repeat(Mathf.Max(0f, totalSeconds), clipLength);
    }

    private static float MapReversePlaybackTime(float totalSeconds, float clipLength)
    {
        if (clipLength <= Mathf.Epsilon)
        {
            return 0f;
        }

        var forwardLocalSeconds = MapForwardPlaybackTime(totalSeconds, clipLength);
        var reverseLocalSeconds = clipLength - forwardLocalSeconds;
        var maxPlayableTime = Mathf.Max(0f, clipLength - ReverseClipEndEpsilonSeconds);
        if (reverseLocalSeconds >= clipLength)
        {
            return maxPlayableTime;
        }

        return Mathf.Clamp(reverseLocalSeconds, 0f, maxPlayableTime);
    }
}
