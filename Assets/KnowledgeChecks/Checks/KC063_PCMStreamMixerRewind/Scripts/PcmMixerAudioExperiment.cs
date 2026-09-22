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

    private sealed class StreamRuntime
    {
        public PcmMixerClipEntry Entry;
        public ulong SourceId;
        public long StartTimelineSample;
        public OggPcmStreamInfo Info;
        public bool IsReady;
        public string Error;
        public readonly Dictionary<int, PcmCacheBlock> Blocks = new();
        public readonly HashSet<int> PendingBlocks = new();
        public int DecodeRequests, DuplicateRequests, CompletedDecodes;
        public long DecodeTicks;
    }

    private readonly struct InfoResult
    {
        public InfoResult(StreamRuntime runtime, OggPcmStreamInfo info, Exception error) { Runtime = runtime; Info = info; Error = error; }
        public StreamRuntime Runtime { get; }
        public OggPcmStreamInfo Info { get; }
        public Exception Error { get; }
    }

    private readonly struct BlockResult
    {
        public BlockResult(StreamRuntime runtime, int blockIndex, PcmCacheBlock block, long ticks, Exception error) { Runtime = runtime; BlockIndex = blockIndex; Block = block; Ticks = ticks; Error = error; }
        public StreamRuntime Runtime { get; }
        public int BlockIndex { get; }
        public PcmCacheBlock Block { get; }
        public long Ticks { get; }
        public Exception Error { get; }
    }

    [SerializeField] private PcmStreamMixerRewindController mixer;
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

    private readonly List<string> loadMessages = new();
    private readonly List<StreamRuntime> streams = new();
    private readonly ConcurrentQueue<InfoResult> completedInfo = new();
    private readonly ConcurrentQueue<BlockResult> completedBlocks = new();
    /// <summary>
    /// Event log, voice bindings and drift controller: the production scheduler
    /// (see <see cref="PcmVoiceScheduler"/>). This script only decides *which* events exist.
    /// Created in <c>Awake</c> so the panel's tuning fields feed it.
    /// </summary>
    private PcmVoiceScheduler scheduler;
    private int outputRate, cacheBlockFrames, prefetchMarginFrames;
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
    public int LoadedClipCount => streams.Count(stream => stream.IsReady);
    public int FailedClipCount => streams.Count(stream => !string.IsNullOrEmpty(stream.Error));
    public string LoadSummary => loadMessages.Count == 0 ? "Waiting for stream metadata." : string.Join("\n", loadMessages);
    public int CachedBlockCount => streams.Sum(stream => stream.Blocks.Count);
    // One current block plus one direction-prefetch block are the minimum viable ring window.
    public int MaxResidentBlockCount => Mathf.Max(2, Mathf.FloorToInt(cacheWindowSeconds / blockSeconds));
    public double CachedPcmMiB => streams.Sum(stream => stream.Blocks.Values.Sum(block => block.Samples.LongLength * sizeof(float))) / (1024d * 1024d);
    public long CacheHits => cacheHits;
    public long CacheMisses => cacheMisses;
    public int DecodeRequestCount => streams.Sum(stream => stream.DecodeRequests);
    public int DuplicateRequestCount => streams.Sum(stream => stream.DuplicateRequests);
    public double AverageDecodeMilliseconds
    {
        get { var completed = streams.Sum(stream => stream.CompletedDecodes); return completed == 0 ? 0d : streams.Sum(stream => stream.DecodeTicks) * 1000d / System.Diagnostics.Stopwatch.Frequency / completed; }
    }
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
    public bool IsBgmReady => streams.Any(stream => stream.IsReady && string.IsNullOrEmpty(stream.Error));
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
    public string CacheRanges => string.Join(" | ", streams.Where(stream => stream.IsReady).Select(stream => $"{DisplayName(stream)}: {string.Join(", ", stream.Blocks.Values.OrderBy(block => block.BlockIndex).Select(block => $"{block.StartFrame / (double)outputRate:F1}-{block.EndFrameExclusive / (double)outputRate:F1}s"))}"));

    public void Configure(PcmStreamMixerRewindController outputMixer)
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

    private void OnDestroy() => streams.Clear();

    private void Update()
    {
        DrainCompletedWork();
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
        PublishCacheSnapshot();
        if (streams.Count > 0) ScheduleForPlaybackCursor();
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

        for (var index = 0; index < streams.Count; index++)
        {
            var stream = streams[index];
            // Wait for the first cached block too, otherwise the voice spends its opening
            // frames reading an empty cache and the BGM starts with a silent gap.
            if (!stream.IsReady || !string.IsNullOrEmpty(stream.Error) || stream.Info.OutputFrameCount <= 0 || stream.Blocks.Count == 0)
            {
                continue;
            }

            scheduler.RegisterBgm(new SoundEntity(
                SoundEntityTimeline.BgmEntityId,
                SoundEntityKind.Bgm,
                stream.SourceId,
                Math.Max(0L, stream.StartTimelineSample),
                stream.Info.OutputFrameCount,
                stream.Info.Channels,
                true,
                stream.Entry.gain));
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

    private void PublishCacheSnapshot()
    {
        var blocks = new List<PcmCacheBlock>();
        for (var index = 0; index < streams.Count; index++)
        {
            foreach (var block in streams[index].Blocks.Values)
            {
                blocks.Add(block);
            }
        }

        if (cannonBlock != null)
        {
            blocks.Add(cannonBlock);
        }

        mixer.SetCacheSnapshot(new PcmCacheSnapshot(blocks.ToArray()));
        cacheMisses = mixer.MissingCachedFrames;
        cacheHits = mixer.CachedSourceFrames;
    }

    private void BeginStreams()
    {
        mixer ??= FindFirstObjectByType<PcmStreamMixerRewindController>();
        if (mixer == null) { Debug.LogError("[KC063] PCM Audio Experiment has no PCM Stream Mixer.", this); return; }
        streams.Clear(); loadMessages.Clear();
        outputRate = mixer.SampleRate;
        cacheBlockFrames = Mathf.Max(1, Mathf.RoundToInt(blockSeconds * outputRate));
        prefetchMarginFrames = Mathf.Max(1, Mathf.RoundToInt(prefetchMarginSeconds * outputRate));
        cacheHits = cacheMisses = 0;
        cannonBlock = null;
        cannonFrameCount = 0L;
        cannonChannels = 0;
        cannonLoadRequested = false;
        cannonError = null;
        firedCannonCount = 0;
        EnsureScheduler();
        scheduler.EventLogRetentionSeconds = eventLogRetentionSeconds;
        scheduler.Reset();
        gridEventIndex = 1L;
        transport.Reset();
        wasRewinding = false;
        for (var index = 0; index < ConfiguredClipCount; index++)
        {
            var entry = clips[index];
            if (entry == null || !entry.enabled) continue;
            if (string.IsNullOrWhiteSpace(entry.streamingAssetsRelativePath)) { loadMessages.Add($"[{index}] Missing StreamingAssets OGG path."); continue; }
            var runtime = new StreamRuntime { Entry = entry, SourceId = (ulong)(index + 1), StartTimelineSample = Math.Max(0L, (long)Math.Round(entry.startTimeSeconds * outputRate)) };
            streams.Add(runtime);
            StartInfoRead(runtime);
        }
        // Clear anything left over from a previous run before the new voice ids start.
        mixer.TryEnqueueVoiceCommand(new PcmVoiceCommand(PcmVoiceCommandKind.StopAll, 0UL));
        mixer.SetCacheSnapshot(PcmCacheSnapshot.Empty);
    }

    private void StartInfoRead(StreamRuntime runtime)
    {
        var path = SourcePath(runtime);
        Task.Run(() => { try { completedInfo.Enqueue(new InfoResult(runtime, OggPcmChunkDecoder.ReadInfo(path, outputRate), null)); } catch (Exception exception) { completedInfo.Enqueue(new InfoResult(runtime, default, exception)); } });
    }

    private void DrainCompletedWork()
    {
        while (completedInfo.TryDequeue(out var result))
        {
            if (!streams.Contains(result.Runtime)) continue;
            if (result.Error != null) { result.Runtime.Error = result.Error.Message; loadMessages.Add($"{DisplayName(result.Runtime)}: metadata failed — {result.Error.Message}"); continue; }
            result.Runtime.Info = result.Info;
            result.Runtime.IsReady = result.Info.OutputFrameCount > 0;
            if (!result.Runtime.IsReady) result.Runtime.Error = "OGG has no decoded PCM frames.";
            else { loadMessages.Add($"{DisplayName(result.Runtime)}: {result.Info.SourceSampleRate} Hz/{result.Info.Channels} ch, {result.Info.OutputFrameCount / (double)outputRate:F2}s."); }
        }
        while (completedBlocks.TryDequeue(out var result))
        {
            if (!streams.Contains(result.Runtime)) continue;
            result.Runtime.PendingBlocks.Remove(result.BlockIndex);
            if (result.Error != null) { result.Runtime.Error = result.Error.Message; loadMessages.Add($"{DisplayName(result.Runtime)}: block {result.BlockIndex} failed — {result.Error.Message}"); continue; }
            result.Runtime.DecodeTicks += result.Ticks; result.Runtime.CompletedDecodes++;
            result.Runtime.Blocks[result.BlockIndex] = result.Block;
        }
    }

    /// <summary>
    /// Prefetch follows the voices that are actually reading, not the timeline. A voice plays
    /// at <c>rate × transportRate</c>, so the look-ahead window is scaled by the transport
    /// speed: the 5 second margin is 5 seconds of audio but only 0.625 s of wall clock at 8×.
    /// </summary>
    private void ScheduleForPlaybackCursor()
    {
        var transportRate = mixer.TransportRate;
        var direction = transportRate < 0d ? -1 : 1;
        var marginFrames = (long)Math.Round(prefetchMarginFrames * Math.Max(1d, Math.Abs(transportRate)));
        for (var index = 0; index < streams.Count; index++)
        {
            var stream = streams[index];
            if (!stream.IsReady || !string.IsNullOrEmpty(stream.Error)) continue;
            var frameCount = stream.Info.OutputFrameCount;
            if (frameCount <= 0L) continue;
            var sourceFrame = ResolveStreamPlayheadFrame(stream, frameCount);
            if (sourceFrame < 0L || sourceFrame >= frameCount) continue;
            var currentBlock = (int)(sourceFrame / cacheBlockFrames);
            var blockCount = Mathf.Max(1, Mathf.CeilToInt(frameCount / (float)cacheBlockFrames));
            var adjacentBlock = direction > 0 ? currentBlock + 1 : currentBlock - 1;
            adjacentBlock = stream.Entry.loop ? PositiveModulo(adjacentBlock, blockCount) : Mathf.Clamp(adjacentBlock, 0, blockCount - 1);
            RequestBlock(stream, currentBlock, currentBlock);
            var distance = direction > 0
                ? (currentBlock + 1L) * cacheBlockFrames - sourceFrame
                : sourceFrame - currentBlock * (long)cacheBlockFrames;
            if (distance <= marginFrames || !stream.Blocks.ContainsKey(adjacentBlock)) RequestBlock(stream, adjacentBlock, currentBlock);
        }
    }

    /// <summary>The read position of a source, taken from a live voice whenever one exists.</summary>
    private long ResolveStreamPlayheadFrame(StreamRuntime stream, long frameCount)
    {
        if (scheduler.TryGetSourcePlayhead(stream.SourceId, out var playhead))
        {
            return WrapSourceFrame((long)Math.Floor(playhead), frameCount, stream.Entry.loop);
        }

        var localFrame = mixer.PublishedTimelineSample - stream.StartTimelineSample;
        return localFrame < 0L ? -1L : WrapSourceFrame(localFrame, frameCount, stream.Entry.loop);
    }

    private static long WrapSourceFrame(long frame, long frameCount, bool loop)
    {
        if (loop) return PositiveModulo(frame, frameCount);
        return frame < 0L || frame >= frameCount ? -1L : frame;
    }

    private void RequestBlock(StreamRuntime stream, int blockIndex, int currentBlock)
    {
        if (stream.Blocks.ContainsKey(blockIndex)) return;
        if (stream.PendingBlocks.Contains(blockIndex)) { stream.DuplicateRequests++; return; }
        if (stream.Blocks.Count >= MaxResidentBlockCount)
        {
            var victim = stream.Blocks.Keys.Where(index => index != currentBlock).OrderByDescending(index => Math.Abs(index - currentBlock)).FirstOrDefault();
            if (victim == currentBlock && stream.Blocks.Count > 1) return;
            stream.Blocks.Remove(victim);
        }
        stream.PendingBlocks.Add(blockIndex); stream.DecodeRequests++;
        var path = SourcePath(stream); var startFrame = blockIndex * (long)cacheBlockFrames;
        Task.Run(() =>
        {
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            try { var block = OggPcmChunkDecoder.DecodeBlock(path, stream.SourceId, blockIndex, startFrame, cacheBlockFrames, outputRate); stopwatch.Stop(); completedBlocks.Enqueue(new BlockResult(stream, blockIndex, block, stopwatch.ElapsedTicks, null)); }
            catch (Exception exception) { stopwatch.Stop(); completedBlocks.Enqueue(new BlockResult(stream, blockIndex, null, stopwatch.ElapsedTicks, exception)); }
        });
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
        mixer.SetDiagnosticSourceId(CannonSourceId);
        cannonFireClip.UnloadAudioData();
        loadMessages.Add($"Cannon fire: {cannonFrameCount / (double)outputRate:F3}s static PCM.");
    }

    private string SourcePath(StreamRuntime runtime) => Path.Combine(Application.streamingAssetsPath, runtime.Entry.streamingAssetsRelativePath.Replace('/', Path.DirectorySeparatorChar));
    private static string DisplayName(StreamRuntime runtime) => string.IsNullOrWhiteSpace(runtime.Entry.displayName) ? runtime.Entry.streamingAssetsRelativePath : runtime.Entry.displayName;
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
