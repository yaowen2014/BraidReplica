using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

public static class FragmentStateRepository
{
    private const string SaveDirectoryName = "FragmentSaves";

    private static string loadedSlotName = string.Empty;
    private static FragmentSaveData loadedData;

    public static event Action<FragmentStateChange> FragmentStateChanged;
    public static event Action<string> SlotRefreshed;

    static FragmentStateRepository()
    {
        CollectibleSaveSlotContext.SlotChanged += HandleSlotChanged;
    }

    public static bool IsCollected(string fragmentId)
    {
        var normalizedFragmentId = NormalizeId(fragmentId);
        if (!HasKnownDefinition(normalizedFragmentId, false) || !TryEnsureLoaded(out var data))
        {
            return false;
        }

        return data.collectedFragmentIds.Contains(normalizedFragmentId);
    }

    public static bool TryGetDefinition(string fragmentId, out FragmentDefinition definition)
    {
        definition = null;
        var collection = FragmentCollection.LoadDefault();
        if (collection == null)
        {
            Debug.LogError("[FragmentStateRepository] Missing default FragmentCollection resource.");
            return false;
        }

        var normalizedFragmentId = NormalizeId(fragmentId);
        if (collection.TryGet(normalizedFragmentId, out definition))
        {
            return true;
        }

        Debug.LogError($"[FragmentStateRepository] Unknown FragmentId '{normalizedFragmentId}'.");
        return false;
    }

    public static bool TryGetCurrentSprite(string fragmentId, out Sprite sprite)
    {
        sprite = null;
        if (!TryGetDefinition(fragmentId, out var definition))
        {
            return false;
        }

        sprite = definition.GetSprite(IsCollected(definition.FragmentId));
        if (sprite != null)
        {
            return true;
        }

        Debug.LogError($"[FragmentStateRepository] Fragment '{definition.FragmentId}' has a missing current-state sprite.");
        return false;
    }

    public static bool TryMarkCollected(string fragmentId)
    {
        var normalizedFragmentId = NormalizeId(fragmentId);
        if (!HasKnownDefinition(normalizedFragmentId, true) || !TryEnsureLoaded(out var data))
        {
            return false;
        }

        if (data.collectedFragmentIds.Contains(normalizedFragmentId))
        {
            return false;
        }

        data.collectedFragmentIds.Add(normalizedFragmentId);
        data.Normalize(CollectibleSaveSlotContext.CurrentSlotName);
        if (!TryWriteCurrentData(data))
        {
            data.collectedFragmentIds.Remove(normalizedFragmentId);
            return false;
        }

        if (TryGetDefinition(normalizedFragmentId, out var definition))
        {
            FragmentStateChanged?.Invoke(new FragmentStateChange(
                normalizedFragmentId,
                true,
                CollectibleSaveSlotContext.CurrentSlotName,
                GetProgress(),
                GetProgress(definition.WorldId),
                GetProgress(definition.WorldId, definition.MapId)));
        }

        return true;
    }

    public static FragmentProgress GetProgress(int? worldId = null, string mapId = null)
    {
        var collection = FragmentCollection.LoadDefault();
        if (collection == null || !TryEnsureLoaded(out var data))
        {
            return new FragmentProgress(0, 0);
        }

        var definitions = collection.GetOrdered(worldId, mapId);
        var collectedCount = 0;
        for (var i = 0; i < definitions.Count; i++)
        {
            if (data.collectedFragmentIds.Contains(definitions[i].FragmentId))
            {
                collectedCount++;
            }
        }

        return new FragmentProgress(definitions.Count, collectedCount);
    }

    public static List<FragmentDefinition> GetDefinitions(int? worldId = null, string mapId = null)
    {
        var collection = FragmentCollection.LoadDefault();
        return collection != null ? collection.GetOrdered(worldId, mapId) : new List<FragmentDefinition>();
    }

    public static void ResetCache()
    {
        loadedSlotName = string.Empty;
        loadedData = null;
    }

    public static string GetCurrentSlotFilePath()
    {
        return GetSlotFilePath(CollectibleSaveSlotContext.CurrentSlotName);
    }

    public static bool DeleteSlotData(string slotName)
    {
        var normalizedSlotName = CollectibleSaveSlotContext.NormalizeSlotName(slotName);
        var filePath = GetSlotFilePath(normalizedSlotName);
        try
        {
            if (File.Exists(filePath))
            {
                File.Delete(filePath);
            }

            if (string.Equals(loadedSlotName, normalizedSlotName, StringComparison.Ordinal))
            {
                ResetCache();
            }

            return true;
        }
        catch (Exception exception)
        {
            Debug.LogError($"[FragmentStateRepository] Failed to delete slot '{normalizedSlotName}' at '{filePath}'.\n{exception}");
            return false;
        }
    }

    private static bool HasKnownDefinition(string fragmentId, bool logErrors)
    {
        var collection = FragmentCollection.LoadDefault();
        if (collection != null && collection.TryGet(fragmentId, out _))
        {
            return true;
        }

        if (logErrors)
        {
            var reason = collection == null ? "Missing default FragmentCollection resource." : $"Unknown FragmentId '{fragmentId}'.";
            Debug.LogError($"[FragmentStateRepository] {reason}");
        }

        return false;
    }

    private static bool TryEnsureLoaded(out FragmentSaveData data)
    {
        var currentSlotName = CollectibleSaveSlotContext.CurrentSlotName;
        if (loadedData != null && string.Equals(loadedSlotName, currentSlotName, StringComparison.Ordinal))
        {
            data = loadedData;
            return true;
        }

        loadedSlotName = currentSlotName;
        loadedData = LoadSlotData(currentSlotName);
        data = loadedData;
        return data != null;
    }

    private static FragmentSaveData LoadSlotData(string slotName)
    {
        var filePath = GetSlotFilePath(slotName);
        if (!File.Exists(filePath))
        {
            var newData = CreateEmptyData(slotName);
            TryMigrateLegacyData(newData);
            return newData;
        }

        try
        {
            var json = File.ReadAllText(filePath);
            var data = string.IsNullOrWhiteSpace(json)
                ? CreateEmptyData(slotName)
                : JsonUtility.FromJson<FragmentSaveData>(json) ?? CreateEmptyData(slotName);
            data.Normalize(slotName);
            TryMigrateWorld2FragmentIds(data);
            if (!data.legacyMigrationCompleted)
            {
                TryMigrateLegacyData(data);
            }

            return data;
        }
        catch (Exception exception)
        {
            Debug.LogError($"[FragmentStateRepository] Failed to load slot '{slotName}' from '{filePath}'. Using empty data.\n{exception}");
            return CreateEmptyData(slotName);
        }
    }

    private static void TryMigrateWorld2FragmentIds(FragmentSaveData data)
    {
        const string legacyPrefix = "fragment_";
        const string world2Prefix = "fragment_world2_";

        var collection = FragmentCollection.LoadDefault();
        if (collection == null || data.collectedFragmentIds.Count == 0)
        {
            return;
        }

        var migratedCount = 0;
        for (var i = 0; i < data.collectedFragmentIds.Count; i++)
        {
            var fragmentId = data.collectedFragmentIds[i];
            if (!fragmentId.StartsWith(legacyPrefix, StringComparison.Ordinal))
            {
                continue;
            }

            var world2FragmentId = world2Prefix + fragmentId.Substring(legacyPrefix.Length);
            if (!collection.TryGet(world2FragmentId, out _))
            {
                continue;
            }

            data.collectedFragmentIds[i] = world2FragmentId;
            migratedCount++;
        }

        if (migratedCount == 0)
        {
            return;
        }

        data.Normalize(CollectibleSaveSlotContext.CurrentSlotName);
        if (!TryWriteCurrentData(data))
        {
            Debug.LogError("[FragmentStateRepository] Failed to persist renamed World 2 fragment IDs.");
            return;
        }

        Debug.Log($"[FragmentStateRepository] Migrated {migratedCount} renamed World 2 fragment ID(s) for slot '{data.slotName}'.");
    }

    private static void TryMigrateLegacyData(FragmentSaveData data)
    {
        var legacyKeys = CollectibleStateRepository.GetAllCollectedKeys();
        if (legacyKeys.Count == 0)
        {
            data.legacyMigrationCompleted = true;
            return;
        }

        var migrationMap = FragmentMigrationMap.LoadDefault();
        if (migrationMap == null)
        {
            Debug.LogError("[FragmentStateRepository] Legacy collectible data exists but FragmentMigrationMap is missing.");
            return;
        }

        var collection = FragmentCollection.LoadDefault();
        var migratedCount = 0;
        var hasUnmappedLegacyKey = false;
        for (var i = 0; i < legacyKeys.Count; i++)
        {
            var legacyKey = legacyKeys[i];
            if (!migrationMap.TryMap(legacyKey.LevelId, legacyKey.CollectibleId, out var fragmentId))
            {
                hasUnmappedLegacyKey = true;
                Debug.LogWarning(
                    $"[FragmentStateRepository] No fragment migration mapping for legacy collectible " +
                    $"'{legacyKey.LevelId} | {legacyKey.CollectibleId}'.");
                continue;
            }

            if (collection == null || !collection.TryGet(fragmentId, out _))
            {
                hasUnmappedLegacyKey = true;
                Debug.LogError($"[FragmentStateRepository] Migration target FragmentId '{fragmentId}' does not exist.");
                continue;
            }

            if (!data.collectedFragmentIds.Contains(fragmentId))
            {
                data.collectedFragmentIds.Add(fragmentId);
                migratedCount++;
            }
        }

        data.legacyMigrationCompleted = !hasUnmappedLegacyKey;
        data.Normalize(CollectibleSaveSlotContext.CurrentSlotName);
        if (!TryWriteCurrentData(data))
        {
            Debug.LogError("[FragmentStateRepository] Failed to persist migrated legacy collectible data.");
        }
        else
        {
            var completionText = data.legacyMigrationCompleted ? "completed" : "remains pending";
            Debug.Log(
                $"[FragmentStateRepository] Migrated {migratedCount} legacy collectible records for slot " +
                $"'{data.slotName}'; migration {completionText}.");
        }
    }

    private static bool TryWriteCurrentData(FragmentSaveData data)
    {
        var filePath = GetSlotFilePath(CollectibleSaveSlotContext.CurrentSlotName);
        data.Normalize(CollectibleSaveSlotContext.CurrentSlotName);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(filePath) ?? Application.persistentDataPath);
            File.WriteAllText(filePath, JsonUtility.ToJson(data, true));
            return true;
        }
        catch (Exception exception)
        {
            Debug.LogError($"[FragmentStateRepository] Failed to write slot data to '{filePath}'.\n{exception}");
            return false;
        }
    }

    private static FragmentSaveData CreateEmptyData(string slotName)
    {
        var data = new FragmentSaveData { slotName = slotName };
        data.Normalize(slotName);
        return data;
    }

    private static void HandleSlotChanged(string slotName)
    {
        ResetCache();
        SlotRefreshed?.Invoke(slotName);
    }

    private static string NormalizeId(string fragmentId)
    {
        return fragmentId?.Trim() ?? string.Empty;
    }

    private static string GetSlotFilePath(string slotName)
    {
        return Path.Combine(Application.persistentDataPath, SaveDirectoryName, $"{slotName}.json");
    }
}
