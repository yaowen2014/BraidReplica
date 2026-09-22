using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>How a BGM entry gets its PCM.</summary>
public enum BgmSourceKind
{
    /// <summary>Entry is disabled / has no source yet.</summary>
    None = 0,

    /// <summary>Short loop decoded once at load (<= 30 s).</summary>
    ResidentAudioClip = 1,

    /// <summary>Long source streamed from StreamingAssets in blocks (plan A5).</summary>
    StreamingOgg = 2
}

/// <summary>Where a level's BGM source came from (plan §3.14 resolution order).</summary>
public enum BgmSourceResolution
{
    /// <summary>No BGM for this level: silence, and no error.</summary>
    None = 0,

    /// <summary>The instance's explicit source id wins over the catalog.</summary>
    InstanceOverride = 1,

    /// <summary>The catalog answered, by map id or scene path.</summary>
    CatalogEntry = 2
}

/// <summary>Result of resolving "what should this level play".</summary>
public readonly struct BgmResolvedSource
{
    public BgmResolvedSource(BgmSourceResolution resolution, ulong sourceId, BgmCatalogEntry entry)
    {
        Resolution = resolution;
        SourceId = sourceId;
        Entry = entry;
    }

    public BgmSourceResolution Resolution { get; }

    /// <summary>Source id, set only for <see cref="BgmSourceResolution.InstanceOverride"/>.</summary>
    public ulong SourceId { get; }

    /// <summary>Catalog entry, set only for <see cref="BgmSourceResolution.CatalogEntry"/>.</summary>
    public BgmCatalogEntry Entry { get; }

    public bool HasSource => Resolution != BgmSourceResolution.None;
}

/// <summary>One "this level plays this music" row of the BGM catalog.</summary>
[Serializable]
public sealed class BgmCatalogEntry
{
    [Tooltip("Scene flow map id (preferred key), e.g. world2_three_easy_pieces.")]
    [SerializeField] private string mapId;
    [Tooltip("Scene path fallback key, used for scenes the scene-flow catalog does not know.")]
    [SerializeField] private string scenePath;
    [Tooltip("Stable source identity (decimal or 0x-hex). Empty derives one from the asset.")]
    [SerializeField] private string sourceId;
    [SerializeField] private BgmSourceKind sourceKind = BgmSourceKind.ResidentAudioClip;
    [SerializeField] private AudioClip residentClip;
    [Tooltip("StreamingAssets-relative path of the compressed source, e.g. Audio/BGM/downstream.ogg.")]
    [SerializeField] private string streamingRelativePath;
    [SerializeField, Range(0f, 1f)] private float volume = 0.75f;
    [SerializeField, Min(0f)] private float fadeInSeconds = 0.5f;
    [SerializeField, Min(0f)] private float fadeOutSeconds = 0.5f;
    [SerializeField] private bool loop = true;

    public string MapId => mapId?.Trim() ?? string.Empty;
    public string ScenePath => scenePath?.Trim() ?? string.Empty;
    public string SourceIdText => sourceId?.Trim() ?? string.Empty;
    public BgmSourceKind SourceKind => sourceKind;
    public AudioClip ResidentClip => residentClip;
    public string StreamingRelativePath => streamingRelativePath?.Trim() ?? string.Empty;
    public float Volume => volume;
    public float FadeInSeconds => fadeInSeconds;
    public float FadeOutSeconds => fadeOutSeconds;
    public bool Loop => loop;

    public bool TryGetSourceId(out ulong id) => BgmPcmVoicePlayer.TryParseSourceId(sourceId, out id);

    /// <summary>Editor-side setter used by the catalog utility; keeps the asset as the single source of truth.</summary>
    public void Configure(
        string mapIdValue,
        string scenePathValue,
        string sourceIdValue,
        BgmSourceKind kind,
        AudioClip clip,
        string streamingPath,
        float volumeValue,
        float fadeIn,
        float fadeOut)
    {
        mapId = mapIdValue;
        scenePath = scenePathValue;
        sourceId = sourceIdValue;
        sourceKind = kind;
        residentClip = clip;
        streamingRelativePath = streamingPath;
        volume = Mathf.Clamp01(volumeValue);
        fadeInSeconds = Mathf.Max(0f, fadeIn);
        fadeOutSeconds = Mathf.Max(0f, fadeOut);
    }
}

/// <summary>
/// Which level a player is in, expressed as the scene folio catalog's map id. Kept behind an
/// interface so the resolution rules can be unit-tested without building a scene-flow catalog.
/// </summary>
public interface IBgmLevelKeySource
{
    bool TryGetMapId(string scenePath, out string mapId);
}

/// <summary>Production key source: the scene flow catalog asset.</summary>
public sealed class SceneFlowBgmLevelKeySource : IBgmLevelKeySource
{
    public bool TryGetMapId(string scenePath, out string mapId)
    {
        mapId = string.Empty;
        if (string.IsNullOrWhiteSpace(scenePath))
        {
            return false;
        }

        var catalog = SceneFlowCatalog.LoadDefault();
        if (catalog == null || !catalog.TryGetMapForScenePath(scenePath, out var map))
        {
            return false;
        }

        mapId = map.MapId;
        return !string.IsNullOrWhiteSpace(mapId);
    }
}

/// <summary>
/// "Which level plays what" (plan §3.14, scheme C). The level's scene holds a
/// <see cref="BgmPcmVoicePlayer"/> instance - that decides *whether* the level has BGM and lets
/// authors tweak volume per instance - while this catalog decides *which* source that instance
/// plays, so the whole game's BGM assignment can be reviewed in one place.
/// </summary>
[CreateAssetMenu(menuName = "Braid Replica/Audio/BGM Catalog", fileName = "BgmCatalog")]
public sealed class BgmCatalog : ScriptableObject
{
    public const string DefaultResourcePath = "Audio/BgmCatalog";

    [SerializeField] private List<BgmCatalogEntry> entries = new();

    public IReadOnlyList<BgmCatalogEntry> Entries => entries;

    public static BgmCatalog LoadDefault() => Resources.Load<BgmCatalog>(DefaultResourcePath);

    /// <summary>Finds the entry for a scene: map id first, scene path as the fallback.</summary>
    public bool TryResolveForScene(IBgmLevelKeySource levelKeys, string scenePath, out BgmCatalogEntry entry)
    {
        entry = null;
        string mapId = null;
        if (levelKeys != null && levelKeys.TryGetMapId(scenePath, out var resolvedMapId))
        {
            mapId = resolvedMapId;
        }

        for (var index = 0; index < entries.Count; index++)
        {
            var candidate = entries[index];
            if (candidate == null || string.IsNullOrEmpty(candidate.MapId))
            {
                continue;
            }

            if (!string.IsNullOrEmpty(mapId) && string.Equals(candidate.MapId, mapId, StringComparison.Ordinal))
            {
                entry = candidate;
                return true;
            }
        }

        if (string.IsNullOrWhiteSpace(scenePath))
        {
            return false;
        }

        for (var index = 0; index < entries.Count; index++)
        {
            var candidate = entries[index];
            if (candidate == null || string.IsNullOrEmpty(candidate.ScenePath))
            {
                continue;
            }

            if (string.Equals(candidate.ScenePath, scenePath.Trim(), StringComparison.Ordinal))
            {
                entry = candidate;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Resolution order of §3.14: the instance's explicit source id wins outright, otherwise the
    /// catalog answers by map id, then by scene path, and no answer means the level has no BGM.
    /// </summary>
    public BgmResolvedSource Resolve(IBgmLevelKeySource levelKeys, string scenePath, string sourceIdOverride)
    {
        if (BgmPcmVoicePlayer.TryParseSourceId(sourceIdOverride, out var overrideId))
        {
            return new BgmResolvedSource(BgmSourceResolution.InstanceOverride, overrideId, null);
        }

        return TryResolveForScene(levelKeys, scenePath, out var entry)
            ? new BgmResolvedSource(BgmSourceResolution.CatalogEntry, 0UL, entry)
            : new BgmResolvedSource(BgmSourceResolution.None, 0UL, null);
    }

    /// <summary>Replaces the entry list. Editor-side only (keeps the asset as the source of truth).</summary>
    public void SetEntries(IEnumerable<BgmCatalogEntry> newEntries)
    {
        entries = newEntries == null ? new List<BgmCatalogEntry>() : new List<BgmCatalogEntry>(newEntries);
    }
}
