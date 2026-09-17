using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class ProceduralEnvironmentLifecycleTests
{
    private static readonly Type[] GeneratorTypes =
    {
        typeof(VariableWidthOneWayPlatform),
        typeof(VariableWidthDeadlySurface),
        typeof(VariableHeightLadder),
        typeof(VariableWidthFence),
        typeof(VariableWidthWideFence)
    };

    [Test]
    public void GeneratorsDoNotRetainDelayedEditorRebuildInfrastructure()
    {
        foreach (var generatorType in GeneratorTypes)
        {
            Assert.That(
                generatorType.GetField("editorRebuildQueued", BindingFlags.Instance | BindingFlags.NonPublic),
                Is.Null,
                $"{generatorType.Name} must not retain an Edit Mode rebuild queue.");
            Assert.That(
                generatorType.GetMethod("QueueEditorRebuild", BindingFlags.Instance | BindingFlags.NonPublic),
                Is.Null,
                $"{generatorType.Name} must not schedule Rebuild from a lifecycle callback.");
            Assert.That(
                generatorType.GetMethod("PerformQueuedEditorRebuild", BindingFlags.Instance | BindingFlags.NonPublic),
                Is.Null,
                $"{generatorType.Name} must not retain a delayed Rebuild callback.");
            Assert.That(
                generatorType.GetMethod("HandleEditorDelayCall", BindingFlags.Instance | BindingFlags.NonPublic),
                Is.Null,
                $"{generatorType.Name} must not retain a delayed Rebuild callback.");
            Assert.That(
                generatorType.GetMethod("RebuildQueuedEditorVisuals", BindingFlags.Instance | BindingFlags.NonPublic),
                Is.Null,
                $"{generatorType.Name} must not retain a delayed Rebuild callback.");
        }
    }

    [Test]
    public void EditModeLifecycleCallbacksDoNotModifyACleanGeneratorPrefab()
    {
        foreach (var generatorType in GeneratorTypes)
        {
            var prefabRoot = PrefabUtility.LoadPrefabContents(GetPrefabPath(generatorType));
            try
            {
                var generator = prefabRoot.GetComponentInChildren(generatorType, true);
                Assert.That(generator, Is.Not.Null, $"Missing {generatorType.Name} in its test prefab.");

                var beforeChildren = prefabRoot.GetComponentsInChildren<Transform>(true).Length;
                var beforeColliders = SerializeColliders(prefabRoot);

                InvokeLifecycleCallbackIfPresent(generator, "OnEnable");
                InvokeLifecycleCallbackIfPresent(generator, "OnValidate");

                Assert.That(prefabRoot.GetComponentsInChildren<Transform>(true).Length, Is.EqualTo(beforeChildren),
                    $"{generatorType.Name} lifecycle callbacks must not change generated hierarchy.");
                Assert.That(SerializeColliders(prefabRoot), Is.EqualTo(beforeColliders),
                    $"{generatorType.Name} lifecycle callbacks must not change collider data.");
                Assert.That(prefabRoot.scene.isDirty, Is.False,
                    $"{generatorType.Name} lifecycle callbacks must not dirty a clean prefab contents scene.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(prefabRoot);
            }
        }
    }

    [Test]
    public void AllGeneratorsHaveAnExplicitCustomInspector()
    {
        var expectedEditorTypes = new[]
        {
            typeof(VariableWidthOneWayPlatformEditor),
            typeof(VariableWidthDeadlySurfaceEditor),
            typeof(VariableHeightLadderEditor),
            typeof(VariableWidthFenceEditor),
            typeof(VariableWidthWideFenceEditor)
        };

        Assert.That(expectedEditorTypes, Has.Length.EqualTo(GeneratorTypes.Length));
        foreach (var editorType in expectedEditorTypes)
        {
            Assert.That(editorType.GetCustomAttributes(typeof(CustomEditor), false), Is.Not.Empty,
                $"{editorType.Name} must provide the explicit parameter-edit rebuild path.");
        }
    }

    private static void InvokeLifecycleCallbackIfPresent(Component component, string methodName)
    {
        var callback = component.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
        callback?.Invoke(component, null);
    }

    private static string GetPrefabPath(Type generatorType)
    {
        if (generatorType == typeof(VariableWidthOneWayPlatform))
        {
            return "Assets/Common/Prefabs/Environment/OneWayPlatform.prefab";
        }

        if (generatorType == typeof(VariableWidthDeadlySurface))
        {
            return "Assets/Common/Prefabs/Environment/VariableWidthDeadlySurface.prefab";
        }

        if (generatorType == typeof(VariableHeightLadder))
        {
            return "Assets/Common/Prefabs/Environment/Ladder.prefab";
        }

        if (generatorType == typeof(VariableWidthFence))
        {
            return "Assets/Common/Prefabs/Environment/Fence.prefab";
        }

        if (generatorType == typeof(VariableWidthWideFence))
        {
            return "Assets/Common/Prefabs/Environment/WideFence.prefab";
        }

        throw new ArgumentOutOfRangeException(nameof(generatorType), generatorType, null);
    }

    private static string[] SerializeColliders(GameObject root)
    {
        return root.GetComponentsInChildren<Collider2D>(true)
            .Select(EditorJsonUtility.ToJson)
            .OrderBy(json => json, StringComparer.Ordinal)
            .ToArray();
    }
}
