using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class LegacyFragmentMigration
{
    [SerializeField] private string legacyLevelId;
    [SerializeField] private string legacyCollectibleId;
    [SerializeField] private string fragmentId;

    public string LegacyLevelId => legacyLevelId?.Trim() ?? string.Empty;
    public string LegacyCollectibleId => legacyCollectibleId?.Trim() ?? string.Empty;
    public string FragmentId => fragmentId?.Trim() ?? string.Empty;
}

public readonly struct LegacyCollectibleKey
{
    public readonly string LevelId;
    public readonly string CollectibleId;

    public LegacyCollectibleKey(string levelId, string collectibleId)
    {
        LevelId = levelId?.Trim() ?? string.Empty;
        CollectibleId = collectibleId?.Trim() ?? string.Empty;
    }
}

[CreateAssetMenu(menuName = "Braid Replica/Fragments/Legacy Migration Map", fileName = "FragmentMigrationMap")]
public sealed class FragmentMigrationMap : ScriptableObject
{
    public const string ResourcePath = "Fragments/FragmentMigrationMap";

    [SerializeField] private List<LegacyFragmentMigration> entries = new();

    private Dictionary<string, string> fragmentIdsByLegacyKey;

    public static FragmentMigrationMap LoadDefault()
    {
        return Resources.Load<FragmentMigrationMap>(ResourcePath);
    }

    public bool TryMap(string legacyLevelId, string legacyCollectibleId, out string fragmentId)
    {
        EnsureIndex();
        return fragmentIdsByLegacyKey.TryGetValue(CreateKey(legacyLevelId, legacyCollectibleId), out fragmentId);
    }

    public List<string> ValidateEntries(FragmentCollection collection)
    {
        EnsureIndex();
        var errors = new List<string>();
        var keys = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            if (entry == null)
            {
                errors.Add($"Migration entry at index {i} is null.");
                continue;
            }

            var key = CreateKey(entry.LegacyLevelId, entry.LegacyCollectibleId);
            if (key == "|")
            {
                errors.Add($"Migration entry at index {i} is missing legacy keys.");
            }
            else if (!keys.Add(key))
            {
                errors.Add($"Migration entry '{key}' is duplicated.");
            }

            if (collection == null || !collection.TryGet(entry.FragmentId, out _))
            {
                errors.Add($"Migration entry '{key}' targets missing FragmentId '{entry.FragmentId}'.");
            }
        }

        return errors;
    }

    private void OnEnable()
    {
        RebuildIndex();
    }

    private void OnValidate()
    {
        RebuildIndex();
    }

    private void EnsureIndex()
    {
        if (fragmentIdsByLegacyKey == null)
        {
            RebuildIndex();
        }
    }

    private void RebuildIndex()
    {
        entries ??= new List<LegacyFragmentMigration>();
        fragmentIdsByLegacyKey = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            var key = entry == null ? string.Empty : CreateKey(entry.LegacyLevelId, entry.LegacyCollectibleId);
            if (key == "|" || fragmentIdsByLegacyKey.ContainsKey(key) || string.IsNullOrWhiteSpace(entry.FragmentId))
            {
                continue;
            }

            fragmentIdsByLegacyKey.Add(key, entry.FragmentId);
        }
    }

    private static string CreateKey(string levelId, string collectibleId)
    {
        return $"{levelId?.Trim() ?? string.Empty}|{collectibleId?.Trim() ?? string.Empty}";
    }
}
