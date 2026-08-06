using UnityEngine;

[CreateAssetMenu(fileName = "SfxSpatialProfile", menuName = "Braid Replica/Audio/SFX Spatial Profile")]
public sealed class SfxSpatialProfile : ScriptableObject
{
    [SerializeField, Range(0f, 1f)] private float spatialBlend = 1f;
    [SerializeField] private AudioRolloffMode rolloffMode = AudioRolloffMode.Custom;
    [SerializeField, Min(0.01f)] private float minDistance = 10f;
    [SerializeField, Min(0.02f)] private float maxDistance = 50f;
    [SerializeField] private AnimationCurve volumeRolloff = new(
        new Keyframe(0f, 1f),
        new Keyframe(0.15f, 1f),
        new Keyframe(0.45f, 0.25f),
        new Keyframe(0.75f, 0.04f),
        new Keyframe(1f, 0f));

    public float SpatialBlend => spatialBlend;
    public AudioRolloffMode RolloffMode => rolloffMode;
    public float MinDistance => minDistance;
    public float MaxDistance => maxDistance;
    public AnimationCurve VolumeRolloff => volumeRolloff;

    public void ApplyTo(AudioSource audioSource)
    {
        if (audioSource == null)
        {
            return;
        }

        audioSource.spatialBlend = spatialBlend;
        audioSource.rolloffMode = rolloffMode;
        audioSource.minDistance = minDistance;
        audioSource.maxDistance = maxDistance;
        if (rolloffMode == AudioRolloffMode.Custom && volumeRolloff != null)
        {
            audioSource.SetCustomCurve(AudioSourceCurveType.CustomRolloff, volumeRolloff);
        }
    }

    public bool IsValid(out string message)
    {
        if (minDistance <= 0f || maxDistance <= minDistance)
        {
            message = "Min Distance must be positive and less than Max Distance.";
            return false;
        }

        if (rolloffMode == AudioRolloffMode.Custom && (volumeRolloff == null || volumeRolloff.length == 0))
        {
            message = "Custom Rolloff requires a volume curve.";
            return false;
        }

        message = null;
        return true;
    }

    private void OnValidate()
    {
        spatialBlend = Mathf.Clamp01(spatialBlend);
        minDistance = Mathf.Max(0.01f, minDistance);
        maxDistance = Mathf.Max(minDistance + 0.01f, maxDistance);
        volumeRolloff ??= new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f));
    }
}
