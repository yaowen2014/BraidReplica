using System;
using System.Collections.Generic;
using UnityEngine;

public static class CollectibleRegistry
{
    private static readonly Dictionary<string, Dictionary<string, HashSet<int>>> CollectiblesByLevel =
        new(StringComparer.Ordinal);

    public static void Register(Collectible collectible)
    {
        if (!TryGetRegistryKeys(collectible, true, out var levelId, out var collectibleId))
        {
            return;
        }

        if (!CollectiblesByLevel.TryGetValue(levelId, out var collectiblesById))
        {
            collectiblesById = new Dictionary<string, HashSet<int>>(StringComparer.Ordinal);
            CollectiblesByLevel[levelId] = collectiblesById;
        }

        if (!collectiblesById.TryGetValue(collectibleId, out var instances))
        {
            instances = new HashSet<int>();
            collectiblesById[collectibleId] = instances;
        }

        var previousCount = instances.Count;
        instances.Add(collectible.GetInstanceID());
        if (previousCount == 0 || instances.Count <= 1)
        {
            return;
        }

        Debug.LogError(
            $"[CollectibleRegistry] Scene '{levelId}' has duplicate CollectibleId '{collectibleId}'. " +
            $"Object '{collectible.name}' conflicts with another collectible in the same level.");
    }

    public static void Unregister(Collectible collectible)
    {
        if (!TryGetRegistryKeys(collectible, false, out var levelId, out var collectibleId))
        {
            return;
        }

        if (!CollectiblesByLevel.TryGetValue(levelId, out var collectiblesById) ||
            !collectiblesById.TryGetValue(collectibleId, out var instances))
        {
            return;
        }

        instances.Remove(collectible.GetInstanceID());
        if (instances.Count == 0)
        {
            collectiblesById.Remove(collectibleId);
        }

        if (collectiblesById.Count == 0)
        {
            CollectiblesByLevel.Remove(levelId);
        }
    }

    public static int GetTotalCount(string levelId)
    {
        var normalizedLevelId = levelId?.Trim();
        if (string.IsNullOrWhiteSpace(normalizedLevelId) ||
            !CollectiblesByLevel.TryGetValue(normalizedLevelId, out var collectiblesById))
        {
            return 0;
        }

        return collectiblesById.Count;
    }

    private static bool TryGetRegistryKeys(
        Collectible collectible,
        bool logErrors,
        out string levelId,
        out string collectibleId)
    {
        levelId = collectible != null ? collectible.LevelId : string.Empty;
        collectibleId = collectible != null ? collectible.CollectibleId : string.Empty;

        if (collectible == null)
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(levelId) && !string.IsNullOrWhiteSpace(collectibleId))
        {
            return true;
        }

        if (logErrors)
        {
            Debug.LogError(
                $"[CollectibleRegistry] Collectible '{collectible.name}' is missing a valid LevelId or CollectibleId and cannot be registered.");
        }

        return false;
    }
}
