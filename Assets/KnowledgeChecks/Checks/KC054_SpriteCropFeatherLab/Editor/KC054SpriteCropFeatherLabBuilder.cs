using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.U2D;

public static class KC054SpriteCropFeatherLabBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC054_SpriteCropFeatherLab";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string TestAssetsDirectory = CheckRoot + "/TestAssets";
    private const string ScenePath = SceneDirectory + "/KC054_SpriteCropFeatherLab.unity";
    private const string TestTexturePath = TestAssetsDirectory + "/KC054_CropTestPattern.png";
    private const string AtlasPath = TestAssetsDirectory + "/KC054_CropTestPattern.spriteatlas";
    private const string PrefabPath = "Assets/Common/Prefabs/Rendering/SpriteCropFeather.prefab";

    [MenuItem("Tools/KC054/Build Or Rebuild Sprite Crop Feather Lab")]
    public static void BuildOrRebuild()
    {
        Directory.CreateDirectory(SceneDirectory);
        Directory.CreateDirectory(TestAssetsDirectory);
        AssetDatabase.Refresh();

        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab == null)
        {
            throw new FileNotFoundException("KC054 requires the SpriteCropFeather prefab. Create the common rendering assets before building this scene.", PrefabPath);
        }

        var sprite = BuildOrLoadTestSprite();
        var atlasSprite = BuildOrLoadAtlasSprite(sprite);
        BuildScene(prefab, sprite, atlasSprite);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }

    private static Sprite BuildOrLoadTestSprite()
    {
        if (!File.Exists(TestTexturePath))
        {
            const int size = 512;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var horizontal = x / (float)(size - 1);
                    var vertical = y / (float)(size - 1);
                    var grid = x % 64 < 2 || y % 64 < 2;
                    var color = Color.Lerp(new Color(0.08f, 0.2f, 0.65f), new Color(0.95f, 0.2f, 0.3f), horizontal);
                    color = Color.Lerp(color, new Color(0.15f, 0.9f, 0.48f), vertical * 0.36f);
                    texture.SetPixel(x, y, grid ? Color.white : color);
                }
            }

            PaintCorner(texture, 8, 456, Color.red);
            PaintCorner(texture, 456, 456, Color.green);
            PaintCorner(texture, 8, 8, Color.blue);
            PaintCorner(texture, 456, 8, Color.yellow);
            texture.Apply();
            File.WriteAllBytes(TestTexturePath, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(TestTexturePath, ImportAssetOptions.ForceUpdate);
        }

        var importer = (TextureImporter)AssetImporter.GetAtPath(TestTexturePath);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.spritePixelsPerUnit = 100f;
        importer.mipmapEnabled = false;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.filterMode = FilterMode.Bilinear;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(TestTexturePath);
    }

    private static Sprite BuildOrLoadAtlasSprite(Sprite sourceSprite)
    {
        var atlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(AtlasPath);
        if (atlas == null)
        {
            atlas = new SpriteAtlas();
            SpriteAtlasExtensions.Add(atlas, new Object[] { sourceSprite.texture });
            atlas.SetPackingSettings(new SpriteAtlasPackingSettings
            {
                enableRotation = true,
                enableTightPacking = false,
                padding = 4
            });
            AssetDatabase.CreateAsset(atlas, AtlasPath);
        }

        SpriteAtlasUtility.PackAtlases(new[] { atlas }, EditorUserBuildSettings.activeBuildTarget, false);
        // SpriteRenderer keeps the source Sprite reference. Unity redirects it to this Atlas at runtime/build time;
        // generated atlas Sprite objects are editor-temporary and must not be serialized into the scene.
        return sourceSprite;
    }

    private static void BuildScene(GameObject prefab, Sprite sprite, Sprite atlasSprite)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC054_SpriteCropFeatherLab";
        CreateCamera();
        CreateLabel("KC054 · Sprite Crop Feather Lab", new Vector3(0f, 5.25f, 0f), 0.17f, new Color(1f, 0.85f, 0.45f));
        CreateLabel("Crop = 80px   Feather = 48px", new Vector3(0f, 4.78f, 0f), 0.1f, new Color(0.78f, 0.87f, 1f));

        var interactive = new List<SpriteCropFeather>();

        CreateLabel("Original", new Vector3(-7.1f, 3.9f, 0f), 0.11f, Color.white);
        CreateOriginal("Original", sprite, new Vector3(-7.1f, 2.6f, 0f));

        CreateLabel("Top", new Vector3(-2.3f, 3.9f, 0f), 0.11f, Color.white);
        interactive.Add(CreateCrop(prefab, "Top", sprite, new Vector3(-2.3f, 2.6f, 0f), SpriteCropFeather.CropSide.Top, 80f, 48f, SpriteCropFeather.FeatherMode.SmoothStep));
        CreateLabel("Bottom", new Vector3(2.3f, 3.9f, 0f), 0.11f, Color.white);
        interactive.Add(CreateCrop(prefab, "Bottom", sprite, new Vector3(2.3f, 2.6f, 0f), SpriteCropFeather.CropSide.Bottom, 80f, 48f, SpriteCropFeather.FeatherMode.SmoothStep));
        CreateLabel("Left", new Vector3(6.9f, 3.9f, 0f), 0.11f, Color.white);
        interactive.Add(CreateCrop(prefab, "Left", sprite, new Vector3(6.9f, 2.6f, 0f), SpriteCropFeather.CropSide.Left, 80f, 48f, SpriteCropFeather.FeatherMode.SmoothStep));
        CreateLabel("Right", new Vector3(11.5f, 3.9f, 0f), 0.11f, Color.white);
        interactive.Add(CreateCrop(prefab, "Right", sprite, new Vector3(11.5f, 2.6f, 0f), SpriteCropFeather.CropSide.Right, 80f, 48f, SpriteCropFeather.FeatherMode.SmoothStep));

        CreateLabel("Hard / Linear / SmoothStep", new Vector3(-5.7f, 0.85f, 0f), 0.1f, new Color(0.78f, 0.87f, 1f));
        interactive.Add(CreateCrop(prefab, "Hard edge", sprite, new Vector3(-8f, -0.55f, 0f), SpriteCropFeather.CropSide.Top, 100f, 0f, SpriteCropFeather.FeatherMode.Linear));
        interactive.Add(CreateCrop(prefab, "Linear", sprite, new Vector3(-5.7f, -0.55f, 0f), SpriteCropFeather.CropSide.Top, 100f, 80f, SpriteCropFeather.FeatherMode.Linear));
        interactive.Add(CreateCrop(prefab, "SmoothStep", sprite, new Vector3(-3.4f, -0.55f, 0f), SpriteCropFeather.CropSide.Top, 100f, 80f, SpriteCropFeather.FeatherMode.SmoothStep));
        CreateLabel("Hard", new Vector3(-8f, -2.28f, 0f), 0.11f, Color.white);
        CreateLabel("Linear", new Vector3(-5.7f, -2.28f, 0f), 0.11f, Color.white);
        CreateLabel("Smooth", new Vector3(-3.4f, -2.28f, 0f), 0.11f, Color.white);

        CreateLabel("Feather overlap", new Vector3(1.9f, 0.85f, 0f), 0.09f, new Color(0.78f, 0.87f, 1f));
        interactive.Add(CreateCrop(prefab, "Overlap left", sprite, new Vector3(0.65f, -0.55f, 0f), SpriteCropFeather.CropSide.Right, 0f, 90f, SpriteCropFeather.FeatherMode.SmoothStep));
        interactive.Add(CreateCrop(prefab, "Overlap right", sprite, new Vector3(2.85f, -0.55f, -0.01f), SpriteCropFeather.CropSide.Left, 0f, 90f, SpriteCropFeather.FeatherMode.SmoothStep));

        CreateLabel("Flip Y + Top = visible top", new Vector3(7f, 0.85f, 0f), 0.09f, new Color(0.78f, 0.87f, 1f));
        var flip = CreateCrop(prefab, "Flip Y", sprite, new Vector3(7f, -0.55f, 0f), SpriteCropFeather.CropSide.Top, 80f, 48f, SpriteCropFeather.FeatherMode.SmoothStep);
        flip.TargetRenderer.flipY = true;
        flip.Refresh();
        interactive.Add(flip);

        CreateLabel("Sprite Atlas", new Vector3(11.5f, 0.85f, 0f), 0.09f, new Color(0.78f, 0.87f, 1f));
        interactive.Add(CreateCrop(prefab, "Atlas", atlasSprite, new Vector3(11.5f, -0.55f, 0f), SpriteCropFeather.CropSide.Left, 80f, 48f, SpriteCropFeather.FeatherMode.SmoothStep));

        var controllerObject = new GameObject("KC054 Sprite Crop Feather Lab Controller");
        var controller = controllerObject.AddComponent<KC054SpriteCropFeatherLabController>();
        var serializedController = new SerializedObject(controller);
        serializedController.FindProperty("interactiveInstances").arraySize = interactive.Count;
        for (var index = 0; index < interactive.Count; index++)
        {
            serializedController.FindProperty("interactiveInstances").GetArrayElementAtIndex(index).objectReferenceValue = interactive[index];
        }
        serializedController.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.SaveScene(scene, ScenePath);
        EnsureSceneInBuildSettings();
    }

    private static void CreateCamera()
    {
        var cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        cameraObject.transform.position = new Vector3(2.2f, 1.3f, -10f);
        var camera = cameraObject.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 6.7f;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.025f, 0.04f, 0.08f, 1f);
    }

    private static void CreateOriginal(string name, Sprite sprite, Vector3 position)
    {
        var original = new GameObject(name, typeof(SpriteRenderer));
        original.transform.position = position;
        original.transform.localScale = Vector3.one * 0.52f;
        original.GetComponent<SpriteRenderer>().sprite = sprite;
    }

    private static SpriteCropFeather CreateCrop(GameObject prefab, string name, Sprite sprite, Vector3 position, SpriteCropFeather.CropSide side, float cropPixels, float featherPixels, SpriteCropFeather.FeatherMode mode)
    {
        var instance = PrefabUtility.InstantiatePrefab(prefab) as GameObject;
        instance.name = name;
        instance.transform.position = position;
        instance.transform.localScale = Vector3.one * 0.52f;
        var renderer = instance.GetComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        var crop = instance.GetComponent<SpriteCropFeather>();
        crop.Side = side;
        crop.CropPixels = cropPixels;
        crop.FeatherPixels = featherPixels;
        crop.Mode = mode;
        crop.Refresh();
        return crop;
    }

    private static void CreateLabel(string text, Vector3 position, float characterSize, Color color)
    {
        var labelObject = new GameObject(text);
        labelObject.transform.position = position;
        var label = labelObject.AddComponent<TextMesh>();
        label.text = text;
        label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        label.fontSize = 42;
        label.characterSize = characterSize;
        label.color = color;
        label.anchor = TextAnchor.MiddleCenter;
        label.alignment = TextAlignment.Center;
        label.GetComponent<MeshRenderer>().sortingOrder = 20;
    }

    private static void PaintCorner(Texture2D texture, int startX, int startY, Color color)
    {
        for (var y = startY; y < startY + 48; y++)
        {
            for (var x = startX; x < startX + 48; x++)
            {
                texture.SetPixel(x, y, color);
            }
        }
    }

    private static void EnsureSceneInBuildSettings()
    {
        var scenes = EditorBuildSettings.scenes.ToList();
        var index = scenes.FindIndex(entry => entry.path == ScenePath);
        var entry = new EditorBuildSettingsScene(ScenePath, true);
        if (index < 0)
        {
            scenes.Add(entry);
        }
        else
        {
            scenes[index] = entry;
        }

        EditorBuildSettings.scenes = scenes.ToArray();
    }
}
