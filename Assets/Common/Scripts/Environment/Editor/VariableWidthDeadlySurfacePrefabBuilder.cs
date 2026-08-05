using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class VariableWidthDeadlySurfacePrefabBuilder
{
    private const string SourcePrefabPath = "Assets/Common/Prefabs/Environment/DeadlySurface.prefab";
    private const string OutputPrefabPath = "Assets/Common/Prefabs/Environment/VariableWidthDeadlySurface.prefab";
    private const string SpikesSpritePath = "Assets/Images/Environment/DeadlySurface/SpikesSprite.png";

    [MenuItem("Tools/Environment/Build Or Rebuild Variable Width Deadly Surface")]
    public static void BuildOrRebuild()
    {
        var sourcePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SourcePrefabPath);
        if (sourcePrefab == null)
        {
            throw new MissingReferenceException($"Missing source prefab at '{SourcePrefabPath}'.");
        }

        var leftSprite = LoadSprite("SpikesSprite_Left");
        var middleSprite = LoadSprite("SpikesSprite_Big");
        var rightSprite = LoadSprite("SpikesSprite_Right");
        if (leftSprite == null || middleSprite == null || rightSprite == null)
        {
            throw new MissingReferenceException("The SpikesSprite atlas is missing one or more required slices.");
        }

        var previewScene = EditorSceneManager.NewPreviewScene();
        GameObject instance = null;

        try
        {
            // A preview scene is isolated from the user's open scenes, unlike
            // NewScene(..., Single). Instantiating here retains the source-prefab
            // connection so SaveAsPrefabAsset produces a prefab variant.
            instance = PrefabUtility.InstantiatePrefab(sourcePrefab, previewScene) as GameObject;
            if (instance == null)
            {
                throw new InvalidOperationException("Failed to instantiate the DeadlySurface source prefab in the preview scene.");
            }

            instance.name = "VariableWidthDeadlySurface";
            var rootScale = instance.transform.localScale;
            rootScale.y = 1f;
            instance.transform.localScale = rootScale;

            var legacyVisual = instance.transform.Find("Visual");
            if (legacyVisual != null)
            {
                legacyVisual.gameObject.SetActive(false);
            }

            var visualRoot = instance.transform.Find("VisualRoot");
            if (visualRoot == null)
            {
                visualRoot = new GameObject("VisualRoot").transform;
                visualRoot.SetParent(instance.transform, false);
            }

            var variableWidth = instance.GetComponent<VariableWidthDeadlySurface>();
            if (variableWidth == null)
            {
                variableWidth = instance.AddComponent<VariableWidthDeadlySurface>();
            }

            var surfaceCollider = instance.GetComponent<BoxCollider2D>();
            var killZone = instance.transform.Find("KillZone")?.GetComponent<BoxCollider2D>();
            var visualStyleSource = legacyVisual != null ? legacyVisual.GetComponent<SpriteRenderer>() : null;
            if (surfaceCollider == null || killZone == null || visualStyleSource == null)
            {
                throw new MissingReferenceException("The DeadlySurface source prefab is missing its collider or visual references.");
            }

            // This variant kills through its child KillZone without physically blocking characters.
            surfaceCollider.enabled = false;

            // Keep every SpriteRenderer in this variant neutral, including the disabled
            // legacy renderer retained as the source for material and sorting settings.
            visualStyleSource.color = Color.white;

            var serializedComponent = new SerializedObject(variableWidth);
            serializedComponent.FindProperty("width").floatValue = 5f;
            serializedComponent.FindProperty("middleOverlap").floatValue = 0.5f;
            serializedComponent.FindProperty("randomFlipMiddle").boolValue = true;
            serializedComponent.FindProperty("randomSeed").intValue = 134;
            serializedComponent.FindProperty("surfaceCollider").objectReferenceValue = surfaceCollider;
            serializedComponent.FindProperty("killZone").objectReferenceValue = killZone;
            serializedComponent.FindProperty("visualRoot").objectReferenceValue = visualRoot;
            serializedComponent.FindProperty("visualStyleSource").objectReferenceValue = visualStyleSource;
            serializedComponent.FindProperty("leftSprite").objectReferenceValue = leftSprite;
            serializedComponent.FindProperty("middleSprite").objectReferenceValue = middleSprite;
            serializedComponent.FindProperty("rightSprite").objectReferenceValue = rightSprite;
            serializedComponent.ApplyModifiedPropertiesWithoutUndo();

            variableWidth.Rebuild();
            PrefabUtility.SaveAsPrefabAsset(instance, OutputPrefabPath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[VariableWidthDeadlySurface] Built '{OutputPrefabPath}'.");
        }
        finally
        {
            if (previewScene.IsValid())
            {
                EditorSceneManager.ClosePreviewScene(previewScene);
            }
        }
    }

    private static Sprite LoadSprite(string spriteName)
    {
        return AssetDatabase.LoadAllAssetsAtPath(SpikesSpritePath)
            .OfType<Sprite>()
            .FirstOrDefault(sprite => sprite.name == spriteName);
    }
}
