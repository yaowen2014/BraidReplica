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

[DisallowMultipleComponent]
public sealed class PcmMixerAudioExperiment : MonoBehaviour
{
    private const ulong CannonSourceId = 0xC0000001UL;
    /// <summary>Offsets on-demand shot ids away from the deterministic grid ids (which encode their start sample).</summary>
    private const ulong OnDemandCannonIdBase = 0x40000000UL;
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
    [SerializeField, Min(0.05f), Tooltip("Timeline interval between deterministic cannon SoundEntities. Overlapping sounds are mixed normally.")]
    private float cannonSpawnIntervalSeconds = 3f;
    [SerializeField, Min(0f), Tooltip("How far ahead of the published timeline cannon entities are announced. The audio cursor can lead the main thread by a second or more while a scene loads, so the publication window must stay wider than that lead.")]
    private float cannonPublicationMarginSeconds = 5f;
    [SerializeField, Tooltip("Keep firing the deterministic cannon grid on CannonSpawnIntervalSeconds. Off by default: cannon shots are fired on demand with Space.")]
    private bool useDeterministicCannonGrid;
    [SerializeField, Min(0.02f), Tooltip("How far ahead of the audio cursor an on-demand shot is placed. Must exceed one DSP block or the shot head can be skipped.")]
    private float onDemandLeadSeconds = 0.1f;
    [SerializeField, Min(16), Tooltip("Upper bound on retained on-demand shots so rewind can still replay them.")]
    private int maxRetainedCannonEvents = 256;

    private readonly List<string> loadMessages = new();
    private readonly List<StreamRuntime> streams = new();
    private readonly ConcurrentQueue<InfoResult> completedInfo = new();
    private readonly ConcurrentQueue<BlockResult> completedBlocks = new();
    private int outputRate, cacheBlockFrames, prefetchMarginFrames;
    private long cacheHits, cacheMisses;
    private PcmCacheBlock cannonBlock;
    private long cannonFrameCount;
    private int cannonChannels;
    private bool cannonLoadRequested;
    private string cannonError;
    private SoundEntity[] publishedEntities = Array.Empty<SoundEntity>();
    private readonly List<SoundEntity> onDemandCannons = new();
    private readonly List<ulong> pendingCannonShotIds = new();
    private int firedCannonCount;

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
    public int SoundEntityCount => publishedEntities.Length;
    public int ActiveCannonEntityCount => publishedEntities.Count(entity => entity.Kind == SoundEntityKind.CannonFire);
    public string LastCannonEntityId => publishedEntities.Where(entity => entity.Kind == SoundEntityKind.CannonFire).Select(entity => entity.Id.ToString()).LastOrDefault() ?? "None";
    public bool IsBgmEnabled => clips != null && clips.Any(entry => entry != null && entry.enabled);
    public bool IsBgmReady => streams.Any(stream => stream.IsReady && string.IsNullOrEmpty(stream.Error));
    public double BgmTimelinePositionSeconds => outputRate <= 0 ? 0d : mixer != null ? mixer.PublishedTimelineSample / (double)outputRate : 0d;
    public double CannonPcmMiB => cannonBlock == null ? 0d : cannonBlock.Samples.LongLength * sizeof(float) / (1024d * 1024d);
    public string CannonLoadError => cannonError;
    public float CannonSpawnIntervalSeconds => Mathf.Max(0.05f, cannonSpawnIntervalSeconds);
    public bool UseDeterministicCannonGrid => useDeterministicCannonGrid;
    public float OnDemandLeadSeconds => Mathf.Max(0.02f, onDemandLeadSeconds);
    public int FiredCannonCount => firedCannonCount;
    public int RetainedCannonEventCount => onDemandCannons.Count;
    public int CannonFrameCount => (int)Math.Min(int.MaxValue, cannonFrameCount);
    public int CannonChannels => cannonChannels;
    public string CacheRanges => string.Join(" | ", streams.Where(stream => stream.IsReady).Select(stream => $"{DisplayName(stream)}: {string.Join(", ", stream.Blocks.Values.OrderBy(block => block.BlockIndex).Select(block => $"{block.StartFrame / (double)outputRate:F1}-{block.EndFrameExclusive / (double)outputRate:F1}s"))}"));

    public void Configure(PcmStreamMixerRewindController outputMixer) => mixer = outputMixer;
    public void ConfigureCannonFireClip(AudioClip clip) => cannonFireClip = clip;
    public void SetClips(PcmMixerClipEntry[] entries)
    {
        clips = entries ?? Array.Empty<PcmMixerClipEntry>();
        if (Application.isPlaying) BeginStreams();
    }
    private void Start()
    {
        BeginStreams();
        KC063CannonWaveformDisplay.EnsureRuntimeDisplay(this, mixer);
    }
    private void OnDestroy() => streams.Clear();

    private void Update()
    {
        DrainCompletedWork();
        if (mixer == null) return;
        TryLoadCannonPcm();
        HandleOnDemandCannonInput();
        if (streams.Count > 0) ScheduleForPlaybackCursor();
        PublishSoundEntitiesAndCache();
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
    /// Fires one cannon shot on the timeline. The shot is placed a fixed lead ahead of the
    /// audio cursor because a one-shot can only reach audio that has not been rendered yet,
    /// and it must be published before the cursor arrives at its onset.
    /// </summary>
    public void FireCannon()
    {
        if (mixer == null || cannonBlock == null || cannonFrameCount <= 0L || cannonChannels <= 0 || outputRate <= 0)
        {
            return;
        }

        // Reverse playback would need a mirrored placement rule; keep Space inert while rewinding.
        if (mixer.IsRenderingReverse)
        {
            return;
        }

        // The start sample is assigned at publish time, not here: reading the cursor and then
        // publishing a frame later would place the event behind audio the cursor already
        // rendered whenever a main-thread frame is longer than the lead.
        pendingCannonShotIds.Add(SoundEntityTimeline.CannonEntityIdBase + OnDemandCannonIdBase + (ulong)firedCannonCount);
        firedCannonCount++;
        PublishSoundEntitiesAndCache();
    }

    private long OnDemandLeadSamples()
    {
        return Math.Max(1L, (long)Math.Round(Mathf.Max(0.02f, onDemandLeadSeconds) * outputRate));
    }

    private void MaterializePendingCannonShots()
    {
        if (pendingCannonShotIds.Count == 0 || mixer == null)
        {
            return;
        }

        var startSample = Math.Max(0L, mixer.AudioCursorSample + OnDemandLeadSamples());
        for (var index = 0; index < pendingCannonShotIds.Count; index++)
        {
            onDemandCannons.Add(new SoundEntity(
                pendingCannonShotIds[index],
                SoundEntityKind.CannonFire,
                CannonSourceId,
                startSample,
                cannonFrameCount,
                cannonChannels,
                false,
                cannonFireGain));
        }

        pendingCannonShotIds.Clear();

        var retainedLimit = Mathf.Max(16, maxRetainedCannonEvents);
        while (onDemandCannons.Count > retainedLimit)
        {
            onDemandCannons.RemoveAt(0);
        }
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
        publishedEntities = Array.Empty<SoundEntity>();
        for (var index = 0; index < ConfiguredClipCount; index++)
        {
            var entry = clips[index];
            if (entry == null || !entry.enabled) continue;
            if (string.IsNullOrWhiteSpace(entry.streamingAssetsRelativePath)) { loadMessages.Add($"[{index}] Missing StreamingAssets OGG path."); continue; }
            var runtime = new StreamRuntime { Entry = entry, SourceId = (ulong)(index + 1), StartTimelineSample = Math.Max(0L, (long)Math.Round(entry.startTimeSeconds * outputRate)) };
            streams.Add(runtime);
            StartInfoRead(runtime);
        }
        mixer.SetTimelineEvents(Array.Empty<PcmStreamEvent>());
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

    private void ScheduleForPlaybackCursor()
    {
        var direction = mixer.RenderDirection;
        foreach (var stream in streams)
        {
            if (!stream.IsReady || !string.IsNullOrEmpty(stream.Error)) continue;
            var localFrame = mixer.PublishedTimelineSample - stream.StartTimelineSample;
            if (localFrame < 0) continue;
            var sourceFrame = stream.Entry.loop ? PositiveModulo(localFrame, stream.Info.OutputFrameCount) : localFrame;
            if (sourceFrame < 0 || sourceFrame >= stream.Info.OutputFrameCount) continue;
            var currentBlock = (int)(sourceFrame / cacheBlockFrames);
            var blockCount = Mathf.CeilToInt(stream.Info.OutputFrameCount / (float)cacheBlockFrames);
            var adjacentBlock = currentBlock + (int)direction;
            adjacentBlock = stream.Entry.loop ? PositiveModulo(adjacentBlock, blockCount) : Mathf.Clamp(adjacentBlock, 0, blockCount - 1);
            RequestBlock(stream, currentBlock, currentBlock);
            var distance = direction == PcmPlaybackDirection.Forward ? (currentBlock + 1L) * cacheBlockFrames - sourceFrame : sourceFrame - currentBlock * (long)cacheBlockFrames;
            if (distance <= prefetchMarginFrames || !stream.Blocks.ContainsKey(adjacentBlock)) RequestBlock(stream, adjacentBlock, currentBlock);
        }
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

    private void PublishSoundEntitiesAndCache()
    {
        MaterializePendingCannonShots();
        mixer.SetDiagnosticSourceId(CannonSourceId);
        var bgm = streams.FirstOrDefault(stream => stream.IsReady && string.IsNullOrEmpty(stream.Error));
        publishedEntities = SoundEntityTimeline.Build(
            mixer.PublishedTimelineSample,
            mixer.DspBufferFrames,
            outputRate,
            bgm?.SourceId ?? 0UL,
            bgm?.Info.OutputFrameCount ?? 0L,
            bgm?.Info.Channels ?? 0,
            bgm?.Entry.gain ?? 0f,
            CannonSourceId,
            cannonFrameCount,
            cannonChannels,
            cannonFireGain,
            Math.Max(1L, (long)Math.Round(CannonSpawnIntervalSeconds * outputRate)),
            // The audio cursor can run ahead of the frame-quantized timeline while the
            // main thread is loading, so entities must be announced well before the
            // cursor reaches their onset; otherwise their head frames are skipped.
            Math.Max(
                Math.Max(cannonFrameCount + mixer.DspBufferFrames * 4L, outputRate),
                (long)Math.Round(Mathf.Max(0f, cannonPublicationMarginSeconds) * outputRate)),
            useDeterministicCannonGrid,
            onDemandCannons);
        mixer.SetTimelineEvents(publishedEntities.Select(entity => entity.ToPcmEvent()).ToArray());
        var blocks = streams.SelectMany(stream => stream.Blocks.Values).ToList();
        if (cannonBlock != null) blocks.Add(cannonBlock);
        mixer.SetCacheSnapshot(new PcmCacheSnapshot(blocks.ToArray()));
        cacheMisses = mixer.MissingCachedFrames;
        cacheHits = mixer.CachedSourceFrames;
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
