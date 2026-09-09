using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class FragmentCollectionCatalogTests
{
    [Test]
    public void ValidateDefinitionsAcceptsMapWithMatchingDerivedWorldId()
    {
        var catalog = CreateCatalogWithLevel("world3_level", 3);
        var collection = ScriptableObject.CreateInstance<FragmentCollection>();
        var sprite = CreateSprite();
        try
        {
            collection.ReplaceDefinitions(new[]
            {
                new FragmentDefinition("fragment_world3_001", 3, "world3_level", 1, sprite, sprite)
            });

            Assert.That(collection.ValidateDefinitions(catalog), Is.Empty);
        }
        finally
        {
            Object.DestroyImmediate(sprite.texture);
            Object.DestroyImmediate(sprite);
            Object.DestroyImmediate(collection);
            Object.DestroyImmediate(catalog);
        }
    }

    [Test]
    public void ValidateDefinitionsRejectsWorldIdThatDoesNotMatchCatalogMap()
    {
        var catalog = CreateCatalogWithLevel("world3_level", 3);
        var collection = ScriptableObject.CreateInstance<FragmentCollection>();
        var sprite = CreateSprite();
        try
        {
            collection.ReplaceDefinitions(new[]
            {
                new FragmentDefinition("fragment_world3_001", 2, "world3_level", 1, sprite, sprite)
            });

            Assert.That(
                collection.ValidateDefinitions(catalog),
                Has.Some.Contains("belongs to WorldId '3'"));
        }
        finally
        {
            Object.DestroyImmediate(sprite.texture);
            Object.DestroyImmediate(sprite);
            Object.DestroyImmediate(collection);
            Object.DestroyImmediate(catalog);
        }
    }

    [Test]
    public void ValidateDefinitionsRejectsMapThatIsNotInCatalog()
    {
        var catalog = CreateCatalogWithLevel("world3_level", 3);
        var collection = ScriptableObject.CreateInstance<FragmentCollection>();
        var sprite = CreateSprite();
        try
        {
            collection.ReplaceDefinitions(new[]
            {
                new FragmentDefinition("fragment_world3_001", 3, "missing_map", 1, sprite, sprite)
            });

            Assert.That(
                collection.ValidateDefinitions(catalog),
                Has.Some.Contains("references unknown MapId 'missing_map'"));
        }
        finally
        {
            Object.DestroyImmediate(sprite.texture);
            Object.DestroyImmediate(sprite);
            Object.DestroyImmediate(collection);
            Object.DestroyImmediate(catalog);
        }
    }

    private static SceneFlowCatalog CreateCatalogWithLevel(string mapId, int worldId)
    {
        var catalog = ScriptableObject.CreateInstance<SceneFlowCatalog>();
        var serializedCatalog = new SerializedObject(catalog);
        var worlds = serializedCatalog.FindProperty("worlds");
        worlds.arraySize = 1;
        var world = worlds.GetArrayElementAtIndex(0);
        world.FindPropertyRelative("worldId").intValue = worldId;
        world.FindPropertyRelative("mapId").stringValue = $"world{worldId}_entry";
        world.FindPropertyRelative("scenePath").FindPropertyRelative("scenePath").stringValue = $"Assets/Scenes/World{worldId}.unity";
        var levels = world.FindPropertyRelative("levels");
        levels.arraySize = 1;
        var level = levels.GetArrayElementAtIndex(0);
        level.FindPropertyRelative("mapId").stringValue = mapId;
        level.FindPropertyRelative("scenePath").FindPropertyRelative("scenePath").stringValue = $"Assets/Scenes/{mapId}.unity";
        serializedCatalog.ApplyModifiedPropertiesWithoutUndo();
        return catalog;
    }

    private static Sprite CreateSprite()
    {
        var texture = new Texture2D(1, 1);
        return Sprite.Create(texture, new Rect(0f, 0f, 1f, 1f), new Vector2(0.5f, 0.5f));
    }
}
