using System;
using System.Collections.Generic;

[Serializable]
public sealed class FragmentSaveData
{
    public const int CurrentVersion = 1;

    public int version = CurrentVersion;
    public string slotName;
    public bool legacyMigrationCompleted;
    public List<string> collectedFragmentIds = new();

    public void Normalize(string normalizedSlotName)
    {
        version = Math.Max(version, CurrentVersion);
        slotName = normalizedSlotName ?? CollectibleSaveSlotContext.DefaultSlotName;
        collectedFragmentIds ??= new List<string>();

        var uniqueIds = new HashSet<string>(StringComparer.Ordinal);
        var normalizedIds = new List<string>(collectedFragmentIds.Count);
        for (var i = 0; i < collectedFragmentIds.Count; i++)
        {
            var fragmentId = collectedFragmentIds[i]?.Trim();
            if (string.IsNullOrWhiteSpace(fragmentId) || !uniqueIds.Add(fragmentId))
            {
                continue;
            }

            normalizedIds.Add(fragmentId);
        }

        collectedFragmentIds = normalizedIds;
    }
}

public readonly struct FragmentProgress
{
    public readonly int TotalCount;
    public readonly int CollectedCount;

    public float CompletionRatio => TotalCount <= 0 ? 0f : (float)CollectedCount / TotalCount;

    public FragmentProgress(int totalCount, int collectedCount)
    {
        TotalCount = totalCount;
        CollectedCount = collectedCount;
    }
}

public readonly struct FragmentStateChange
{
    public readonly string FragmentId;
    public readonly bool IsCollected;
    public readonly string SlotName;
    public readonly FragmentProgress GlobalProgress;
    public readonly FragmentProgress WorldProgress;
    public readonly FragmentProgress LevelProgress;

    public FragmentStateChange(
        string fragmentId,
        bool isCollected,
        string slotName,
        FragmentProgress globalProgress,
        FragmentProgress worldProgress,
        FragmentProgress levelProgress)
    {
        FragmentId = fragmentId;
        IsCollected = isCollected;
        SlotName = slotName;
        GlobalProgress = globalProgress;
        WorldProgress = worldProgress;
        LevelProgress = levelProgress;
    }
}
