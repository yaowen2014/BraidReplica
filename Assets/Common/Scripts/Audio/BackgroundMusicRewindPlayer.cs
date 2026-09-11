using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(AudioSource))]
public sealed class BackgroundMusicRewindPlayer : MonoBehaviour, IRewindable
{
    private const float LoopDetectionToleranceSeconds = 0.05f;
    private const float AudioSeekToleranceSeconds = 0.01f;
    private const float ReverseClipEndEpsilonSeconds = 0.001f;
    private const int RuntimeAcceleratedSpeed4 = 4;
    private const int RuntimeAcceleratedSpeed8 = 8;

    private struct Snapshot
    {
        public float CumulativePlaybackSeconds;
        public bool WasPlaying;
    }
    private sealed class SnapshotCodec : IRewindStateCodec<Snapshot>
    { public string CodecId=>"background-music/v1"; public int Version=>1; public int KeyframeInterval=>300; public bool StatesEqual(in Snapshot a,in Snapshot b)=>a.CumulativePlaybackSeconds==b.CumulativePlaybackSeconds&&a.WasPlaying==b.WasPlaying; public void WriteKeyframe(in Snapshot a,in Snapshot b,RewindStateWriter w){W(in a,w);W(in b,w);} public void WriteDifference(in Snapshot a,in Snapshot b,RewindStateWriter w)=>WriteKeyframe(in a,in b,w); public void ApplyKeyframe(ref Snapshot s,ref RewindStateReader r,bool f){var a=R(ref r);var b=R(ref r);s=f?b:a;} public void ApplyDifference(ref Snapshot s,ref RewindStateReader r,bool f)=>ApplyKeyframe(ref s,ref r,f); private static void W(in Snapshot s,RewindStateWriter w){w.WriteSingle(s.CumulativePlaybackSeconds);w.WriteBool(s.WasPlaying);} private static Snapshot R(ref RewindStateReader r)=>new(){CumulativePlaybackSeconds=r.ReadSingle(),WasPlaying=r.ReadBool()}; }

    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip bgmClip;
    [SerializeField] private bool playOnStart = true;
    [SerializeField, Range(0f, 1f)] private float volume = 0.75f;

    private RewindStateTimeline<Snapshot> history;
    private AudioClip runtimeReversedBgmClip;
    private AudioClip runtimeSpeed4BgmClip;
    private AudioClip runtimeSpeed8BgmClip;
    private AudioClip runtimeSpeed4ReversedBgmClip;
    private AudioClip runtimeSpeed8ReversedBgmClip;
    private float cumulativePlaybackSeconds;
    private float lastObservedClipLocalSeconds;
    private bool hasObservedPlaybackTime;
    private bool runtimeClipLoadRequested;
    private bool runtimeClipFailureLogged;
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
        EnsureHistory();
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
            EnsureHistory();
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

        EnsureRuntimePlaybackClips();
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
        EnsureHistory(); if (history == null)
        {
            return;
        }

        UpdateNaturalPlaybackTracking();
        history.Capture(CreateSnapshot());
    }

    public void StepBackward()
    {
        var snapshot=CreateSnapshot(); if (history == null || !history.Restore(true,ref snapshot))
        {
            return;
        }

        ApplySnapshot(snapshot);
    }

    public void StepForward()
    {
        var snapshot=CreateSnapshot(); if (history == null || !history.Restore(false,ref snapshot))
        {
            return;
        }

        ApplySnapshot(snapshot);
    }

    public void OnRewindStart()
    {
        history?.BeginRestore(TimeRewindManager.Instance != null ? TimeRewindManager.Instance.CurrentTimelineFrameId : -1);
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
        if (playbackRate >= RuntimeAcceleratedSpeed4)
        {
            var isReverse = rewindSpeed < 0;
            var acceleratedClip = GetRuntimeAcceleratedClip(isReverse, Mathf.RoundToInt(playbackRate));
            if (acceleratedClip == null || acceleratedClip.length <= Mathf.Epsilon)
            {
                audioSource.Pause();
                return;
            }

            ApplyPlaybackState(
                acceleratedClip,
                MapAcceleratedPlaybackTime(
                    cumulativePlaybackSeconds,
                    bgmClip.length,
                    playbackRate,
                    isReverse,
                    acceleratedClip.length),
                1f,
                true);
            return;
        }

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

    private Snapshot CreateSnapshot()=>new(){CumulativePlaybackSeconds=cumulativePlaybackSeconds,WasPlaying=wasPlayingAtCurrentHistoryPoint};
    private void EnsureHistory()
    {
        if (history != null)
        {
            return;
        }

        var manager = TimeRewindManager.Instance;
        if (manager != null)
        {
            history = new RewindStateTimeline<Snapshot>(this, manager.HistoryStore, new SnapshotCodec());
        }
    }

    private void ResetPlaybackState()
    {
        cumulativePlaybackSeconds = 0f;
        lastObservedClipLocalSeconds = 0f;
        hasObservedPlaybackTime = false;
        pausedByWorldFreeze = false;
        runtimeClipLoadRequested = false;
        runtimeClipFailureLogged = false;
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

    private AudioClip GetRuntimeAcceleratedClip(bool reversed, int playbackRate)
    {
        if (playbackRate == RuntimeAcceleratedSpeed4)
        {
            return reversed ? runtimeSpeed4ReversedBgmClip : runtimeSpeed4BgmClip;
        }

        if (playbackRate == RuntimeAcceleratedSpeed8)
        {
            return reversed ? runtimeSpeed8ReversedBgmClip : runtimeSpeed8BgmClip;
        }

        return null;
    }

    private void EnsureRuntimePlaybackClips()
    {
        if (!Application.isPlaying || HasRuntimePlaybackClips() || bgmClip == null)
        {
            return;
        }

        if (bgmClip.loadState == AudioDataLoadState.Unloaded)
        {
            if (!runtimeClipLoadRequested)
            {
                bgmClip.LoadAudioData();
                runtimeClipLoadRequested = true;
            }

            return;
        }

        if (bgmClip.loadState != AudioDataLoadState.Loaded)
        {
            return;
        }

        if (TryBuildRuntimePlaybackClips() || runtimeClipFailureLogged)
        {
            return;
        }

        Debug.LogWarning(
            $"[BackgroundMusicRewindPlayer] Failed to build runtime rewind clips for {bgmClip.name}.",
            this);
        runtimeClipFailureLogged = true;
    }

    private bool HasRuntimePlaybackClips()
    {
        return runtimeReversedBgmClip != null &&
            runtimeSpeed4BgmClip != null &&
            runtimeSpeed8BgmClip != null &&
            runtimeSpeed4ReversedBgmClip != null &&
            runtimeSpeed8ReversedBgmClip != null;
    }

    private bool TryBuildRuntimePlaybackClips()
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

        var frameCount = bgmClip.samples;
        var channelCount = bgmClip.channels;
        runtimeReversedBgmClip = CreateRuntimePlaybackClip(
            $"{bgmClip.name}_Reversed_Runtime",
            sourceSamples,
            frameCount,
            channelCount,
            bgmClip.frequency,
            1,
            true);
        runtimeSpeed4BgmClip = CreateRuntimePlaybackClip(
            $"{bgmClip.name}_Speed4_Runtime",
            sourceSamples,
            frameCount,
            channelCount,
            bgmClip.frequency,
            RuntimeAcceleratedSpeed4,
            false);
        runtimeSpeed8BgmClip = CreateRuntimePlaybackClip(
            $"{bgmClip.name}_Speed8_Runtime",
            sourceSamples,
            frameCount,
            channelCount,
            bgmClip.frequency,
            RuntimeAcceleratedSpeed8,
            false);
        runtimeSpeed4ReversedBgmClip = CreateRuntimePlaybackClip(
            $"{bgmClip.name}_Reversed_Speed4_Runtime",
            sourceSamples,
            frameCount,
            channelCount,
            bgmClip.frequency,
            RuntimeAcceleratedSpeed4,
            true);
        runtimeSpeed8ReversedBgmClip = CreateRuntimePlaybackClip(
            $"{bgmClip.name}_Reversed_Speed8_Runtime",
            sourceSamples,
            frameCount,
            channelCount,
            bgmClip.frequency,
            RuntimeAcceleratedSpeed8,
            true);

        if (!HasRuntimePlaybackClips())
        {
            DestroyRuntimePlaybackClips();
            return false;
        }

        return true;
    }

    private static AudioClip CreateRuntimePlaybackClip(
        string clipName,
        float[] sourceSamples,
        int sourceFrameCount,
        int channelCount,
        int frequency,
        int playbackRate,
        bool reversed)
    {
        if (sourceSamples == null || sourceFrameCount <= 0 || channelCount <= 0 || frequency <= 0 || playbackRate <= 0)
        {
            return null;
        }

        var outputFrameCount = Mathf.Max(1, Mathf.CeilToInt(sourceFrameCount / (float)playbackRate));
        var outputSamples = new float[outputFrameCount * channelCount];
        for (var outputFrameIndex = 0; outputFrameIndex < outputFrameCount; outputFrameIndex++)
        {
            var sourceFrameIndex = Mathf.Min(sourceFrameCount - 1, outputFrameIndex * playbackRate);
            if (reversed)
            {
                sourceFrameIndex = sourceFrameCount - 1 - sourceFrameIndex;
            }

            System.Array.Copy(
                sourceSamples,
                sourceFrameIndex * channelCount,
                outputSamples,
                outputFrameIndex * channelCount,
                channelCount);
        }

        var runtimeClip = AudioClip.Create(clipName, outputFrameCount, channelCount, frequency, false);
        runtimeClip.SetData(outputSamples, 0);
        return runtimeClip;
    }

    private void OnDestroy()
    {
        DestroyRuntimePlaybackClips();
    }

    private void DestroyRuntimePlaybackClips()
    {
        DestroyRuntimeClip(ref runtimeReversedBgmClip);
        DestroyRuntimeClip(ref runtimeSpeed4BgmClip);
        DestroyRuntimeClip(ref runtimeSpeed8BgmClip);
        DestroyRuntimeClip(ref runtimeSpeed4ReversedBgmClip);
        DestroyRuntimeClip(ref runtimeSpeed8ReversedBgmClip);
    }

    private static void DestroyRuntimeClip(ref AudioClip clip)
    {
        if (clip != null)
        {
            UnityEngine.Object.Destroy(clip);
            clip = null;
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

    private static float MapAcceleratedPlaybackTime(
        float totalSeconds,
        float sourceClipLength,
        float playbackRate,
        bool reversed,
        float acceleratedClipLength)
    {
        if (sourceClipLength <= Mathf.Epsilon || playbackRate <= 0f || acceleratedClipLength <= Mathf.Epsilon)
        {
            return 0f;
        }

        var sourceLocalSeconds = reversed
            ? MapReversePlaybackTime(totalSeconds, sourceClipLength)
            : MapForwardPlaybackTime(totalSeconds, sourceClipLength);
        var maxPlayableTime = Mathf.Max(0f, acceleratedClipLength - ReverseClipEndEpsilonSeconds);
        return Mathf.Clamp(sourceLocalSeconds / playbackRate, 0f, maxPlayableTime);
    }
}
