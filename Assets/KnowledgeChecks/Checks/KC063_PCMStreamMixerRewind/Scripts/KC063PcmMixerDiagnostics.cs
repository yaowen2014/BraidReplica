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

        readout.text = $"KC063 — PCM VOICE MIXER\n" +
                       $"Output: {mixer.SampleRate} Hz, DSP buffer {mixer.DspBufferFrames} frames ({mixer.DspBufferMilliseconds:F2} ms)\n" +
                       $"Timeline: {experiment?.BgmTimelinePositionSeconds ?? 0d:F3}s | Transport: {(mixer.IsReverseTransport ? "REWIND" : "FORWARD")} x{mixer.TransportRate:F3}\n" +
                       $"BGM: {((experiment?.IsBgmEnabled ?? false) ? ((experiment?.IsBgmReady ?? false) ? "Ready" : "Loading") : "Disabled")} | Cannon: {(string.IsNullOrEmpty(experiment?.CannonLoadError) ? "Ready" : experiment.CannonLoadError)}\n" +
                       $"Events: {experiment?.EventLogCount ?? 0} logged ({experiment?.RetainedCannonEventCount ?? 0} cannon), {experiment?.ActiveEventCount ?? 0} active | Last shot: {experiment?.LastCannonEntityId ?? "None"}\n" +
                       $"Voices: {mixer.ActiveVoiceCount} mixed of {mixer.VoiceCapacity} slots, {experiment?.BoundVoiceCount ?? 0} bound\n" +
                       $"Voice commands: applied {mixer.AppliedCommandCount}, started {mixer.StartedVoiceCount}, stopped {mixer.StoppedVoiceCount}, stolen {mixer.StolenVoiceCount}, queued {mixer.PendingCommandCount}, dropped {mixer.DroppedCommandCount}\n" +
                       $"Voice restarts: {experiment?.RestartedVoiceCount ?? 0} (re-issued after the audio thread lost a Start; must stay flat) | Deleted clips: {experiment?.FailedClipCount ?? 0}\n" +
                       $"Seek commands: {mixer.SeekCommandCount} applied (transport {experiment?.TransportSeekCount ?? 0}, drift {experiment?.DriftSeekCount ?? 0}); drift seeks must stay 0 in normal playback\n" +
                       $"Timeline sample: {mixer.PublishedTimelineSample} | Last started voice: {mixer.LastStartedVoiceId} at source frame {mixer.LastStartedVoiceSourceFrame}\n" +
                       $"Timeline frames with no valid rewind frame: {mixer.TimelineInvalidFrameCount} (sample holds its last value on those frames)\n" +
                       $"BGM drift: {experiment?.BgmDriftSeconds ?? 0d:F4}s at rate x{experiment?.BgmVoiceRate ?? 1d:F4} (controller T={experiment?.DriftChaseTimeConstantSeconds ?? 0f:F1}s, max ±{experiment?.ChaseRateDeviationLimit ?? 0f:P1}; seek only past {experiment?.DriftSeekThresholdSeconds ?? 0f:F1}s)\n" +
                       $"Missing cached frames: {mixer.MissingCachedFrames} | Served: {mixer.CachedSourceFrames}\n" +
                       $"Callbacks: {mixer.CallbackCount} | Avg/Max: {mixer.AverageCallbackMilliseconds:F3}/{mixer.MaximumCallbackMilliseconds:F3} ms | Audio allocations: {mixer.CallbackAllocatedBytes} B\n" +
                       $"BGM PCM cache: {experiment?.CachedBlockCount ?? 0}/{experiment?.MaxResidentBlockCount ?? 0} blocks, {experiment?.CachedPcmMiB ?? 0d:F2} MiB | {experiment?.CacheRanges ?? "Waiting"}\n" +
                       $"Cannon static PCM: {experiment?.CannonPcmMiB ?? 0d:F3} MiB | Decode req/duplicate: {experiment?.DecodeRequestCount ?? 0}/{experiment?.DuplicateRequestCount ?? 0} | Avg decode: {experiment?.AverageDecodeMilliseconds ?? 0d:F2} ms\n" +
                       $"Budget (<25% DSP buffer): {(mixer.IsOverBudget ? "RISK" : "OK")}\n" +
                       ((experiment?.UseDeterministicCannonGrid ?? false)
                           ? $"Auto cannon grid every {experiment?.CannonSpawnIntervalSeconds ?? 0f:F2}s. Press Space to fire manually ({experiment?.FiredCannonCount ?? 0} fired); hold Shift to rewind."
                           : $"Press Space to fire a cannon event ({experiment?.FiredCannonCount ?? 0} fired); hold Shift to rewind and listen to the sound run backwards.");
    }
}
