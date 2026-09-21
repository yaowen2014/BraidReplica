using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class SceneFlowNavigationTests
{
    [Test]
    public void MainEntryCanEnterWorld()
    {
        var main = CreateMap("main.entry", MapType.MainEntry);
        var world = CreateMap("world.forest", MapType.World);

        var isValid = SceneFlowNavigation.TryValidateTransition(main, world, SceneFlowEntryReason.Portal, out _);

        Assert.That(isValid, Is.True);
    }

    [Test]
    public void WorldCanReturnToMainEntryThroughDoor()
    {
        var world = CreateMap("world.forest", MapType.World, worldId: 1);
        var mainEntry = CreateMap("main.entry", MapType.MainEntry);

        var isValid = SceneFlowNavigation.TryValidateTransition(world, mainEntry, SceneFlowEntryReason.Door, out _);

        Assert.That(isValid, Is.True);
    }

    [Test]
    public void WorldCannotEnterMainEntryThroughPortal()
    {
        var world = CreateMap("world.forest", MapType.World, worldId: 1);
        var mainEntry = CreateMap("main.entry", MapType.MainEntry);

        var isValid = SceneFlowNavigation.TryValidateTransition(world, mainEntry, SceneFlowEntryReason.Portal, out _);

        Assert.That(isValid, Is.False);
    }

    [Test]
    public void LevelCanReturnToMainEntryThroughDoor()
    {
        var level = CreateMap("level.cave.01", MapType.Level, worldId: 1);
        var mainEntry = CreateMap("main.entry", MapType.MainEntry);

        var isValid = SceneFlowNavigation.TryValidateTransition(level, mainEntry, SceneFlowEntryReason.Door, out var error);

        Assert.That(isValid, Is.True, error);
    }

    [Test]
    public void LevelCannotEnterMainEntryThroughPortal()
    {
        var level = CreateMap("level.cave.01", MapType.Level, worldId: 1);
        var mainEntry = CreateMap("main.entry", MapType.MainEntry);

        var isValid = SceneFlowNavigation.TryValidateTransition(level, mainEntry, SceneFlowEntryReason.Portal, out _);

        Assert.That(isValid, Is.False);
    }

    [Test]
    public void WorldCannotEnterLevelFromAnotherWorld()
    {
        var world = CreateMap("world.forest", MapType.World, worldId: 1);
        var otherWorldLevel = CreateMap("level.cave.01", MapType.Level, worldId: 2);

        var isValid = SceneFlowNavigation.TryValidateTransition(world, otherWorldLevel, SceneFlowEntryReason.Portal, out _);

        Assert.That(isValid, Is.False);
    }

    [Test]
    public void LevelCanReturnOnlyToItsParentWorld()
    {
        var level = CreateMap("level.forest.01", MapType.Level, worldId: 1);
        var parentWorld = CreateMap("world.forest", MapType.World, worldId: 1);
        var anotherWorld = CreateMap("world.cave", MapType.World, worldId: 2);

        Assert.That(SceneFlowNavigation.TryValidateTransition(level, parentWorld, SceneFlowEntryReason.SystemMenu, out _), Is.True);
        Assert.That(SceneFlowNavigation.TryValidateTransition(level, anotherWorld, SceneFlowEntryReason.SystemMenu, out _), Is.False);
    }

    [Test]
    public void CatalogLooksUpMapByScenePath()
    {
        var catalog = ScriptableObject.CreateInstance<SceneFlowCatalog>();
        try
        {
            AddMap(catalog, "world.forest", MapType.World, "Assets/Scenes/WorldForest.unity", worldId: 1);

            var found = catalog.TryGetMapForScenePath("Assets/Scenes/WorldForest.unity", out var map);

            Assert.That(found, Is.True);
            Assert.That(map.MapId, Is.EqualTo("world.forest"));
        }
        finally
        {
            Object.DestroyImmediate(catalog);
        }
    }

    [Test]
    public void CatalogGetsMainEntryAsNewGameStart()
    {
        var catalog = ScriptableObject.CreateInstance<SceneFlowCatalog>();
        try
        {
            AddMap(catalog, "main.entry", MapType.MainEntry, "Assets/Scenes/MainEntry.unity");

            Assert.That(catalog.TryGetMainEntry(out var map), Is.True);
            Assert.That(map.MapId, Is.EqualTo("main.entry"));
            Assert.That(map.MapType, Is.EqualTo(MapType.MainEntry));
        }
        finally
        {
            Object.DestroyImmediate(catalog);
        }
    }

    [Test]
    public void CatalogGetsLevelWorldIdFromItsContainingWorld()
    {
        var catalog = ScriptableObject.CreateInstance<SceneFlowCatalog>();
        try
        {
            AddMap(catalog, "level.forest.01", MapType.Level, "Assets/Scenes/LevelForest01.unity", worldId: 3);

            Assert.That(catalog.TryGetMap("level.forest.01", out var map), Is.True);
            Assert.That(map.WorldId, Is.EqualTo(3));
            Assert.That(map.MapType, Is.EqualTo(MapType.Level));
        }
        finally
        {
            Object.DestroyImmediate(catalog);
        }
    }

    private static MapDefinition CreateMap(string mapId, MapType mapType, int worldId = 0)
    {
        var catalog = ScriptableObject.CreateInstance<SceneFlowCatalog>();
        try
        {
            AddMap(catalog, mapId, mapType, "Assets/Scenes/Test.unity", worldId);
            Assert.That(catalog.TryGetMap(mapId, out var map), Is.True);
            return map;
        }
        finally
        {
            // MapDefinition is a managed object and remains valid for the test after its host asset is destroyed.
            Object.DestroyImmediate(catalog);
        }
    }

    private static void AddMap(SceneFlowCatalog catalog, string mapId, MapType mapType, string scenePath, int worldId = 0)
    {
        var serializedCatalog = new SerializedObject(catalog);
        if (mapType == MapType.MainEntry)
        {
            var mainEntry = serializedCatalog.FindProperty("mainEntry");
            mainEntry.FindPropertyRelative("mapId").stringValue = mapId;
            SetScenePath(mainEntry.FindPropertyRelative("scenePath"), scenePath);
        }
        else if (mapType == MapType.World)
        {
            var worlds = serializedCatalog.FindProperty("worlds");
            worlds.arraySize++;
            var world = worlds.GetArrayElementAtIndex(worlds.arraySize - 1);
            world.FindPropertyRelative("worldId").intValue = worldId;
            world.FindPropertyRelative("mapId").stringValue = mapId;
            SetScenePath(world.FindPropertyRelative("scenePath"), scenePath);
        }
        else
        {
            var worlds = serializedCatalog.FindProperty("worlds");
            worlds.arraySize++;
            var world = worlds.GetArrayElementAtIndex(worlds.arraySize - 1);
            world.FindPropertyRelative("worldId").intValue = worldId;
            world.FindPropertyRelative("mapId").stringValue = $"world.{worldId}";
            SetScenePath(world.FindPropertyRelative("scenePath"), $"Assets/Scenes/World{worldId}.unity");

            var levels = world.FindPropertyRelative("levels");
            levels.arraySize++;
            var level = levels.GetArrayElementAtIndex(levels.arraySize - 1);
            level.FindPropertyRelative("mapId").stringValue = mapId;
            SetScenePath(level.FindPropertyRelative("scenePath"), scenePath);
            level.FindPropertyRelative("title").stringValue = mapId;
        }
        serializedCatalog.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetScenePath(SerializedProperty sceneReference, string scenePath)
    {
        sceneReference.FindPropertyRelative("scenePath").stringValue = scenePath;
    }
}
