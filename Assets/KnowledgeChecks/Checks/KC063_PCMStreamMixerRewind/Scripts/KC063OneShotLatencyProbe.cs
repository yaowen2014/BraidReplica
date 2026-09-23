using System;
using System.Threading;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// KC063 sub-check: how short can the "sample lands in the DSP buffer → heard" path be?
///
///   Space → writes the preloaded cannon_fire PCM straight into the stream callback. No mixing,
///           no event log, no cache lookup, no resampling, no gain: the callback only clears the
///           buffer, copies the clip's next slice, and takes one timestamp.
///   F     → native control: the *same* clip through a resident AudioSource.PlayOneShot, so the
///           two paths can be compared by ear and by the numbers on screen.
///
/// The clip is fully decoded into memory during Awake, so nothing in the measured window touches
/// disk or the decoder. Purpose-built for the latency question; it is deliberately not the
/// production path and makes no attempt at correct gain, panning or resampling.
/// </summary>
[DisallowMultipleComponent]
public sealed class KC063OneShotLatencyProbe : MonoBehaviour
{
    private const int Channels = 2;
    private const int HistoryCapacity = 16;
    /// <summary>A callback gap longer than this counts as "a new delivery burst", not jitter.</summary>
    private const float BurstGapThresholdMs = 20f;
    private const double MetricsWindowSeconds = 2d;

    [Header("Source (decoded into memory during Awake)")]
    [SerializeField] private AudioClip cannonFireClip;
    [Header("Native control")]
    [SerializeField, Tooltip("F key: play the same clip through a resident AudioSource.PlayOneShot.")]
    private bool includeNativeControl = true;
    [Header("Filter-read path")]
    [SerializeField, Tooltip("G key: play the same clip through AudioSource + OnAudioFilterRead (self-mixed DSP path).")]
    private bool includeFilterPath = true;
    [SerializeField, Tooltip("Log every callback. Very verbose: floods the console and costs audio-thread time, so keep it off while measuring.")]
    private bool verboseCallbackLog;

    private AudioSource streamSource;
    private AudioClip streamClip;
    private AudioSource nativeSource;
    private AudioSource filterSource;
    private AudioClip filterSilenceClip;

    private float[] clipFrames; // interleaved stereo, immutable after Awake
    private int clipFrameCount;
    private float clipPeak;
    private bool preloadFailed;
    private string preloadSummary = "(未预载)";

    // ---- filter-read path (G): same clip, driven by the DSP block instead of a stream clip ----
    private float[] filterClipFrames; // resampled to the device rate, interleaved stereo
    private int filterClipFrameCount;
    private bool filterReady;
    private int filterCursor;
    private volatile bool filterPlayRequested;
    private int filterBlockFrames;
    private long filterCallbackCount;
    private long filterDeliveredFrames;
    private long filterCallbackMicroseconds;
    private int filterBlocksWritten;
    private long filterTriggerTicks = -1L;
    private long filterWriteStartTicks = -1L;
    private readonly float[] filterHistory = new float[HistoryCapacity];
    private int filterHistoryCount;
    private int filterHistoryNext;
    private int filterTriggerCount;
    private long filterLastObservedCallbacks;
    private double filterLastChangeSeconds;
    private double filterMaxGapMs;
    private readonly float[] filterGaps = new float[HistoryCapacity];
    private int filterGapCount;
    private int filterGapNext;
    private double filterCallbacksPerSecond;
    private double filterDeliveredFramesPerSecond;
    private double filterGapMedianMs;
    private long filterWindowStartCallbacks;
    private long filterWindowStartDeliveredFrames;
    private double filterWindowStartSeconds;

    // ---- audio thread only ----
    private int cursor;
    private volatile bool playRequested;
    private int lastCallbackFrames;
    private long lastCallbackMicroseconds;
    private long callbackCount;
    private int writeCallbackCount;

    // ---- shared (audio thread writes, main thread reads) ----
    private long triggerTicks = -1L;
    private long writeCallbackStartTicks = -1L;

    // ---- main thread only ----
    private readonly float[] history = new float[HistoryCapacity];
    private int historyCount;
    private int historyNext;
    private int nativeTriggerCount;
    private int pcmTriggerCount;
    private double flashUntilSeconds;
    private int dspBufferLength;
    private int dspBufferCount;
    private int outputSampleRate;
    private long deliveredFrames;
    private long windowStartDeliveredFrames;
    private long windowStartCallbacks;
    private double windowStartSeconds;
    private long lastObservedCallbacks;
    private double lastCallbackChangeSeconds;
    private double maxGapMs;
    private readonly float[] burstPeriods = new float[HistoryCapacity];
    private int burstCount;
    private int burstNext;
    private double deliveredFramesPerSecond;
    private double callbacksPerSecond;
    private double deliveredRatio = 1d;
    private double burstMedianMs;
    private string throttledReason = string.Empty;
    private double listenerCheckSeconds;
    private bool listenerOk;
    private string listenerSummary = "(未检查)";
    private GUIStyle headerStyle;
    private GUIStyle lineStyle;
    private GUIStyle warnStyle;
    
    
    private bool pressSpace = false;

    /// <summary>Builder / REPL entry point.</summary>
    public void Configure(AudioClip clip, bool nativeControl)
    {
        cannonFireClip = clip;
        includeNativeControl = nativeControl;
    }

    public string PreloadSummary => preloadSummary;
    public bool PreloadFailed => preloadFailed;

    private void Awake()
    {
        AudioSettings.GetDSPBufferSize(out dspBufferLength, out dspBufferCount);
        outputSampleRate = AudioSettings.outputSampleRate > 0 ? AudioSettings.outputSampleRate : 48000;
        PreloadClip();
        CreateStreamSource();
        CreateNativeSource();
        CreateFilterSource();
    }

    private void OnDestroy()
    {
        if (streamSource != null)
        {
            streamSource.Stop();
        }
    }

    // ------------------------------------------------------------------ setup

    private void PreloadClip()
    {
        if (cannonFireClip == null)
        {
            preloadFailed = true;
            preloadSummary = "cannonFireClip 未指定";
            return;
        }

        var startedTicks = System.Diagnostics.Stopwatch.GetTimestamp();
        if (cannonFireClip.loadState == AudioDataLoadState.Unloaded)
        {
            cannonFireClip.LoadAudioData();
        }

        if (cannonFireClip.loadState != AudioDataLoadState.Loaded)
        {
            preloadFailed = true;
            preloadSummary = $"{cannonFireClip.name}: loadState={cannonFireClip.loadState}（数据没进内存）";
            return;
        }

        var channels = Mathf.Max(1, cannonFireClip.channels);
        var samples = cannonFireClip.samples;
        var source = new float[samples * channels];
        if (!cannonFireClip.GetData(source, 0))
        {
            preloadFailed = true;
            preloadSummary = $"{cannonFireClip.name}: GetData 失败";
            return;
        }

        clipFrameCount = samples;
        clipFrames = new float[clipFrameCount * Channels];
        var peak = 0f;
        for (var frame = 0; frame < clipFrameCount; frame++)
        {
            var left = source[frame * channels];
            clipFrames[frame * Channels] = left;
            clipFrames[(frame * Channels) + 1] = channels > 1 ? source[(frame * channels) + 1] : left;
            var magnitude = left < 0f ? -left : left;
            if (magnitude > peak)
            {
                peak = magnitude;
            }
        }

        clipPeak = peak;
        var elapsedMs = (System.Diagnostics.Stopwatch.GetTimestamp() - startedTicks) * 1000d /
                        System.Diagnostics.Stopwatch.Frequency;
        preloadSummary =
            $"{cannonFireClip.name}: {clipFrameCount} 帧 / {channels}ch / {cannonFireClip.frequency} Hz → " +
            $"立体声 {clipFrames.Length * 4 / 1024} KiB，峰值 {peak:F3}，GetData {elapsedMs:F1} ms，state={cannonFireClip.loadState}";
    }

    private void CreateStreamSource()
    {
        var streamObject = new GameObject("PCM Stream Source");
        streamObject.transform.SetParent(transform, false);
        streamSource = streamObject.AddComponent<AudioSource>();
        streamSource.playOnAwake = false;
        streamSource.loop = true;
        streamSource.spatialBlend = 0f;
        streamSource.volume = 1f;

        // Created at the clip's own rate: Unity resamples to the device, so the callback itself never
        // touches pitch or resampling.
        var rate = cannonFireClip != null ? Mathf.Max(8000, cannonFireClip.frequency) : outputSampleRate;
        streamClip = AudioClip.Create("KC063_OneShotStream", 2048, Channels, rate, true, OnPcmRead);
        streamSource.clip = streamClip;
        streamSource.Play();
    }

    private void CreateNativeSource()
    {
        if (!includeNativeControl)
        {
            return;
        }

        var nativeObject = new GameObject("Native Control Source");
        nativeObject.transform.SetParent(transform, false);
        nativeSource = nativeObject.AddComponent<AudioSource>();
        nativeSource.playOnAwake = false;
        nativeSource.loop = false;
        nativeSource.spatialBlend = 0f;
        nativeSource.volume = 1f;
    }

    /// <summary>
    /// The measured architecture candidate: one AudioSource playing a silent looping clip, with the
    /// sound generated straight into the DSP block by <see cref="OnAudioFilterRead"/>. No stream clip
    /// means no 400 ms pre-buffer — the only remaining latency is the DSP block plus the device queue.
    /// </summary>
    private void CreateFilterSource()
    {
        if (!includeFilterPath)
        {
            return;
        }

        // The AudioSource has to sit on *this* GameObject: Unity invokes OnAudioFilterRead on the
        // components of the GameObject that owns the AudioSource, so a child object would never call
        // back into this probe.
        filterSource = gameObject.GetComponent<AudioSource>();
        if (filterSource == null)
        {
            filterSource = gameObject.AddComponent<AudioSource>();
        }
        filterSource.playOnAwake = false;
        filterSource.loop = true;
        filterSource.spatialBlend = 0f;
        filterSource.volume = 1f;

        // The source itself must keep producing blocks, so it plays silence; the audio we hear is the
        // block we write in OnAudioFilterRead.
        filterSilenceClip = AudioClip.Create("KC063_FilterSilence", outputSampleRate, Channels, outputSampleRate, false);
        filterSource.clip = filterSilenceClip;
        filterSource.Play();

        if (preloadFailed || clipFrames == null)
        {
            return;
        }

        // Resample once, at load: the callback must stay a pure Array.Copy, and playing 44.1 kHz data
        // through a 48 kHz DSP chain would otherwise pitch the clip.
        var clipRate = cannonFireClip != null ? cannonFireClip.frequency : outputSampleRate;
        if (clipRate == outputSampleRate)
        {
            filterClipFrames = clipFrames;
            filterClipFrameCount = clipFrameCount;
        }
        else
        {
            var ratio = outputSampleRate / (double)clipRate;
            filterClipFrameCount = Mathf.Max(1, (int)Math.Round(clipFrameCount * ratio));
            filterClipFrames = new float[filterClipFrameCount * Channels];
            for (var frame = 0; frame < filterClipFrameCount; frame++)
            {
                var sourceFrame = frame / ratio;
                var firstFrame = Math.Min(clipFrameCount - 1, (int)sourceFrame);
                var secondFrame = Math.Min(clipFrameCount - 1, firstFrame + 1);
                var blend = (float)(sourceFrame - firstFrame);
                for (var channel = 0; channel < Channels; channel++)
                {
                    var first = clipFrames[(firstFrame * Channels) + channel];
                    var second = clipFrames[(secondFrame * Channels) + channel];
                    filterClipFrames[(frame * Channels) + channel] = first + ((second - first) * blend);
                }
            }
        }

        filterReady = true;
    }

    // ------------------------------------------------------------------ audio thread

    /// <summary>
    /// The whole cost of the measured path: one timestamp, one flag test, one Array.Copy (or one
    /// Array.Clear when idle). No diagnostics scanning, no mix, no lookups.
    /// </summary>
    private void OnPcmRead(float[] data)
    {
        var callbackStartTicks = System.Diagnostics.Stopwatch.GetTimestamp();
        callbackCount++;
        var frames = data.Length / Channels;
        Volatile.Write(ref lastCallbackFrames, frames);
        Interlocked.Add(ref deliveredFrames, frames);

        if (preloadFailed || clipFrames == null)
        {
            Array.Clear(data, 0, data.Length);
            Volatile.Write(ref lastCallbackMicroseconds, CallbackMicroseconds(callbackStartTicks));
            return;
        }
        
        if (verboseCallbackLog)
        {
            Debug.Log($"Regular Write Callback: {callbackStartTicks} {frames}");
        }

        if (playRequested)
        {
            playRequested = false;
            cursor = 0;
            writeCallbackCount = 0;
            if (verboseCallbackLog)
            {
                Debug.Log($"First Write Callback After PlayRequest: {callbackStartTicks}");
            }

            Interlocked.Exchange(ref writeCallbackStartTicks, callbackStartTicks);
        }
        
        if (pressSpace)
        {
            if (verboseCallbackLog)
            {
                Debug.Log($"First Write Callback After Press Space: {callbackStartTicks}");
            }

            pressSpace = false;
        }

        if (cursor < clipFrameCount)
        {
            var framesToWrite = Math.Min(frames, clipFrameCount - cursor);
            Array.Copy(clipFrames, cursor * Channels, data, 0, framesToWrite * Channels);
            if (framesToWrite < frames)
            {
                Array.Clear(data, framesToWrite * Channels, (frames - framesToWrite) * Channels);
            }

            cursor += framesToWrite;
            writeCallbackCount++;
        }
        else
        {
            Array.Clear(data, 0, data.Length);
        }

        Volatile.Write(ref lastCallbackMicroseconds, CallbackMicroseconds(callbackStartTicks));
    }

    private static long CallbackMicroseconds(long callbackStartTicks) =>
        (System.Diagnostics.Stopwatch.GetTimestamp() - callbackStartTicks) * 1_000_000L /
        System.Diagnostics.Stopwatch.Frequency;

    /// <summary>
    /// Filter-read path: Unity hands us one DSP block at a time, so the samples we write here go out
    /// with that block instead of waiting for a stream refill. Cost per call: one timestamp, one flag
    /// test, one Array.Copy (or one Array.Clear when idle).
    /// </summary>
    private void OnAudioFilterRead(float[] data, int channels)
    {
        var callbackStartTicks = System.Diagnostics.Stopwatch.GetTimestamp();
        Interlocked.Increment(ref filterCallbackCount);
        var frames = channels > 0 ? data.Length / channels : 0;
        Volatile.Write(ref filterBlockFrames, frames);
        Interlocked.Add(ref filterDeliveredFrames, frames);

        if (!filterReady || filterClipFrames == null)
        {
            Array.Clear(data, 0, data.Length);
            Volatile.Write(ref filterCallbackMicroseconds, CallbackMicroseconds(callbackStartTicks));
            return;
        }

        if (verboseCallbackLog)
        {
            Debug.Log($"Filter Read Callback: {callbackStartTicks} {frames}");
        }

        if (filterPlayRequested)
        {
            filterPlayRequested = false;
            filterCursor = 0;
            filterBlocksWritten = 0;
            Interlocked.Exchange(ref filterWriteStartTicks, callbackStartTicks);
        }

        if (filterCursor < filterClipFrameCount)
        {
            var framesToWrite = Math.Min(frames, filterClipFrameCount - filterCursor);
            if (channels == Channels)
            {
                Array.Copy(filterClipFrames, filterCursor * Channels, data, 0, framesToWrite * Channels);
            }
            else
            {
                // Mono output: average the stereo pair.
                for (var frame = 0; frame < framesToWrite; frame++)
                {
                    data[frame] = (filterClipFrames[(filterCursor + frame) * Channels] +
                                   filterClipFrames[((filterCursor + frame) * Channels) + 1]) * 0.5f;
                }
            }

            if (framesToWrite < frames)
            {
                Array.Clear(data, framesToWrite * channels, (frames - framesToWrite) * channels);
            }

            filterCursor += framesToWrite;
            filterBlocksWritten++;
        }
        else
        {
            Array.Clear(data, 0, data.Length);
        }

        Volatile.Write(ref filterCallbackMicroseconds, CallbackMicroseconds(callbackStartTicks));
    }

    // ------------------------------------------------------------------ main thread

    private void Update()
    {
        var keyboard = Keyboard.current;
        if (keyboard != null)
        {
            if (keyboard.spaceKey.wasPressedThisFrame)
            {
                if (verboseCallbackLog)
                {
                    Debug.Log($"Triggering PCM playback... {System.Diagnostics.Stopwatch.GetTimestamp()}");
                }

                TriggerPcmPlayback();
                pressSpace = true;
            }

            if (includeNativeControl && keyboard.fKey.wasPressedThisFrame)
            {
                TriggerNativePlayback();
            }

            if (includeFilterPath && keyboard.gKey.wasPressedThisFrame)
            {
                TriggerFilterPlayback();
            }

            if (keyboard.rKey.wasPressedThisFrame)
            {
                historyCount = 0;
                historyNext = 0;
                filterHistoryCount = 0;
                filterHistoryNext = 0;
                filterGapCount = 0;
                filterGapNext = 0;
            }
        }

        ConsumeMeasurement();
        SampleCallbackMetrics();
        ConsumeFilterMeasurement();
        SampleFilterMetrics();
        RefreshListenerState();
    }

    /// <summary>
    /// A missing/disabled AudioListener makes the whole scene silent while every source still looks
    /// healthy, so it is checked (and shown) continuously. <c>FindObjectsByType</c> does not report
    /// AudioListener reliably in this project, hence the camera + <c>FindObjectsOfTypeAll</c> pair.
    /// </summary>
    private void RefreshListenerState()
    {
        var now = Time.unscaledTimeAsDouble;
        if (now < listenerCheckSeconds)
        {
            return;
        }

        listenerCheckSeconds = now + 0.5d;
        var camera = Camera.main;
        var listener = camera != null ? camera.GetComponent<AudioListener>() : null;
        if (listener == null)
        {
            var all = Resources.FindObjectsOfTypeAll<AudioListener>();
            for (var index = 0; index < all.Length; index++)
            {
                if (all[index] != null && all[index].gameObject.scene.IsValid())
                {
                    listener = all[index];
                    break;
                }
            }
        }

        listenerOk = listener != null && listener.enabled;
        listenerSummary = listener == null
            ? "场景里没有 AudioListener —— 任何音源都不会出声"
            : $"{(listener.enabled ? "OK" : "AudioListener 被禁用")}（{listener.gameObject.name}, volume {AudioListener.volume:F2}, pause {AudioListener.pause}）";
    }

    /// <summary>
    /// Tracks how Unity services this stream. A plain "callbacks per second" is misleading here
    /// because the callbacks arrive in bursts (measured: one burst every ~400 ms), so the number
    /// aliases with whatever window it is averaged over. What actually bounds the latency is
    /// <see cref="burstMedianMs"/> / <see cref="maxGapMs"/> (how long a written sample waits for the
    /// next pickup) and <see cref="deliveredFramesPerSecond"/> (whether the stream is even fed).
    /// </summary>
    private void SampleCallbackMetrics()
    {
        var nowSeconds = Time.unscaledTimeAsDouble;
        var callbacks = Interlocked.Read(ref callbackCount);
        if (callbacks != lastObservedCallbacks)
        {
            var gapMs = (nowSeconds - lastCallbackChangeSeconds) * 1000d;
            if (lastCallbackChangeSeconds > 0d)
            {
                if (gapMs > maxGapMs)
                {
                    maxGapMs = gapMs;
                }

                if (gapMs >= BurstGapThresholdMs)
                {
                    burstPeriods[burstNext] = (float)gapMs;
                    burstNext = (burstNext + 1) % HistoryCapacity;
                    burstCount = Math.Min(burstCount + 1, HistoryCapacity);
                }
            }

            lastCallbackChangeSeconds = nowSeconds;
            lastObservedCallbacks = callbacks;
        }

        if (windowStartSeconds <= 0d)
        {
            windowStartSeconds = nowSeconds;
            windowStartCallbacks = callbacks;
            windowStartDeliveredFrames = Interlocked.Read(ref deliveredFrames);
            return;
        }

        var elapsedSeconds = nowSeconds - windowStartSeconds;
        if (elapsedSeconds < MetricsWindowSeconds)
        {
            return;
        }

        var delivered = Interlocked.Read(ref deliveredFrames);
        deliveredFramesPerSecond = (delivered - windowStartDeliveredFrames) / elapsedSeconds;
        callbacksPerSecond = (callbacks - windowStartCallbacks) / elapsedSeconds;
        var clipRate = streamClip != null ? streamClip.frequency : outputSampleRate;
        deliveredRatio = clipRate > 0 ? deliveredFramesPerSecond / clipRate : 1d;
        burstMedianMs = MedianBurstPeriodMs();

        throttledReason = string.Empty;
        if (burstMedianMs > 50d)
        {
            throttledReason = $"Unity 每 {burstMedianMs:F0} ms 才来取一次数据 —— 这个等待就是按键延迟的下限";
        }
        else if (deliveredRatio < 0.95d)
        {
            throttledReason = $"交付帧率只有 clip 采样率的 {deliveredRatio * 100d:F0}% —— 流被喂不饱";
        }

        windowStartSeconds = nowSeconds;
        windowStartCallbacks = callbacks;
        windowStartDeliveredFrames = delivered;
        maxGapMs = 0d;
    }

    private double MedianBurstPeriodMs()
    {
        if (burstCount == 0)
        {
            return 0d;
        }

        var values = new float[burstCount];
        var start = burstCount < HistoryCapacity ? 0 : burstNext;
        for (var index = 0; index < burstCount; index++)
        {
            values[index] = burstPeriods[(start + index) % HistoryCapacity];
        }

        Array.Sort(values);
        return values[(values.Length - 1) / 2];
    }

    public void TriggerPcmPlayback()
    {
        Interlocked.Exchange(ref writeCallbackStartTicks, -1L);
        Interlocked.Exchange(ref triggerTicks, System.Diagnostics.Stopwatch.GetTimestamp());
        playRequested = true;
        pcmTriggerCount++;
        flashUntilSeconds = Time.unscaledTimeAsDouble + 0.08d;
    }

    private void TriggerNativePlayback()
    {
        if (nativeSource == null || cannonFireClip == null)
        {
            return;
        }

        nativeSource.PlayOneShot(cannonFireClip);
        nativeTriggerCount++;
        flashUntilSeconds = Time.unscaledTimeAsDouble + 0.08d;
    }

    private void ConsumeMeasurement()
    {
        var writeStart = Interlocked.Read(ref writeCallbackStartTicks);
        if (writeStart <= 0L)
        {
            return;
        }

        var trigger = Interlocked.Read(ref triggerTicks);
        Interlocked.Exchange(ref writeCallbackStartTicks, -1L);
        if (trigger <= 0L)
        {
            return;
        }

        history[historyNext] = (float)((writeStart - trigger) * 1000d / System.Diagnostics.Stopwatch.Frequency);
        historyNext = (historyNext + 1) % HistoryCapacity;
        historyCount = Math.Min(historyCount + 1, HistoryCapacity);
    }

    /// <summary>G: start the clip on the filter-read path (writes into the next DSP block).</summary>
    public void TriggerFilterPlayback()
    {
        if (!filterReady)
        {
            return;
        }

        Interlocked.Exchange(ref filterWriteStartTicks, -1L);
        Interlocked.Exchange(ref filterTriggerTicks, System.Diagnostics.Stopwatch.GetTimestamp());
        filterPlayRequested = true;
        filterTriggerCount++;
        flashUntilSeconds = Time.unscaledTimeAsDouble + 0.08d;
    }

    private void ConsumeFilterMeasurement()
    {
        var writeStart = Interlocked.Read(ref filterWriteStartTicks);
        if (writeStart <= 0L)
        {
            return;
        }

        var trigger = Interlocked.Read(ref filterTriggerTicks);
        Interlocked.Exchange(ref filterWriteStartTicks, -1L);
        if (trigger <= 0L)
        {
            return;
        }

        filterHistory[filterHistoryNext] =
            (float)((writeStart - trigger) * 1000d / System.Diagnostics.Stopwatch.Frequency);
        filterHistoryNext = (filterHistoryNext + 1) % HistoryCapacity;
        filterHistoryCount = Math.Min(filterHistoryCount + 1, HistoryCapacity);
    }

    /// <summary>
    /// Block cadence of the filter-read path. Unlike the stream clip this should be a steady one block
    /// per DSP period (~5 ms), with no 400 ms refill bursts, so the same readouts make the contrast
    /// visible side by side.
    /// </summary>
    private void SampleFilterMetrics()
    {
        if (!filterReady)
        {
            return;
        }

        var nowSeconds = Time.unscaledTimeAsDouble;
        var callbacks = Interlocked.Read(ref filterCallbackCount);
        if (callbacks != filterLastObservedCallbacks)
        {
            var gapMs = (nowSeconds - filterLastChangeSeconds) * 1000d;
            if (filterLastChangeSeconds > 0d)
            {
                if (gapMs > filterMaxGapMs)
                {
                    filterMaxGapMs = gapMs;
                }

                filterGaps[filterGapNext] = (float)gapMs;
                filterGapNext = (filterGapNext + 1) % HistoryCapacity;
                filterGapCount = Math.Min(filterGapCount + 1, HistoryCapacity);
            }

            filterLastChangeSeconds = nowSeconds;
            filterLastObservedCallbacks = callbacks;
        }

        if (filterWindowStartSeconds <= 0d)
        {
            filterWindowStartSeconds = nowSeconds;
            filterWindowStartCallbacks = callbacks;
            filterWindowStartDeliveredFrames = Interlocked.Read(ref filterDeliveredFrames);
            return;
        }

        var elapsedSeconds = nowSeconds - filterWindowStartSeconds;
        if (elapsedSeconds < MetricsWindowSeconds)
        {
            return;
        }

        var delivered = Interlocked.Read(ref filterDeliveredFrames);
        filterCallbacksPerSecond = (callbacks - filterWindowStartCallbacks) / elapsedSeconds;
        filterDeliveredFramesPerSecond = (delivered - filterWindowStartDeliveredFrames) / elapsedSeconds;
        filterGapMedianMs = MedianFilterGapMs();
        filterWindowStartSeconds = nowSeconds;
        filterWindowStartCallbacks = callbacks;
        filterWindowStartDeliveredFrames = delivered;
        filterMaxGapMs = 0d;
    }

    private double MedianFilterGapMs()
    {
        if (filterGapCount == 0)
        {
            return 0d;
        }

        var values = new float[filterGapCount];
        var start = filterGapCount < HistoryCapacity ? 0 : filterGapNext;
        for (var index = 0; index < filterGapCount; index++)
        {
            values[index] = filterGaps[(start + index) % HistoryCapacity];
        }

        Array.Sort(values);
        return values[(values.Length - 1) / 2];
    }

    private float FilterHistoryAt(int index)
    {
        var start = filterHistoryCount < HistoryCapacity ? 0 : filterHistoryNext;
        return filterHistory[(start + index) % HistoryCapacity];
    }

    private string SummarizeFilter()
    {
        if (filterHistoryCount == 0)
        {
            return "G 统计： 无样本";
        }

        var values = new float[filterHistoryCount];
        for (var index = 0; index < filterHistoryCount; index++)
        {
            values[index] = FilterHistoryAt(index);
        }

        Array.Sort(values);
        return $"G 统计（最近 {filterHistoryCount} 次）： min {values[0]:F2} / median {values[(values.Length - 1) / 2]:F2} / max {values[values.Length - 1]:F2} ms";
    }

    // ------------------------------------------------------------------ display

    private void OnGUI()
    {
        EnsureStyles();
        var width = Mathf.Min(Screen.width - 24, 760);
        var throttled = throttledReason.Length > 0;
        var area = new Rect(12f, 12f, width, throttled ? 334f : 312f);
        var previousColor = GUI.color;
        GUI.color = new Color(0.96f, 0.95f, 0.9f, 0.94f);
        GUI.DrawTexture(area, Texture2D.whiteTexture);
        GUI.color = previousColor;

        var y = area.y + 8f;
        GUI.Label(new Rect(area.x + 12f, y, width - 24f, 24f), "KC063 单发音效最短延迟（空格 = 流式 PCM，F = 原生，G = OnAudioFilterRead，R = 清空统计）", headerStyle);
        y += 24f;

        var deviceMs = dspBufferLength * dspBufferCount * 1000d / Mathf.Max(1, outputSampleRate);
        GUI.Label(
            new Rect(area.x + 12f, y, width - 24f, 20f),
            $"DSP buffer: {dspBufferLength} × {dspBufferCount} = {deviceMs:F1} ms @ {outputSampleRate} Hz    " +
            $"实测块: {Volatile.Read(ref lastCallbackFrames)} 帧    回调共 {Interlocked.Read(ref callbackCount)} 次    " +
            $"回调内耗时 {Interlocked.Read(ref lastCallbackMicroseconds)} µs",
            lineStyle);
        y += 20f;

        var clipRate = streamClip != null ? streamClip.frequency : outputSampleRate;
        GUI.Label(
            new Rect(area.x + 12f, y, width - 24f, 20f),
            $"取货节奏: 每波间隔 median {burstMedianMs:F0} ms / 最长空档 {maxGapMs:F0} ms    " +
            $"交付 {deliveredFramesPerSecond:F0} 帧/秒 = clip({clipRate}) 的 {deliveredRatio * 100d:F0}%    " +
            $"平均 {callbacksPerSecond:F1} 次/秒（2 s 窗口）",
            lineStyle);
        y += 20f;

        if (throttled)
        {
            GUI.Label(new Rect(area.x + 12f, y, width - 24f, 20f), "⚠ " + throttledReason, warnStyle);
            y += 22f;
        }

        GUI.Label(
            new Rect(area.x + 12f, y, width - 24f, 20f),
            (preloadFailed ? "预载失败： " : "预载： ") + preloadSummary,
            preloadFailed ? warnStyle : lineStyle);
        y += 22f;

        var last = historyCount > 0 ? HistoryAt(historyCount - 1) : -1f;
        GUI.Label(
            new Rect(area.x + 12f, y, width - 24f, 20f),
            last < 0f
                ? $"按键 → 写入回调： （已触发 {pcmTriggerCount} 次，还没有样本，按空格）"
                : $"按键 → 写入回调： {last:F2} ms    本次写完用了 {Volatile.Read(ref writeCallbackCount)} 个回调    " +
                  $"进程内合计 ≈ {last + deviceMs:F1} ms（含设备缓冲估算）",
            lineStyle);
        y += 22f;

        GUI.Label(
            new Rect(area.x + 12f, y, width - 24f, 20f),
            (listenerOk ? "听者： " : "⚠ 听者： ") + listenerSummary,
            listenerOk ? lineStyle : warnStyle);
        y += 22f;

        GUI.Label(new Rect(area.x + 12f, y, width - 24f, 20f), Summarize(), lineStyle);
        y += 22f;

        GUI.Label(
            new Rect(area.x + 12f, y, width - 24f, 20f),
            includeNativeControl
                ? $"原生对照：F 已触发 {nativeTriggerCount} 次（同一个常驻 clip，同一声卡）"
                : "原生对照：未启用",
            lineStyle);
        y += 22f;

        // ---- filter-read path (G) ----
        if (includeFilterPath)
        {
            var filterLast = filterHistoryCount > 0 ? FilterHistoryAt(filterHistoryCount - 1) : -1f;
            GUI.Label(
                new Rect(area.x + 12f, y, width - 24f, 20f),
                filterReady
                    ? $"G（OnAudioFilterRead）：块 {Volatile.Read(ref filterBlockFrames)} 帧  " +
                      $"调用 {filterCallbacksPerSecond:F1}/s  块间隔 median {filterGapMedianMs:F1} / max {filterMaxGapMs:F1} ms  " +
                      $"交付 {filterDeliveredFramesPerSecond:F0} 帧/秒"
                    : "G（OnAudioFilterRead）：未就绪",
                lineStyle);
            y += 20f;

            GUI.Label(
                new Rect(area.x + 12f, y, width - 24f, 20f),
                filterLast < 0f
                    ? $"按键 → 写入 DSP 块（G）： （已触发 {filterTriggerCount} 次，还没有样本，按 G）"
                    : $"按键 → 写入 DSP 块（G）： {filterLast:F2} ms    本次写完用了 {Volatile.Read(ref filterBlocksWritten)} 个块    " +
                      $"{SummarizeFilter()}",
                lineStyle);
        }

        if (Time.unscaledTimeAsDouble < flashUntilSeconds)
        {
            GUI.color = new Color(1f, 0.85f, 0.2f, 0.85f);
            GUI.DrawTexture(new Rect((Screen.width - 240f) * 0.5f, 12f, 240f, 10f), Texture2D.whiteTexture);
            GUI.color = previousColor;
        }
    }

    private float HistoryAt(int index)
    {
        var start = historyCount < HistoryCapacity ? 0 : historyNext;
        return history[(start + index) % HistoryCapacity];
    }

    private string Summarize()
    {
        if (historyCount == 0)
        {
            return "统计： 无样本";
        }

        var values = new float[historyCount];
        for (var index = 0; index < historyCount; index++)
        {
            values[index] = HistoryAt(index);
        }

        Array.Sort(values);
        return $"统计（最近 {historyCount} 次）： min {values[0]:F2} / median {values[(values.Length - 1) / 2]:F2} / max {values[values.Length - 1]:F2} ms";
    }

    private void EnsureStyles()
    {
        if (headerStyle != null)
        {
            return;
        }

        headerStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 15,
            fontStyle = FontStyle.Bold,
            normal = { textColor = new Color(0.05f, 0.05f, 0.05f) }
        };
        lineStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 14,
            normal = { textColor = new Color(0.05f, 0.05f, 0.05f) }
        };
        warnStyle = new GUIStyle(lineStyle)
        {
            normal = { textColor = new Color(0.6f, 0.1f, 0.05f) }
        };
    }
}
