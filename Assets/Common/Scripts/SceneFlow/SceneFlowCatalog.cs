using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

[Serializable]
public sealed class MainEntryDefinition
{
    [SerializeField] private string mapId;
    [SerializeField] private SceneReference scenePath = new();

    public string MapId => mapId;
    public string ScenePath => scenePath?.ScenePath ?? string.Empty;

    internal void Normalize()
    {
        mapId = NormalizeValue(mapId);
        scenePath?.Normalize();
    }

    private static string NormalizeValue(string value)
    {
        return value?.Trim() ?? string.Empty;
    }
}

[Serializable]
public sealed class WorldDefinition
{
    [SerializeField] private int worldId;
    [SerializeField] private string mapId;
    [SerializeField] private SceneReference scenePath = new();
    [SerializeField] private List<LevelDefinition> levels = new();

    public int WorldId => worldId;
    public string MapId => mapId;
    public string ScenePath => scenePath?.ScenePath ?? string.Empty;
    public IReadOnlyList<LevelDefinition> Levels => levels;

    internal void Normalize()
    {
        mapId = NormalizeValue(mapId);
        scenePath?.Normalize();
        for (var i = 0; i < levels.Count; i++)
        {
            levels[i]?.Normalize();
        }
    }

    private static string NormalizeValue(string value)
    {
        return value?.Trim() ?? string.Empty;
    }
}

[Serializable]
public sealed class LevelDefinition
{
    [SerializeField] private string mapId;
    [SerializeField] private SceneReference scenePath = new();
    [SerializeField] private string title;
    [SerializeField] private Sprite icon;
    [SerializeField] private bool unlockedByDefault;

    public string MapId => mapId;
    public string ScenePath => scenePath?.ScenePath ?? string.Empty;
    public string Title => title;
    public Sprite Icon => icon;
    public bool UnlockedByDefault => unlockedByDefault;

    internal void Normalize()
    {
        mapId = NormalizeValue(mapId);
        scenePath?.Normalize();
        title = NormalizeValue(title);
    }

    private static string NormalizeValue(string value)
    {
        return value?.Trim() ?? string.Empty;
    }
}

public sealed class MapDefinition
{
    internal MapDefinition(
        string mapId,
        MapType mapType,
        string scenePath,
        int worldId = 0,
        string title = "",
        Sprite icon = null,
        bool unlockedByDefault = false)
    {
        MapId = mapId ?? string.Empty;
        MapType = mapType;
        ScenePath = scenePath ?? string.Empty;
        WorldId = worldId;
        Title = title ?? string.Empty;
        Icon = icon;
        UnlockedByDefault = unlockedByDefault;
    }

    public string MapId { get; }
    public MapType MapType { get; }
    public string ScenePath { get; }
    public int WorldId { get; }
    public string Title { get; }
    public Sprite Icon { get; }
    public bool UnlockedByDefault { get; }
}

[CreateAssetMenu(menuName = "Braid Replica/Scene Flow/Scene Flow Catalog", fileName = "SceneFlowCatalog")]
public sealed class SceneFlowCatalog : ScriptableObject
{
    public const string DefaultResourcePath = "SceneFlow/SceneFlowCatalog";

    [SerializeField] private MainEntryDefinition mainEntry = new();
    [SerializeField] private List<WorldDefinition> worlds = new();

    private readonly List<MapDefinition> maps = new();
    private readonly Dictionary<string, MapDefinition> mapsById = new(StringComparer.Ordinal);
    private readonly Dictionary<string, MapDefinition> mapsByScenePath = new(StringComparer.Ordinal);
    private readonly Dictionary<int, MapDefinition> worldsById = new();
    private bool runtimeIndexIsBuilt;

    public MainEntryDefinition MainEntry => mainEntry;
    public IReadOnlyList<WorldDefinition> Worlds => worlds;
    public IReadOnlyList<MapDefinition> Maps
    {
        get
        {
            EnsureRuntimeIndex();
            return maps;
        }
    }

    public static SceneFlowCatalog LoadDefault()
    {
        return Resources.Load<SceneFlowCatalog>(DefaultResourcePath);
    }

    public bool TryGetMap(string mapId, out MapDefinition definition)
    {
        EnsureRuntimeIndex();
        return mapsById.TryGetValue(NormalizeId(mapId), out definition);
    }

    public bool TryGetMapForScene(Scene scene, out MapDefinition definition)
    {
        return TryGetMapForScenePath(scene.path, out definition);
    }

    public bool TryGetMapForScenePath(string scenePath, out MapDefinition definition)
    {
        EnsureRuntimeIndex();
        return mapsByScenePath.TryGetValue(NormalizeId(scenePath), out definition);
    }

    public bool TryGetMainEntry(out MapDefinition definition)
    {
        EnsureRuntimeIndex();
        if (mainEntry != null && mapsById.TryGetValue(mainEntry.MapId, out definition) && definition.MapType == MapType.MainEntry)
        {
            return true;
        }

        definition = null;
        return false;
    }

    public bool TryGetWorld(int worldId, out MapDefinition definition)
    {
        EnsureRuntimeIndex();
        if (worldId > 0 && worldsById.TryGetValue(worldId, out definition))
        {
            return true;
        }

        definition = null;
        return false;
    }

    private void OnEnable()
    {
        InvalidateRuntimeIndex();
    }

    private void OnValidate()
    {
        mainEntry?.Normalize();
        for (var i = 0; i < worlds.Count; i++)
        {
            worlds[i]?.Normalize();
        }

        InvalidateRuntimeIndex();
    }

    private void EnsureRuntimeIndex()
    {
        if (runtimeIndexIsBuilt)
        {
            return;
        }

        maps.Clear();
        mapsById.Clear();
        mapsByScenePath.Clear();
        worldsById.Clear();

        if (mainEntry != null)
        {
            AddMap(new MapDefinition(mainEntry.MapId, MapType.MainEntry, mainEntry.ScenePath));
        }

        for (var worldIndex = 0; worldIndex < worlds.Count; worldIndex++)
        {
            var world = worlds[worldIndex];
            if (world == null)
            {
                continue;
            }

            var worldMap = new MapDefinition(world.MapId, MapType.World, world.ScenePath, world.WorldId);
            AddMap(worldMap);
            if (world.WorldId > 0 && !worldsById.ContainsKey(world.WorldId))
            {
                worldsById.Add(world.WorldId, worldMap);
            }

            var levels = world.Levels;
            for (var levelIndex = 0; levelIndex < levels.Count; levelIndex++)
            {
                var level = levels[levelIndex];
                if (level == null)
                {
                    continue;
                }

                AddMap(new MapDefinition(
                    level.MapId,
                    MapType.Level,
                    level.ScenePath,
                    world.WorldId,
                    level.Title,
                    level.Icon,
                    level.UnlockedByDefault));
            }
        }

        runtimeIndexIsBuilt = true;
    }

    private void AddMap(MapDefinition definition)
    {
        maps.Add(definition);
        if (!string.IsNullOrEmpty(definition.MapId) && !mapsById.ContainsKey(definition.MapId))
        {
            mapsById.Add(definition.MapId, definition);
        }

        if (!string.IsNullOrEmpty(definition.ScenePath) && !mapsByScenePath.ContainsKey(definition.ScenePath))
        {
            mapsByScenePath.Add(definition.ScenePath, definition);
        }
    }

    private void InvalidateRuntimeIndex()
    {
        runtimeIndexIsBuilt = false;
    }

    private static string NormalizeId(string value)
    {
        return value?.Trim() ?? string.Empty;
    }
}
