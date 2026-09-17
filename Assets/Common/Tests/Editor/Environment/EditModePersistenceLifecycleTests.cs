using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class EditModePersistenceLifecycleTests
{
    [TestCase("Assets/Common/Prefabs/Environment/SolidMovingPlatform.prefab")]
    [TestCase("Assets/Common/Prefabs/Environment/SolidMovingPlatform_Vertical.prefab")]
    public void SolidMovingPlatformEditModeLifecycleDoesNotModifyPrefabContents(string prefabPath)
    {
        AssertLifecycleDoesNotModifyPersistentState(prefabPath, typeof(SolidMovingPlatform));
    }

    [Test]
    public void SolidMovingPlatformDoesNotRetainDelayedEditorRebuildInfrastructure()
    {
        var platformType = typeof(SolidMovingPlatform);
        Assert.That(platformType.GetField("editorRebuildQueued", BindingFlags.Instance | BindingFlags.NonPublic), Is.Null);
        Assert.That(platformType.GetMethod("QueueEditorRebuild", BindingFlags.Instance | BindingFlags.NonPublic), Is.Null);
        Assert.That(platformType.GetMethod("PerformQueuedEditorRebuild", BindingFlags.Instance | BindingFlags.NonPublic), Is.Null);
    }

    [Test]
    public void CannonFacingEditModeLifecycleDoesNotModifyFacingRootTransform()
    {
        const string prefabPath = "Assets/Common/Prefabs/Devices/ProjectileCannon.prefab";
        var prefabRoot = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            var controller = prefabRoot.GetComponentInChildren<CannonFacingController>(true);
            Assert.That(controller, Is.Not.Null);
            var facingRoot = controller.transform.Find("FacingRoot");
            Assert.That(facingRoot, Is.Not.Null);
            var beforeScale = facingRoot.localScale;
            var beforeState = CapturePersistentState(prefabRoot);

            InvokeLifecycleCallback(controller, "Awake");
            InvokeLifecycleCallback(controller, "OnEnable");
            InvokeLifecycleCallback(controller, "OnValidate");

            Assert.That(facingRoot.localScale, Is.EqualTo(beforeScale));
            Assert.That(CapturePersistentState(prefabRoot), Is.EqualTo(beforeState));
            Assert.That(prefabRoot.scene.isDirty, Is.False);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(prefabRoot);
        }
    }

    [TestCase("Assets/Common/Prefabs/Rendering/SpriteCropFeather.prefab", typeof(SpriteCropFeather))]
    [TestCase("Assets/Common/Prefabs/Effects/TyndallLightShaft.prefab", typeof(TyndallLightShaft))]
    public void RenderingEffectEditModeLifecycleDoesNotModifyPersistentState(string prefabPath, Type componentType)
    {
        AssertLifecycleDoesNotModifyPersistentState(prefabPath, componentType);
    }

    [Test]
    public void RendererEffectOriginalStateCachesAreNotSerialized()
    {
        AssertFieldIsNotSerialized(typeof(GoldenHighlightSpriteRenderer), "originalSharedMaterial");
        AssertFieldIsNotSerialized(typeof(GoldenHighlightSpriteRenderer), "originalStateCaptured");
        AssertFieldIsNotSerialized(typeof(SpriteColorOverlay), "originalSharedMaterial");
        AssertFieldIsNotSerialized(typeof(SpriteColorOverlay), "originalStateCaptured");
        AssertFieldIsNotSerialized(typeof(SpriteCropFeather), "originalSharedMaterial");
        AssertFieldIsNotSerialized(typeof(SpriteCropFeather), "originalStateCaptured");
    }

    [TestCase(typeof(GoldenHighlightSpriteRenderer), "highlightMaterial")]
    [TestCase(typeof(SpriteColorOverlay), "overlayMaterial")]
    public void RendererEffectsWithoutPrefabDoNotAutoAssignConfiguredMaterialInEditMode(Type componentType, string materialFieldName)
    {
        var root = new GameObject(componentType.Name);
        var originalMaterial = CreateTemporaryMaterial();
        var configuredMaterial = CreateTemporaryMaterial();
        try
        {
            var renderer = root.AddComponent<SpriteRenderer>();
            renderer.sharedMaterial = originalMaterial;
            var effect = root.AddComponent(componentType);
            var serializedEffect = new SerializedObject(effect);
            serializedEffect.FindProperty(materialFieldName).objectReferenceValue = configuredMaterial;
            serializedEffect.ApplyModifiedPropertiesWithoutUndo();
            serializedEffect.Update();
            serializedEffect.FindProperty("targetRenderer").objectReferenceValue = null;
            serializedEffect.ApplyModifiedPropertiesWithoutUndo();

            InvokeLifecycleCallback(effect, "OnEnable");
            InvokeLifecycleCallback(effect, "OnValidate");

            Assert.That(renderer.sharedMaterial, Is.EqualTo(originalMaterial),
                $"{componentType.Name} must not automatically apply its configured material in Edit Mode.");
            Assert.That(new SerializedObject(effect).FindProperty("targetRenderer").objectReferenceValue, Is.Null,
                $"{componentType.Name} must not automatically write a missing target renderer reference in Edit Mode.");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
            UnityEngine.Object.DestroyImmediate(originalMaterial);
            UnityEngine.Object.DestroyImmediate(configuredMaterial);
        }
    }

    [TestCase("Assets/Common/Prefabs/Devices/ProjectileCannon.prefab", typeof(CannonFuseController))]
    [TestCase("Assets/Common/Prefabs/Effects/FuseBurnEffect.prefab", typeof(FuseBurnEffect))]
    [TestCase("Assets/Common/Prefabs/Environment/CloudPlatform.prefab", typeof(CloudPlatform))]
    [TestCase("Assets/Common/Prefabs/Interactables/Door.prefab", typeof(KeyDoor))]
    [TestCase("Assets/Common/Prefabs/LevelFlow/LevelEntryDoor.prefab", typeof(LevelEntryDoorDisplay))]
    [TestCase("Assets/Common/Prefabs/Interactables/Key.prefab", typeof(KeyPickup))]
    [TestCase("Assets/Common/Prefabs/Interactables/UsedKey.prefab", typeof(UsedKeyDrop))]
    [TestCase("Assets/Common/Prefabs/Environment/DeadlySurface.prefab", typeof(DeadlySurface))]
    public void CandidateComponentEditModeLifecycleDoesNotModifyPersistentState(string prefabPath, Type componentType)
    {
        AssertLifecycleDoesNotModifyPersistentState(prefabPath, componentType);
    }

    private static void AssertLifecycleDoesNotModifyPersistentState(string prefabPath, Type componentType)
    {
        var prefabRoot = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            var component = prefabRoot.GetComponentInChildren(componentType, true);
            Assert.That(component, Is.Not.Null, $"Missing {componentType.Name} in {prefabPath}.");
            var beforeState = CapturePersistentState(prefabRoot);

            if (componentType.IsDefined(typeof(ExecuteAlways), true))
            {
                InvokeLifecycleCallback(component, "Awake");
                InvokeLifecycleCallback(component, "OnEnable");
            }

            InvokeLifecycleCallback(component, "OnValidate");
            InvokeLifecycleCallback(component, "LateUpdate");

            Assert.That(CapturePersistentState(prefabRoot), Is.EqualTo(beforeState),
                $"{componentType.Name} Edit Mode lifecycle changed persistent prefab contents.");
            Assert.That(prefabRoot.scene.isDirty, Is.False,
                $"{componentType.Name} Edit Mode lifecycle dirtied prefab contents.");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(prefabRoot);
        }
    }

    private static void InvokeLifecycleCallback(Component component, string methodName)
    {
        var method = component.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
        method?.Invoke(component, null);
    }

    private static string[] CapturePersistentState(GameObject root)
    {
        var state = new List<string>();
        CapturePersistentState(root.transform, root.name, state);
        return state.OrderBy(value => value, StringComparer.Ordinal).ToArray();
    }

    private static void CapturePersistentState(Transform current, string path, ICollection<string> state)
    {
        if ((current.gameObject.hideFlags & HideFlags.DontSaveInEditor) != 0)
        {
            return;
        }

        foreach (var component in current.GetComponents<Component>())
        {
            if (component != null)
            {
                state.Add($"{path}:{component.GetType().FullName}:{EditorJsonUtility.ToJson(component)}");
            }
        }

        for (var index = 0; index < current.childCount; index++)
        {
            var child = current.GetChild(index);
            CapturePersistentState(child, $"{path}/{child.name}[{index}]", state);
        }
    }

    private static void AssertFieldIsNotSerialized(Type componentType, string fieldName)
    {
        var field = componentType.GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(field, Is.Not.Null, $"Missing {componentType.Name}.{fieldName}.");
        Assert.That(field.IsDefined(typeof(SerializeField), false), Is.False,
            $"{componentType.Name}.{fieldName} must remain a non-serialized runtime cache.");
    }

    private static Material CreateTemporaryMaterial()
    {
        var shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Lit-Default") ??
                     Shader.Find("Sprites/Default") ??
                     Shader.Find("Hidden/InternalErrorShader");
        Assert.That(shader, Is.Not.Null, "A temporary test material shader is required.");
        return new Material(shader);
    }
}
