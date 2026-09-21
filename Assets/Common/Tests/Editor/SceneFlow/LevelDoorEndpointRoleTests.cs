using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class LevelDoorEndpointRoleTests
{
    [TestCase(DoorEndpointRole.Entry, "world3_phase_entry")]
    [TestCase(DoorEndpointRole.Exit, "world3_phase_exit")]
    public void GeneratedDoorIdUsesMapIdAndEndpointRole(DoorEndpointRole role, string expectedId)
    {
        var generated = LevelDoor.TryGetGeneratedDoorId(" world3_phase ", role, out var doorId);

        Assert.That(generated, Is.True);
        Assert.That(doorId, Is.EqualTo(expectedId));
    }

    [Test]
    public void CustomRoleDoesNotGenerateDoorId()
    {
        var generated = LevelDoor.TryGetGeneratedDoorId("world3_phase", DoorEndpointRole.Custom, out var doorId);

        Assert.That(generated, Is.False);
        Assert.That(doorId, Is.Empty);
    }

    [Test]
    public void EmptyMapIdDoesNotGenerateDoorId()
    {
        var generated = LevelDoor.TryGetGeneratedDoorId(" ", DoorEndpointRole.Entry, out var doorId);

        Assert.That(generated, Is.False);
        Assert.That(doorId, Is.Empty);
    }

    [TestCase("Assets/Common/Prefabs/LevelFlow/LevelEntryDoor.prefab", DoorIdGenerationKind.LevelEntryDoor)]
    [TestCase("Assets/Common/Prefabs/LevelFlow/World2-Level-Door.prefab", DoorIdGenerationKind.WorldLevelDoor)]
    [TestCase("Assets/Common/Prefabs/LevelFlow/World3-Level-Door.prefab", DoorIdGenerationKind.WorldLevelDoor)]
    [TestCase("Assets/Common/Prefabs/LevelFlow/WorldDoor.prefab", DoorIdGenerationKind.WorldDoor)]
    [TestCase("Assets/Common/Prefabs/LevelFlow/WorldExitDoor.prefab", DoorIdGenerationKind.WorldExitDoor)]
    public void PrefabUsesExpectedDoorIdGenerationKind(string prefabPath, DoorIdGenerationKind expectedKind)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        Assert.That(prefab, Is.Not.Null, $"Missing prefab at '{prefabPath}'.");

        var instance = PrefabUtility.InstantiatePrefab(prefab) as GameObject;
        try
        {
            var door = instance.GetComponentInChildren<LevelDoor>(true);
            Assert.That(door, Is.Not.Null, $"Prefab '{prefabPath}' has no LevelDoor.");
            Assert.That(DoorIdGenerationPolicy.GetKind(door), Is.EqualTo(expectedKind));
        }
        finally
        {
            Object.DestroyImmediate(instance);
        }
    }

    [Test]
    public void WorldDoorFormatUsesWorldPrefix()
    {
        var generated = LevelDoor.TryGetGeneratedDoorId("world3", DoorEndpointRole.Exit, out var doorId);

        Assert.That(generated, Is.True);
        Assert.That(doorId, Is.EqualTo("world3_exit"));
    }
}
