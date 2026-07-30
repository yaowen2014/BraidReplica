using System;
using UnityEngine;
using UnityEngine.Serialization;

[Serializable]
public sealed class FragmentDefinition
{
    [SerializeField] private string fragmentId;
    [SerializeField] private int worldId = 1;
    [FormerlySerializedAs("levelId")]
    [SerializeField] private string mapId;
    [FormerlySerializedAs("orderInLevel")]
    [SerializeField] private int orderInMap = 1;
    [SerializeField] private Sprite uncollectedSprite;
    [SerializeField] private Sprite collectedSprite;

    public string FragmentId => fragmentId?.Trim() ?? string.Empty;
    public int WorldId => worldId;
    public string MapId => mapId?.Trim() ?? string.Empty;
    public int OrderInMap => orderInMap;
    public Sprite UncollectedSprite => uncollectedSprite;
    public Sprite CollectedSprite => collectedSprite;

    public FragmentDefinition(
        string fragmentId,
        int worldId,
        string mapId,
        int orderInMap,
        Sprite uncollectedSprite,
        Sprite collectedSprite)
    {
        this.fragmentId = fragmentId?.Trim() ?? string.Empty;
        this.worldId = worldId;
        this.mapId = mapId?.Trim() ?? string.Empty;
        this.orderInMap = orderInMap;
        this.uncollectedSprite = uncollectedSprite;
        this.collectedSprite = collectedSprite;
    }

    public Sprite GetSprite(bool isCollected)
    {
        return isCollected ? collectedSprite : uncollectedSprite;
    }
}
