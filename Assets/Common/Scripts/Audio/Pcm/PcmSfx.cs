using UnityEngine;

/// <summary>
/// Playback entry point for gameplay sound effects (plan B1).
///
/// Call sites keep their existing <see cref="AudioSource"/>: when the PCM path is off, when the level
/// has no <see cref="PcmAudioService"/>, or when the clip cannot be decoded, this falls back to
/// <c>PlayOneShot</c> on that source. A level therefore never goes silent because of the migration,
/// and the global switch makes A/B listening in a level a one-line toggle.
/// </summary>
public static class PcmSfx
{
    /// <summary>
    /// Global A/B switch. Off by default: the legacy path stays authoritative until the migration is
    /// validated in-game (plan §五 "回退开关可用").
    /// </summary>
    public static bool UsePcmPath;

    /// <summary>Plays through the PCM voice model when possible, otherwise through the given source.</summary>
    public static bool Play(
        AudioClip clip,
        Vector3 worldPosition,
        AudioSource fallbackSource,
        float volumeScale = 1f,
        SfxSpatialProfile profile = null)
    {
        if (clip == null)
        {
            return false;
        }

        if (UsePcmPath && PcmAudioService.TryGetActive(out var service))
        {
            var listener = GetListenerPosition();
            var effectiveProfile = profile != null ? profile : SpatialSfxAudio.DefaultProfile;
            PcmSpatialGain.Evaluate(effectiveProfile, listener, worldPosition, out var gain, out var pan);
            PcmSpatialGain.ToChannelGains(gain * Mathf.Clamp01(volumeScale), pan, out var gainLeft, out var gainRight);
            var sourceId = PcmSourceId.FromClip(clip);
            if (sourceId != 0UL &&
                service.TryPlaySfx(clip, sourceId, service.Output.PublishedTimelineSample, gain * Mathf.Clamp01(volumeScale), gainLeft, gainRight))
            {
                return true;
            }
        }

        if (fallbackSource != null)
        {
            fallbackSource.PlayOneShot(clip, Mathf.Clamp01(volumeScale));
        }

        return false;
    }

    /// <summary>True when a PCM service is present and ready in the active scene.</summary>
    public static bool IsPcmPathAvailable => PcmAudioService.TryGetActive(out _);

    private static Vector3 GetListenerPosition()
    {
        var listener = Object.FindFirstObjectByType<AudioListener>();
        return listener != null ? listener.transform.position : Vector3.zero;
    }
}
