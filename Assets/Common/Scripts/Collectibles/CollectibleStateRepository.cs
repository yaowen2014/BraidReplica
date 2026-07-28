using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public static class CollectibleStateRepository
{
    private const string SaveDirectoryName = "CollectibleSaves";

    private static string loadedSlotName = string.Empty;
    private static CollectibleSaveData loadedData;

    public static bool IsCollected(string levelId, string collectibleId)
    {
        if (!TryNormalizeKeys(levelId, collectibleId, out var normalizedLevelId, out var normalizedCollectibleId))
        {
            return false;
        }

        if (!TryEnsureLoaded(out var data))
        {
            return false;
        }

        var levelData = FindLevelData(data, normalizedLevelId);
        if (levelData == null)
        {
            return false;
        }

        for (var i = 0; i < levelData.collectedIds.Count; i++)
        {
            if (string.Equals(levelData.collectedIds[i], normalizedCollectibleId, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    public static bool TryMarkCollected(string levelId, string collectibleId)
    {
        if (!TryNormalizeKeys(levelId, collectibleId, out var normalizedLevelId, out var normalizedCollectibleId))
        {
            Debug.LogError("[CollectibleStateRepository] Cannot mark collected with a missing levelId or collectibleId.");
            return false;
        }

        if (!TryEnsureLoaded(out var data))
        {
            return false;
        }

        var levelData = GetOrCreateLevelData(data, normalizedLevelId, out var createdLevelData);
        for (var i = 0; i < levelData.collectedIds.Count; i++)
        {
            if (string.Equals(levelData.collectedIds[i], normalizedCollectibleId, StringComparison.Ordinal))
            {
                return true;
            }
        }

        levelData.collectedIds.Add(normalizedCollectibleId);
        levelData.Normalize();
        if (TryWriteCurrentData(data))
        {
            return true;
        }

        levelData.collectedIds.Remove(normalizedCollectibleId);
        if (createdLevelData && levelData.collectedIds.Count == 0)
        {
            data.levels.Remove(levelData);
        }

        return false;
    }

    public static int GetCollectedCount(string levelId)
    {
        var normalizedLevelId = NormalizeKey(levelId);
        if (string.IsNullOrWhiteSpace(normalizedLevelId))
        {
            return 0;
        }

        if (!TryEnsureLoaded(out var data))
        {
            return 0;
        }

        var levelData = FindLevelData(data, normalizedLevelId);
        return levelData?.collectedIds.Count ?? 0;
    }

    public static List<LegacyCollectibleKey> GetAllCollectedKeys()
    {
        var keys = new List<LegacyCollectibleKey>();
        if (!TryEnsureLoaded(out var data) || data?.levels == null)
        {
            return keys;
        }

        for (var levelIndex = 0; levelIndex < data.levels.Count; levelIndex++)
        {
            var levelData = data.levels[levelIndex];
            if (levelData == null || string.IsNullOrWhiteSpace(levelData.levelId) || levelData.collectedIds == null)
            {
                continue;
            }

            for (var idIndex = 0; idIndex < levelData.collectedIds.Count; idIndex++)
            {
                var collectibleId = levelData.collectedIds[idIndex];
                if (string.IsNullOrWhiteSpace(collectibleId))
                {
                    continue;
                }

                keys.Add(new LegacyCollectibleKey(levelData.levelId, collectibleId));
            }
        }

        return keys;
    }

    public static void ResetCache()
    {
        loadedSlotName = string.Empty;
        loadedData = null;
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
            Debug.LogError(
                $"[CollectibleStateRepository] Failed to delete collectible slot data '{normalizedSlotName}' at '{filePath}'.\n{exception}");
            return false;
        }
    }

    public static string GetCurrentSlotFilePath()
    {
        return GetSlotFilePath(CollectibleSaveSlotContext.CurrentSlotName);
    }

    private static bool TryEnsureLoaded(out CollectibleSaveData data)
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
        return loadedData != null;
    }

    private static CollectibleSaveData LoadSlotData(string slotName)
    {
        var filePath = GetSlotFilePath(slotName);
        if (!File.Exists(filePath))
        {
            return CreateEmptyData(slotName);
        }

        try
        {
            var json = File.ReadAllText(filePath);
            if (string.IsNullOrWhiteSpace(json))
            {
                return CreateEmptyData(slotName);
            }

            var data = JsonUtility.FromJson<CollectibleSaveData>(json) ?? CreateEmptyData(slotName);
            data.Normalize(slotName);
            return data;
        }
        catch (Exception exception)
        {
            Debug.LogError(
                $"[CollectibleStateRepository] Failed to load collectible slot data '{slotName}' from '{filePath}'. Using empty data.\n{exception}");
            return CreateEmptyData(slotName);
        }
    }

    private static bool TryWriteCurrentData(CollectibleSaveData data)
    {
        var filePath = GetSlotFilePath(CollectibleSaveSlotContext.CurrentSlotName);
        data.Normalize(CollectibleSaveSlotContext.CurrentSlotName);

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(filePath) ?? Application.persistentDataPath);
            var json = JsonUtility.ToJson(data, true);
            File.WriteAllText(filePath, json);
            return true;
        }
        catch (Exception exception)
        {
            Debug.LogError(
                $"[CollectibleStateRepository] Failed to write collectible slot data to '{filePath}'.\n{exception}");
            return false;
        }
    }

    private static CollectibleSaveData CreateEmptyData(string slotName)
    {
        var data = new CollectibleSaveData
        {
            slotName = slotName
        };
        data.Normalize(slotName);
        return data;
    }

    private static CollectibleLevelSaveData FindLevelData(CollectibleSaveData data, string levelId)
    {
        if (data == null || data.levels == null)
        {
            return null;
        }

        for (var i = 0; i < data.levels.Count; i++)
        {
            var levelData = data.levels[i];
            if (levelData == null)
            {
                continue;
            }

            if (string.Equals(levelData.levelId, levelId, StringComparison.Ordinal))
            {
                return levelData;
            }
        }

        return null;
    }

    private static CollectibleLevelSaveData GetOrCreateLevelData(
        CollectibleSaveData data,
        string levelId,
        out bool createdLevelData)
    {
        createdLevelData = false;
        var existingLevelData = FindLevelData(data, levelId);
        if (existingLevelData != null)
        {
            return existingLevelData;
        }

        var newLevelData = new CollectibleLevelSaveData
        {
            levelId = levelId
        };
        newLevelData.Normalize();
        data.levels.Add(newLevelData);
        createdLevelData = true;
        return newLevelData;
    }

    private static bool TryNormalizeKeys(string levelId, string collectibleId, out string normalizedLevelId, out string normalizedCollectibleId)
    {
        normalizedLevelId = NormalizeKey(levelId);
        normalizedCollectibleId = NormalizeKey(collectibleId);
        return !string.IsNullOrWhiteSpace(normalizedLevelId) && !string.IsNullOrWhiteSpace(normalizedCollectibleId);
    }

    private static string NormalizeKey(string value)
    {
        return value?.Trim() ?? string.Empty;
    }

    private static string GetSlotFilePath(string slotName)
    {
        return Path.Combine(Application.persistentDataPath, SaveDirectoryName, $"{slotName}.json");
    }
}
