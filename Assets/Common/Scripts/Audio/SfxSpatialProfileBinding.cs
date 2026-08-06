using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(AudioSource))]
public sealed class SfxSpatialProfileBinding : MonoBehaviour
{
    [SerializeField] private SfxSpatialProfile profileOverride;

    public SfxSpatialProfile ProfileOverride => profileOverride;
    public SfxSpatialProfile EffectiveProfile => profileOverride != null
        ? profileOverride
        : SpatialSfxAudio.DefaultProfile;

    private void Awake()
    {
        ApplyProfile();
    }

    private void OnValidate()
    {
        ApplyProfile();
    }

    public void ApplyProfile()
    {
        SpatialSfxAudio.Apply(GetComponent<AudioSource>(), profileOverride);
    }
}
