using UnityEngine;

public static class SpatialSfxAudio
{
    public const string DefaultProfileResourcesPath = "Audio/DefaultSfxSpatialProfile";

    private static SfxSpatialProfile defaultProfile;

    public static SfxSpatialProfile DefaultProfile
    {
        get
        {
            if (defaultProfile == null)
            {
                defaultProfile = Resources.Load<SfxSpatialProfile>(DefaultProfileResourcesPath);
            }

            return defaultProfile;
        }
    }

    public static void Apply(AudioSource audioSource, SfxSpatialProfile profileOverride = null)
    {
        if (audioSource == null)
        {
            return;
        }

        var profile = profileOverride != null ? profileOverride : DefaultProfile;
        if (profile == null)
        {
            Debug.LogError($"Missing default SFX spatial profile at Resources/{DefaultProfileResourcesPath}.");
            return;
        }

        profile.ApplyTo(audioSource);
    }
}
