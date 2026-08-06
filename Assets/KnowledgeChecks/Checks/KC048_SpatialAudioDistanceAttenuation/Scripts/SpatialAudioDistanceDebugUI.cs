using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class SpatialAudioDistanceDebugUI : MonoBehaviour
{
    [SerializeField] private Transform player;
    [SerializeField] private AudioSource emitter;
    [SerializeField] private SfxSpatialProfileBinding profileBinding;
    [SerializeField] private Text readout;

    public void Configure(
        Transform valuePlayer,
        AudioSource valueEmitter,
        SfxSpatialProfileBinding valueProfileBinding,
        Text valueReadout)
    {
        player = valuePlayer;
        emitter = valueEmitter;
        profileBinding = valueProfileBinding;
        readout = valueReadout;
        Refresh();
    }

    private void Update()
    {
        Refresh();
    }

    private void Refresh()
    {
        if (readout == null)
        {
            return;
        }

        if (player == null || emitter == null)
        {
            readout.text = "Spatial Audio emitter unavailable.";
            return;
        }

        var distance = Vector3.Distance(player.position, emitter.transform.position);
        var profileName = profileBinding != null && profileBinding.EffectiveProfile != null
            ? profileBinding.EffectiveProfile.name
            : "Unavailable";
        readout.text =
            "SPATIAL AUDIO DISTANCE TEST\n" +
            "Move toward the cannon emitter to increase volume; move away to decrease volume.\n\n" +
            $"Distance: {distance:F1}\n" +
            $"SFX Profile: {profileName}\n" +
            $"Spatial Blend: {emitter.spatialBlend:F1} (3D)\n" +
            $"Rolloff: {emitter.rolloffMode}\n" +
            $"Min / Max Distance: {emitter.minDistance:F1} / {emitter.maxDistance:F1}";
    }
}
