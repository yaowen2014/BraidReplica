using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(AudioSource))]
public sealed class BackgroundMusicRewindPlayer : MonoBehaviour, IRewindable
{
    private const float LoopDetectionToleranceSeconds = 0.05f;
    private const float AudioSeekToleranceSeconds = 0.01f;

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
    private float cumulativePlaybackSeconds;
    private float lastObservedClipLocalSeconds;
    private bool hasObservedPlaybackTime;
    private bool wasPlayingAtCurrentHistoryPoint;

    private void Reset()
    {
        EnsureAudioSource();
        ApplyAudioSourceConfiguration();
    }

    private void Awake()
    {
        EnsureAudioSource();
        ApplyAudioSourceConfiguration();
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
        ApplyAudioSourceConfiguration();
    }

    private void Update()
    {
        if (!Application.isPlaying)
        {
            return;
        }

        var manager = TimeRewindManager.Instance;
        if (manager != null && manager.IsRewindingFor(this))
        {
            return;
        }

        UpdateNaturalPlaybackTracking();
    }

    [ContextMenu("Start Playback")]
    public void StartPlayback()
    {
        EnsureAudioSource();
        ApplyAudioSourceConfiguration();
        if (!CanPlayClip())
        {
            wasPlayingAtCurrentHistoryPoint = false;
            return;
        }

        ApplyPlaybackTime(cumulativePlaybackSeconds);
        audioSource.Play();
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
        EnsureAudioSource();
        if (audioSource != null && audioSource.isPlaying)
        {
            audioSource.Pause();
        }
    }

    public void OnRewindEnd()
    {
        EnsureAudioSource();
        if (audioSource == null)
        {
            return;
        }

        ApplyPlaybackTime(cumulativePlaybackSeconds);
        if (wasPlayingAtCurrentHistoryPoint && CanPlayClip())
        {
            audioSource.UnPause();
            if (!audioSource.isPlaying)
            {
                audioSource.Play();
            }
        }
        else
        {
            audioSource.Pause();
        }

        lastObservedClipLocalSeconds = audioSource.time;
        hasObservedPlaybackTime = true;
    }

    private void ApplySnapshot(in Snapshot snapshot)
    {
        EnsureAudioSource();
        cumulativePlaybackSeconds = Mathf.Max(0f, snapshot.CumulativePlaybackSeconds);
        wasPlayingAtCurrentHistoryPoint = snapshot.WasPlaying && CanPlayClip();

        ApplyPlaybackTime(cumulativePlaybackSeconds);
        if (audioSource != null)
        {
            lastObservedClipLocalSeconds = audioSource.time;
            hasObservedPlaybackTime = true;
        }
    }

    private void UpdateNaturalPlaybackTracking()
    {
        EnsureAudioSource();
        if (audioSource == null)
        {
            return;
        }

        ApplyAudioSourceConfiguration();
        if (!CanPlayClip())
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

    private void ApplyPlaybackTime(float totalSeconds)
    {
        if (audioSource == null)
        {
            return;
        }

        if (!CanPlayClip())
        {
            audioSource.clip = bgmClip;
            audioSource.time = 0f;
            return;
        }

        var mappedLocalSeconds = MapToClipLocalTime(totalSeconds, bgmClip.length);
        if (Mathf.Abs(audioSource.time - mappedLocalSeconds) > AudioSeekToleranceSeconds)
        {
            audioSource.time = mappedLocalSeconds;
            return;
        }

        audioSource.time = mappedLocalSeconds;
    }

    private void ApplyAudioSourceConfiguration()
    {
        if (audioSource == null)
        {
            return;
        }

        audioSource.playOnAwake = false;
        audioSource.loop = true;
        audioSource.spatialBlend = 0f;
        audioSource.volume = volume;
        audioSource.clip = bgmClip;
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
        wasPlayingAtCurrentHistoryPoint = false;
    }

    private bool CanPlayClip()
    {
        return audioSource != null && bgmClip != null && bgmClip.length > Mathf.Epsilon;
    }

    private static float GetLoopBaseSeconds(float totalSeconds, float clipLength)
    {
        if (clipLength <= Mathf.Epsilon)
        {
            return 0f;
        }

        return Mathf.Floor(Mathf.Max(0f, totalSeconds) / clipLength) * clipLength;
    }

    private static float MapToClipLocalTime(float totalSeconds, float clipLength)
    {
        if (clipLength <= Mathf.Epsilon)
        {
            return 0f;
        }

        return Mathf.Repeat(Mathf.Max(0f, totalSeconds), clipLength);
    }
}
