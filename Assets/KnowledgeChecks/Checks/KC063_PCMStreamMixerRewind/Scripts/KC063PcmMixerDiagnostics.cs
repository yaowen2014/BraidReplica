using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class KC063PcmMixerDiagnostics : MonoBehaviour
{
    [SerializeField] private PcmStreamMixerRewindController mixer;
    [SerializeField] private PcmMixerAudioExperiment experiment;
    [SerializeField] private Text readout;

    public void Configure(PcmStreamMixerRewindController source, PcmMixerAudioExperiment experimentSource, Text target)
    {
        mixer = source;
        experiment = experimentSource;
        readout = target;
    }

    private void Update()
    {
        if (mixer == null || readout == null)
        {
            return;
        }

        readout.text = $"KC063 — SOUND ENTITY PCM MIXER\n" +
                       $"Output: {mixer.SampleRate} Hz, DSP buffer {mixer.DspBufferFrames} frames ({mixer.DspBufferMilliseconds:F2} ms)\n" +
                       $"Timeline: {experiment?.BgmTimelinePositionSeconds ?? 0d:F3}s | Render: {(mixer.IsRenderingReverse ? "REVERSE" : "FORWARD")}\n" +
                       $"BGM: {((experiment?.IsBgmEnabled ?? false) ? ((experiment?.IsBgmReady ?? false) ? "Ready" : "Loading") : "Disabled")} | Cannon: {(string.IsNullOrEmpty(experiment?.CannonLoadError) ? "Ready" : experiment.CannonLoadError)}\n" +
                       $"SoundEntities: {experiment?.SoundEntityCount ?? 0} total, {experiment?.ActiveCannonEntityCount ?? 0} cannon | Last cannon ID: {experiment?.LastCannonEntityId ?? "None"}\n" +
                       $"Cannon render: entity {mixer.LastDiagnosticEventId}, first PCM frame {mixer.LastDiagnosticEventFirstSourceFrame}, discontinuities {mixer.DiagnosticEventDiscontinuities}\n" +
                       $"Active voices: {mixer.ActiveVoiceCount} | Timeline sample: {mixer.PublishedTimelineSample}\n" +
                       $"Callbacks: {mixer.CallbackCount} | Avg/Max: {mixer.AverageCallbackMilliseconds:F3}/{mixer.MaximumCallbackMilliseconds:F3} ms | Audio allocations: {mixer.CallbackAllocatedBytes} B\n" +
                       $"BGM PCM cache: {experiment?.CachedBlockCount ?? 0}/{experiment?.MaxResidentBlockCount ?? 0} blocks, {experiment?.CachedPcmMiB ?? 0d:F2} MiB | {experiment?.CacheRanges ?? "Waiting"}\n" +
                       $"Cannon static PCM: {experiment?.CannonPcmMiB ?? 0d:F3} MiB | {experiment?.CannonLoadError ?? "Ready"}\n" +
                       $"Cache hit/miss: {experiment?.CacheHits ?? 0}/{experiment?.CacheMisses ?? 0} | Decode req/duplicate: {experiment?.DecodeRequestCount ?? 0}/{experiment?.DuplicateRequestCount ?? 0} | Avg decode: {experiment?.AverageDecodeMilliseconds ?? 0d:F2} ms\n" +
                       $"Budget (<25% DSP buffer): {(mixer.IsOverBudget ? "RISK" : "OK")}\n" +
                       ((experiment?.UseDeterministicCannonGrid ?? false)
                           ? $"Auto cannon grid every {experiment?.CannonSpawnIntervalSeconds ?? 0f:F2}s. Press Space to fire manually ({experiment?.FiredCannonCount ?? 0} fired); hold Shift to rewind."
                           : $"Press Space to fire a cannon SoundEntity ({experiment?.FiredCannonCount ?? 0} fired, {experiment?.OnDemandLeadSeconds ?? 0f:F2}s lead); hold Shift to rewind.");
    }
}
