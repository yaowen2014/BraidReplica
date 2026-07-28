using System;
using UnityEngine;

[Serializable]
public sealed class FragmentDefinition
{
    [SerializeField] private string fragmentId;
    [SerializeField] private int worldId = 1;
    [SerializeField] private int levelId = 1;
    [SerializeField] private int orderInLevel = 1;
    [SerializeField] private Sprite uncollectedSprite;
    [SerializeField] private Sprite collectedSprite;

    public string FragmentId => fragmentId?.Trim() ?? string.Empty;
    public int WorldId => worldId;
    public int LevelId => levelId;
    public int OrderInLevel => orderInLevel;
    public Sprite UncollectedSprite => uncollectedSprite;
    public Sprite CollectedSprite => collectedSprite;

    public FragmentDefinition(
        string fragmentId,
        int worldId,
        int levelId,
        int orderInLevel,
        Sprite uncollectedSprite,
        Sprite collectedSprite)
    {
        this.fragmentId = fragmentId?.Trim() ?? string.Empty;
        this.worldId = worldId;
        this.levelId = levelId;
        this.orderInLevel = orderInLevel;
        this.uncollectedSprite = uncollectedSprite;
        this.collectedSprite = collectedSprite;
    }

    public Sprite GetSprite(bool isCollected)
    {
        return isCollected ? collectedSprite : uncollectedSprite;
    }
}
