using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class KeyDoorUsedKeyImmunityTests
{
    private const string UsedKeyPrefabPath = "Assets/Common/Prefabs/Interactables/UsedKey.prefab";
    private static readonly FieldInfo UsedKeyPrefabField = typeof(KeyDoor).GetField("usedKeyDropPrefab", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo UsedKeyImmunityField = typeof(KeyDoor).GetField("usedKeyDropIgnoresTimeRewind", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo UsedKeyInstanceField = typeof(KeyDoor).GetField("usedKeyDropInstance", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly MethodInfo SpawnUsedKeyMethod = typeof(KeyDoor).GetMethod("SpawnUsedKeyDrop", BindingFlags.Instance | BindingFlags.NonPublic);

    [Test]
    public void SpawnUsedKeyDrop_ImmuneKey_AddsIgnoreTimeRewindBeforeDrop()
    {
        var doorObject = new GameObject("ImmuneKeyDoorSpawnTest");
        UsedKeyDrop usedKey = null;
        try
        {
            doorObject.AddComponent<BoxCollider2D>();
            var door = doorObject.AddComponent<KeyDoor>();
            Configure(door, false);
            usedKey = Object.Instantiate(AssetDatabase.LoadAssetAtPath<UsedKeyDrop>(UsedKeyPrefabPath));
            UsedKeyInstanceField.SetValue(door, usedKey);

            SpawnUsedKeyMethod.Invoke(door, new object[] { Vector3.zero, true });

            Assert.That(usedKey.GetComponent<IgnoreTimeRewind>(), Is.Not.Null);
            Assert.That(usedKey.IsDropped, Is.True);
        }
        finally
        {
            if (usedKey != null) Object.DestroyImmediate(usedKey.gameObject);
            Object.DestroyImmediate(doorObject);
        }
    }

    [Test]
    public void Create_ImmuneUsedKeyRecipe_DoesNotMaterializeARewindableUsedKey()
    {
        var doorObject = new GameObject("ImmuneKeyDoorTest");
        RewindEntity rebuilt = null;
        try
        {
            doorObject.AddComponent<BoxCollider2D>();
            var door = doorObject.AddComponent<KeyDoor>();
            Configure(door, true);

            rebuilt = door.Create(new RebuildRecipe("test-used-key", "UsedKey", 1, 0, 1));

            Assert.That(rebuilt, Is.Null);
        }
        finally
        {
            if (rebuilt != null) Object.DestroyImmediate(rebuilt.gameObject);
            Object.DestroyImmediate(doorObject);
        }
    }

    [Test]
    public void Create_NormalUsedKeyRecipe_DoesNotAddIgnoreTimeRewind()
    {
        var doorObject = new GameObject("NormalKeyDoorTest");
        RewindEntity rebuilt = null;
        try
        {
            doorObject.AddComponent<BoxCollider2D>();
            var door = doorObject.AddComponent<KeyDoor>();
            Configure(door, false);

            rebuilt = door.Create(new RebuildRecipe("test-used-key", "UsedKey", 1, 0, 1));

            Assert.That(rebuilt, Is.Not.Null);
            Assert.That(rebuilt.GetComponent<IgnoreTimeRewind>(), Is.Null);
        }
        finally
        {
            if (rebuilt != null) Object.DestroyImmediate(rebuilt.gameObject);
            Object.DestroyImmediate(doorObject);
        }
    }

    private static void Configure(KeyDoor door, bool immune)
    {
        Assert.That(UsedKeyPrefabField, Is.Not.Null);
        Assert.That(UsedKeyImmunityField, Is.Not.Null);
        Assert.That(UsedKeyInstanceField, Is.Not.Null);
        Assert.That(SpawnUsedKeyMethod, Is.Not.Null);
        var prefab = AssetDatabase.LoadAssetAtPath<UsedKeyDrop>(UsedKeyPrefabPath);
        Assert.That(prefab, Is.Not.Null);
        UsedKeyPrefabField.SetValue(door, prefab);
        UsedKeyImmunityField.SetValue(door, immune);
    }
}
