using UnityEngine;

/// <summary>
/// Stable source identities for the PCM cache. A source id must survive level reloads and editor
/// sessions, so it is derived from the source's name rather than from a runtime instance id.
/// </summary>
public static class PcmSourceId
{
    private const ulong Offset = 0xCBF29CE484222325UL;
    private const ulong Prime = 0x100000001B3UL;

    /// <summary>Sound-effect namespace; BGM uses its own prefix so the two never collide.</summary>
    private const ulong SfxPrefix = 0x5F000000UL;
    private const ulong BgmPrefix = 0xB6000000UL;

    public static ulong FromClip(AudioClip clip) => clip == null ? 0UL : FromName(clip.name);

    public static ulong FromName(string name) => SfxPrefix | (Hash(name) & 0x00FFFFFFUL);

    public static ulong BgmFromName(string name) => BgmPrefix | (Hash(name) & 0x00FFFFFFUL);

    private static ulong Hash(string value)
    {
        var hash = Offset;
        if (string.IsNullOrEmpty(value))
        {
            return hash;
        }

        for (var index = 0; index < value.Length; index++)
        {
            hash ^= value[index];
            hash *= Prime;
        }

        return hash;
    }
}
