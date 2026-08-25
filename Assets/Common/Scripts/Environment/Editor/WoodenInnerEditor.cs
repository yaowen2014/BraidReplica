using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[CustomEditor(typeof(WoodenInner))]
public sealed class WoodenInnerEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        EditorGUILayout.PropertyField(serializedObject.FindProperty("widthPixels"), new GUIContent("Width (Pixels)"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("heightPixels"), new GUIContent("Height (Pixels)"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("fragmentWidthPixels"), new GUIContent("Fragment Width (Pixels)"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("fragmentColor"), new GUIContent("Fragment Color"));
        EditorGUILayout.Space();
        EditorGUILayout.PropertyField(serializedObject.FindProperty("minimumHorizontalOverlapPixels"), new GUIContent("Min Horizontal Overlap (Pixels)"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("maximumHorizontalOverlapPixels"), new GUIContent("Max Horizontal Overlap (Pixels)"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("generatedFragmentsRoot"));
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Generated visual size", $"{WoodenInner.PixelsPerUnit:0} pixels per world unit");
        EditorGUILayout.PropertyField(serializedObject.FindProperty("lastGenerationSeed"), new GUIContent("Last Generation Seed"));
        serializedObject.ApplyModifiedProperties();

        var hasValidOverlapRange = targets
            .OfType<WoodenInner>()
            .All(HasValidOverlapRange);
        if (!hasValidOverlapRange)
        {
            EditorGUILayout.HelpBox(
                "Horizontal overlap must satisfy 0 <= Min <= Max < Fragment Width.",
                MessageType.Error);
        }

        using (new EditorGUI.DisabledScope(Application.isPlaying || !hasValidOverlapRange))
        {
            if (GUILayout.Button("Generate Wooden Inner"))
            {
                foreach (var currentTarget in targets)
                {
                    var woodenInner = (WoodenInner)currentTarget;
                    Undo.RegisterFullObjectHierarchyUndo(woodenInner.gameObject, "Generate Wooden Inner");
                    WoodenInnerEditorUtility.Generate(woodenInner);
                    EditorUtility.SetDirty(woodenInner);
                    EditorUtility.SetDirty(woodenInner.gameObject);
                }
            }
        }
    }

    private static bool HasValidOverlapRange(WoodenInner woodenInner)
    {
        return woodenInner.MinimumHorizontalOverlapPixels >= 0 &&
               woodenInner.MaximumHorizontalOverlapPixels >= woodenInner.MinimumHorizontalOverlapPixels &&
               woodenInner.MaximumHorizontalOverlapPixels < woodenInner.FragmentWidthPixels;
    }
}

public static class WoodenInnerEditorUtility
{
    private const string SourceTexturePath = "Assets/Images/Maps/World3/World3MapSprite.png";
    private const string SourceSpriteName = "World3MapSprite_WoodenInner";
    private const string GeneratedSpriteLibrariesDirectory = "Assets/Common/Prefabs/Environment/GeneratedSpriteLibraries";
    private const int SourceSpriteX = 265;
    private const int SourceSpriteY = 3029;
    private const int SourceSpriteWidth = 86;
    private const int SourceSpriteHeight = 578;
    private const int SliceX = 267;
    private const int MinimumSliceY = 3030;
    private const int MaximumSliceYExclusive = 3607;
    private const string FragmentRootName = "GeneratedFragments";

    public static void Generate(WoodenInner woodenInner)
    {
        if (woodenInner == null)
        {
            throw new ArgumentNullException(nameof(woodenInner));
        }

        var sourceSprite = LoadSourceSprite();
        ValidateDimensions(woodenInner, sourceSprite);

        var library = GetOrCreateSpriteLibrary(woodenInner);
        var generatedRoot = woodenInner.EnsureGeneratedFragmentsRoot();
        ClearGeneratedFragments(generatedRoot);
        ClearGeneratedSprites(library);

        var seed = UnityEngine.Random.Range(int.MinValue, int.MaxValue);
        var random = new System.Random(seed);
        var widthCursorPixels = 0;
        var fragmentIndex = 0;
        while (widthCursorPixels < woodenInner.WidthPixels)
        {
            var widthPixels = Mathf.Min(woodenInner.FragmentWidthPixels, woodenInner.WidthPixels - widthCursorPixels);
            var sprite = CreateRandomFragmentSprite(sourceSprite, woodenInner.HeightPixels, widthPixels, random, fragmentIndex);
            AssetDatabase.AddObjectToAsset(sprite, library);

            var fragment = new GameObject($"Fragment_{fragmentIndex + 1:00}");
            Undo.RegisterCreatedObjectUndo(fragment, "Create Wooden Inner Fragment");
            fragment.transform.SetParent(generatedRoot, false);
            fragment.transform.localPosition = new Vector3(
                (widthCursorPixels + widthPixels * 0.5f - woodenInner.WidthPixels * 0.5f) / WoodenInner.PixelsPerUnit,
                0f,
                0f);

            var renderer = fragment.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.color = woodenInner.FragmentColor;
            renderer.sortingLayerName = "Back";
            renderer.sortingOrder = fragmentIndex;

            if (widthCursorPixels + widthPixels < woodenInner.WidthPixels)
            {
                var overlapPixels = random.Next(
                    woodenInner.MinimumHorizontalOverlapPixels,
                    woodenInner.MaximumHorizontalOverlapPixels + 1);
                widthCursorPixels += widthPixels - overlapPixels;
            }
            else
            {
                widthCursorPixels += widthPixels;
            }

            fragmentIndex++;
        }

        woodenInner.SetLastGenerationSeed(seed);
        EditorUtility.SetDirty(library);
        EditorUtility.SetDirty(woodenInner);
        EditorUtility.SetDirty(woodenInner.gameObject);
        AssetDatabase.SaveAssets();
    }

    [MenuItem("Tools/Environment/Wooden Inner/Repair Legacy Fragments In Open Scenes")]
    private static void RepairLegacyFragmentsInOpenScenes()
    {
        var openWoodenInners = SceneManager.GetAllScenes()
            .Where(scene => scene.isLoaded)
            .SelectMany(scene => scene.GetRootGameObjects())
            .SelectMany(root => root.GetComponentsInChildren<WoodenInner>(true))
            .ToArray();

        if (openWoodenInners.Any(woodenInner => string.IsNullOrEmpty(woodenInner.gameObject.scene.path)))
        {
            EditorUtility.DisplayDialog(
                "Wooden Inner Repair",
                "Save every open scene containing a Wooden Inner before running the repair, so each instance receives a persistent Sprite library.",
                "OK");
            return;
        }

        var legacyTargets = openWoodenInners
            .Where(NeedsLegacyRepair)
            .ToArray();

        if (legacyTargets.Length == 0)
        {
            EditorUtility.DisplayDialog("Wooden Inner Repair", "No legacy Wooden Inner fragments were found in the open scenes.", "OK");
            return;
        }

        if (!EditorUtility.DisplayDialog(
                "Repair Legacy Wooden Inner Fragments",
                $"Regenerate {legacyTargets.Length} Wooden Inner instance(s)? Their fragment artwork will receive independent Sprite libraries.",
                "Regenerate",
                "Cancel"))
        {
            return;
        }

        foreach (var woodenInner in legacyTargets)
        {
            Undo.RegisterFullObjectHierarchyUndo(woodenInner.gameObject, "Repair Wooden Inner Fragments");
            Generate(woodenInner);
            EditorUtility.SetDirty(woodenInner);
            EditorUtility.SetDirty(woodenInner.gameObject);
            PrefabUtility.RecordPrefabInstancePropertyModifications(woodenInner);
            EditorSceneManager.MarkSceneDirty(woodenInner.gameObject.scene);
        }

        AssetDatabase.SaveAssets();
        Debug.Log($"[WoodenInner] Repaired {legacyTargets.Length} legacy instance(s) in open scenes.");
    }

    private static bool NeedsLegacyRepair(WoodenInner woodenInner)
    {
        if (woodenInner == null || woodenInner.GeneratedSpriteLibrary == null)
        {
            return true;
        }

        var ownerId = GetOwnerId(woodenInner);
        return !woodenInner.GeneratedSpriteLibrary.IsOwnedBy(ownerId) ||
               woodenInner.GeneratedFragmentsRoot == null ||
               woodenInner.GeneratedFragmentsRoot.GetComponentsInChildren<SpriteRenderer>()
                   .Any(renderer => renderer.sprite == null);
    }

    private static Sprite LoadSourceSprite()
    {
        var sprite = AssetDatabase.LoadAllAssetsAtPath(SourceTexturePath)
            .OfType<Sprite>()
            .FirstOrDefault(candidate => candidate.name == SourceSpriteName);
        if (sprite == null)
        {
            throw new InvalidOperationException($"Could not load {SourceSpriteName} from {SourceTexturePath}.");
        }

        return sprite;
    }

    private static void ValidateDimensions(WoodenInner woodenInner, Sprite sourceSprite)
    {
        var maxSliceWidth = SourceSpriteX + SourceSpriteWidth - SliceX;
        if (woodenInner.FragmentWidthPixels > maxSliceWidth)
        {
            throw new InvalidOperationException(
                $"Fragment Width must be at most {maxSliceWidth} pixels to remain inside {SourceSpriteName} from X={SliceX}.");
        }

        if (woodenInner.MinimumHorizontalOverlapPixels < 0 ||
            woodenInner.MaximumHorizontalOverlapPixels < woodenInner.MinimumHorizontalOverlapPixels ||
            woodenInner.MaximumHorizontalOverlapPixels >= woodenInner.FragmentWidthPixels)
        {
            throw new InvalidOperationException(
                "Horizontal overlap must satisfy 0 <= Min <= Max < Fragment Width.");
        }

        var maxSliceHeight = MaximumSliceYExclusive - MinimumSliceY;
        if (woodenInner.HeightPixels > maxSliceHeight)
        {
            throw new InvalidOperationException(
                $"Height must be at most {maxSliceHeight} pixels to satisfy Y > 3029 and Y + H < {MaximumSliceYExclusive}.");
        }
    }

    private static Sprite CreateRandomFragmentSprite(Sprite sourceSprite, int heightPixels, int widthPixels, System.Random random, int index)
    {
        var maxStartY = MaximumSliceYExclusive - heightPixels - 1;
        var y = random.Next(MinimumSliceY, maxStartY + 1);
        var pixelsToImportedTexture = sourceSprite.rect.width / SourceSpriteWidth;
        var textureRect = new Rect(
            sourceSprite.rect.x + (SliceX - SourceSpriteX) * pixelsToImportedTexture,
            sourceSprite.rect.y + (y - SourceSpriteY) * pixelsToImportedTexture,
            widthPixels * pixelsToImportedTexture,
            heightPixels * pixelsToImportedTexture);
        var sprite = Sprite.Create(
            sourceSprite.texture,
            textureRect,
            new Vector2(0.5f, 0.5f),
            sourceSprite.pixelsPerUnit,
            0,
            SpriteMeshType.FullRect);
        sprite.name = $"WoodenInnerFragment_{index + 1:00}_X{SliceX}_Y{y}_W{widthPixels}_H{heightPixels}";
        return sprite;
    }

    private static WoodenInnerGeneratedSpriteLibrary GetOrCreateSpriteLibrary(WoodenInner woodenInner)
    {
        var ownerId = GetOwnerId(woodenInner);
        var assignedLibrary = woodenInner.GeneratedSpriteLibrary;
        if (assignedLibrary != null && assignedLibrary.IsOwnedBy(ownerId))
        {
            return assignedLibrary;
        }

        EnsureSpriteLibraryDirectory();

        var libraryPath = $"{GeneratedSpriteLibrariesDirectory}/WoodenInner_{Hash128.Compute(ownerId)}.asset";
        var library = AssetDatabase.LoadAssetAtPath<WoodenInnerGeneratedSpriteLibrary>(libraryPath);
        if (library == null)
        {
            library = ScriptableObject.CreateInstance<WoodenInnerGeneratedSpriteLibrary>();
            library.SetOwnerId(ownerId);
            AssetDatabase.CreateAsset(library, libraryPath);
        }
        else if (!library.IsOwnedBy(ownerId))
        {
            throw new InvalidOperationException($"Generated Sprite library path collision at '{libraryPath}'.");
        }

        woodenInner.SetGeneratedSpriteLibrary(library);
        PrefabUtility.RecordPrefabInstancePropertyModifications(woodenInner);
        EditorUtility.SetDirty(woodenInner);
        return library;
    }

    private static void ClearGeneratedSprites(WoodenInnerGeneratedSpriteLibrary library)
    {
        var libraryPath = AssetDatabase.GetAssetPath(library);
        foreach (var sprite in AssetDatabase.LoadAllAssetsAtPath(libraryPath).OfType<Sprite>().ToArray())
        {
            UnityEngine.Object.DestroyImmediate(sprite, true);
        }
    }

    private static string GetOwnerId(WoodenInner woodenInner)
    {
        var globalObjectId = GlobalObjectId.GetGlobalObjectIdSlow(woodenInner);
        if (globalObjectId.assetGUID == default)
        {
            throw new InvalidOperationException(
                "Save the containing scene or prefab before generating Wooden Inner fragments so they can receive a persistent Sprite library.");
        }

        return globalObjectId.ToString();
    }

    private static void EnsureSpriteLibraryDirectory()
    {
        if (AssetDatabase.IsValidFolder(GeneratedSpriteLibrariesDirectory))
        {
            return;
        }

        AssetDatabase.CreateFolder("Assets/Common/Prefabs/Environment", "GeneratedSpriteLibraries");
    }

    private static void ClearGeneratedFragments(Transform generatedRoot)
    {
        for (var i = generatedRoot.childCount - 1; i >= 0; i--)
        {
            Undo.DestroyObjectImmediate(generatedRoot.GetChild(i).gameObject);
        }

        generatedRoot.name = FragmentRootName;
    }
}
