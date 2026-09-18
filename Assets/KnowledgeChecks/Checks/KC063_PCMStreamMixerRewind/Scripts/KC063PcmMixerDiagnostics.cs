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

        readout.text = $"KC063 — PCM STREAM MIXER\\n" +
                       $"Output: {mixer.SampleRate} Hz, DSP buffer {mixer.DspBufferFrames} frames ({mixer.DspBufferMilliseconds:F2} ms)\\n" +
                       $"Internal scheduling chunk: {mixer.InternalChunkFrames} frames (20 ms)\\n" +
                       $"Active voices: {mixer.ActiveVoiceCount} | Timeline sample: {mixer.PublishedTimelineSample}\\n" +
                       $"Render direction: {(mixer.IsRenderingReverse ? "REVERSE" : "FORWARD")}\\n" +
                       $"Callbacks: {mixer.CallbackCount} | Avg/Max: {mixer.AverageCallbackMilliseconds:F3}/{mixer.MaximumCallbackMilliseconds:F3} ms\\n" +
                       $"Audio-thread allocation (last callback): {mixer.CallbackAllocatedBytes} B\\n" +
                       $"Budget (<25% DSP buffer): {(mixer.IsOverBudget ? "RISK" : "OK")}\\n" +
                       $"Inspector clips: {experiment?.LoadedClipCount ?? 0}/{experiment?.ConfiguredClipCount ?? 0} loaded, {experiment?.FailedClipCount ?? 0} failed\\n" +
                       "Hold R (or the configured rewind key) after enough history has accumulated.";
    }
}
