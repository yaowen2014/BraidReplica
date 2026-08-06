using UnityEngine;

public static class SpatialSfxAudio
{
    public const float DefaultMinDistance = 10f;
    public const float DefaultMaxDistance = 50f;

    public static void Apply(AudioSource audioSource)
    {
        if (audioSource == null)
        {
            return;
        }

        audioSource.spatialBlend = 1f;
        audioSource.rolloffMode = AudioRolloffMode.Logarithmic;
        audioSource.minDistance = DefaultMinDistance;
        audioSource.maxDistance = DefaultMaxDistance;
    }
}
