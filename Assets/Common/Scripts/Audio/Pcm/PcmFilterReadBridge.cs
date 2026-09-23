using UnityEngine;

/// <summary>
/// Forwards Unity's DSP-block callback into <see cref="PcmAudioOutput"/>, which generates the audio
/// ourselves instead of streaming it through an <c>AudioClip</c>.
///
/// Why this exists: Unity invokes <c>OnAudioFilterRead</c> only on components of the GameObject that
/// owns the AudioSource, so the output component (which may live on another object) cannot receive it
/// directly. <see cref="PcmAudioOutput"/> adds this bridge at runtime onto whichever AudioSource it
/// resolved, so no scene or prefab wiring is needed.
///
/// Keep this component on the same GameObject as the PCM output AudioSource, and keep that
/// GameObject free of any other playing AudioSource: the block is fully overwritten by the mixer, so
/// anything else on the same source would be replaced.
/// </summary>
[DisallowMultipleComponent]
public sealed class PcmFilterReadBridge : MonoBehaviour
{
    private PcmAudioOutput output;

    /// <summary>Wires the bridge to the output that owns the AudioSource on this GameObject.</summary>
    public void Bind(PcmAudioOutput target) => output = target;

    private void OnAudioFilterRead(float[] data, int channels)
    {
        if (output == null)
        {
            return;
        }

        output.FillOutputBlock(data, channels);
    }
}
