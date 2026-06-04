using System;
using System.Collections.Generic;

[Serializable]
public sealed class CollectibleSaveData
{
    public string slotName;
    public List<CollectibleLevelSaveData> levels = new();

    public void Normalize(string normalizedSlotName)
    {
        slotName = normalizedSlotName ?? CollectibleSaveSlotContext.DefaultSlotName;
        levels ??= new List<CollectibleLevelSaveData>();

        var normalizedLevels = new List<CollectibleLevelSaveData>(levels.Count);
        for (var i = 0; i < levels.Count; i++)
        {
            var level = levels[i] ?? new CollectibleLevelSaveData();
            level.Normalize();
            if (string.IsNullOrWhiteSpace(level.levelId))
            {
                continue;
            }

            normalizedLevels.Add(level);
        }

        levels = normalizedLevels;
    }
}

[Serializable]
public sealed class CollectibleLevelSaveData
{
    public string levelId;
    public List<string> collectedIds = new();

    public void Normalize()
    {
        levelId = levelId?.Trim() ?? string.Empty;
        collectedIds ??= new List<string>();

        var uniqueIds = new HashSet<string>(StringComparer.Ordinal);
        var normalizedIds = new List<string>(collectedIds.Count);
        for (var i = 0; i < collectedIds.Count; i++)
        {
            var collectibleId = collectedIds[i]?.Trim();
            if (string.IsNullOrWhiteSpace(collectibleId) || !uniqueIds.Add(collectibleId))
            {
                continue;
            }

            normalizedIds.Add(collectibleId);
        }

        collectedIds = normalizedIds;
    }
}
