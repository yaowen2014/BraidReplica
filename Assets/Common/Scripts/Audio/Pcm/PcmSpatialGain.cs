using UnityEngine;

/// <summary>
/// Level-1 spatialisation for the PCM path (plan §3.8): the distance gain and the pan are computed
/// once on the main thread when the sound is triggered and frozen into the event record.
///
/// The maths mirrors what Unity's AudioSource does for the same profile - planar XY distance
/// (Z ignored, the project is 2D), the profile's rolloff mode/curve, and the profile's spatialBlend
/// blending the attenuated value against the untouched 2D one - so switching a sound to the PCM
/// path should not move its loudness.
/// </summary>
public static class PcmSpatialGain
{
    public static void Evaluate(
        SfxSpatialProfile profile,
        Vector3 listenerPosition,
        Vector3 sourcePosition,
        out float gain,
        out float pan)
    {
        var offset = new Vector2(sourcePosition.x - listenerPosition.x, sourcePosition.y - listenerPosition.y);
        var distance = offset.magnitude;

        if (profile == null)
        {
            gain = 1f;
            pan = 0f;
            return;
        }

        var min = Mathf.Max(0.01f, profile.MinDistance);
        var max = Mathf.Max(min + 0.01f, profile.MaxDistance);
        var attenuation = EvaluateAttenuation(profile, distance, min, max);

        // spatialBlend 1 = fully 3D (attenuated), 0 = untouched 2D.
        gain = Mathf.Lerp(1f, attenuation, Mathf.Clamp01(profile.SpatialBlend));

        // Pan saturates a listener-distance away, which matches how a point source crosses the head.
        pan = Mathf.Clamp(offset.x / min, -1f, 1f);
    }

    /// <summary>Splits a gain and pan into the per-channel gains the mixer expects.</summary>
    public static void ToChannelGains(float gain, float pan, out float gainLeft, out float gainRight)
    {
        var clamped = Mathf.Clamp(pan, -1f, 1f);
        gainLeft = gain * (1f - Mathf.Max(0f, clamped));
        gainRight = gain * (1f + Mathf.Min(0f, clamped));
    }

    private static float EvaluateAttenuation(SfxSpatialProfile profile, float distance, float min, float max)
    {
        switch (profile.RolloffMode)
        {
            case AudioRolloffMode.Linear:
                return Mathf.Clamp01(1f - (distance - min) / (max - min));
            case AudioRolloffMode.Logarithmic:
                // Unity's logarithmic rolloff: full volume inside minDistance, then ~1/distance.
                return distance <= min ? 1f : Mathf.Clamp01(min / Mathf.Max(distance, 0.0001f));
            default:
                var curve = profile.VolumeRolloff;
                if (curve == null || curve.length == 0)
                {
                    return distance <= min ? 1f : Mathf.Clamp01(min / Mathf.Max(distance, 0.0001f));
                }

                var normalized = Mathf.Clamp01((distance - min) / (max - min));
                return Mathf.Clamp01(curve.Evaluate(normalized));
        }
    }
}
