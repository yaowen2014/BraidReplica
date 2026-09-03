using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.U2D;

public static class KC059SpriteColorOverlayLabBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC059_SpriteColorOverlayLab";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string TestAssetsDirectory = CheckRoot + "/TestAssets";
    private const string ScenePath = SceneDirectory + "/KC059_SpriteColorOverlayLab.unity";
    private const string TexturePath = TestAssetsDirectory + "/KC059_OverlayTestSprite.png";
    private const string AtlasPath = TestAssetsDirectory + "/KC059_OverlayTestSprite.spriteatlas";
    private const string ShaderName = "Custom/2D/SpriteColorOverlaySpriteUnlit";
    private const string MaterialPath = "Assets/Common/Materials/Sprites/SpriteColorOverlaySpriteUnlit.mat";

    [MenuItem("Tools/KC059/Build Or Rebuild Sprite Color Overlay Lab")]
    public static void BuildOrRebuild()
    {
        Directory.CreateDirectory(SceneDirectory);
        Directory.CreateDirectory(TestAssetsDirectory);
        Directory.CreateDirectory(Path.GetDirectoryName(MaterialPath));
        AssetDatabase.Refresh();

        var shader = Shader.Find(ShaderName);
        if (shader == null)
        {
            throw new FileNotFoundException($"KC059 requires Shader '{ShaderName}'.");
        }

        var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (material == null)
        {
            material = new Material(shader) { name = "SpriteColorOverlaySpriteUnlit" };
            material.SetColor("_OverlayColor", new Color(1f, 1f, 1f, 0f));
            AssetDatabase.CreateAsset(material, MaterialPath);
        }

        var sprite = BuildOrLoadTestSprite();
        BuildOrLoadAtlas(sprite);
        BuildScene(material, sprite);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }

    private static Sprite BuildOrLoadTestSprite()
    {
        if (!File.Exists(TexturePath))
        {
            const int size = 256;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var center = new Vector2((size - 1) * 0.5f, (size - 1) * 0.5f);
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var distance = Vector2.Distance(new Vector2(x, y), center) / (size * 0.47f);
                    var alpha = 1f - Mathf.SmoothStep(0.8f, 1f, distance);
                    var color = Color.Lerp(new Color(0.12f, 0.28f, 0.95f), new Color(1f, 0.42f, 0.09f), x / (float)(size - 1));
                    var stripes = Mathf.Repeat(x + y, 36f) < 4f;
                    texture.SetPixel(x, y, new Color(stripes ? 1f : color.r, stripes ? 0.95f : color.g, stripes ? 0.72f : color.b, alpha));
                }
            }

            texture.Apply();
            File.WriteAllBytes(TexturePath, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(TexturePath, ImportAssetOptions.ForceUpdate);
        }

        var importer = (TextureImporter)AssetImporter.GetAtPath(TexturePath);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.spritePixelsPerUnit = 100f;
        importer.mipmapEnabled = false;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.filterMode = FilterMode.Bilinear;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(TexturePath);
    }

    private static void BuildOrLoadAtlas(Sprite sprite)
    {
        if (AssetDatabase.LoadAssetAtPath<SpriteAtlas>(AtlasPath) != null)
        {
            return;
        }

        var atlas = new SpriteAtlas();
        SpriteAtlasExtensions.Add(atlas, new Object[] { sprite.texture });
        atlas.SetPackingSettings(new SpriteAtlasPackingSettings { enableRotation = true, enableTightPacking = false, padding = 4 });
        AssetDatabase.CreateAsset(atlas, AtlasPath);
        SpriteAtlasUtility.PackAtlases(new[] { atlas }, EditorUserBuildSettings.activeBuildTarget, false);
    }

    private static void BuildScene(Material material, Sprite sprite)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC059_SpriteColorOverlayLab";
        CreateCamera();
        CreateLabel("KC059 · Sprite Color Overlay", new Vector3(0f, 4.35f, 0f), 0.17f, new Color(1f, 0.85f, 0.45f));
        CreateLabel("Per-renderer overlays share one material; source alpha still clips every overlay.", new Vector3(0f, 3.9f, 0f), 0.09f, new Color(0.78f, 0.87f, 1f));

        CreateRenderer("Original", sprite, material, new Vector3(-5.7f, 1.9f, 0f), new Color(1f, 1f, 1f, 0f));
        CreateRenderer("Red 45%", sprite, material, new Vector3(-1.9f, 1.9f, 0f), new Color(1f, 0.12f, 0.08f, 0.45f));
        CreateRenderer("Blue 45%", sprite, material, new Vector3(1.9f, 1.9f, 0f), new Color(0.08f, 0.48f, 1f, 0.45f));
        var interactive = CreateRenderer("Runtime Preview", sprite, material, new Vector3(5.7f, 1.9f, 0f), new Color(1f, 0.72f, 0.12f, 0.45f));

        CreateLabel("Alpha = 0", new Vector3(-5.7f, 0.28f, 0f), 0.11f, Color.white);
        CreateLabel("Independent MPB", new Vector3(-1.9f, 0.28f, 0f), 0.11f, Color.white);
        CreateLabel("Same material", new Vector3(1.9f, 0.28f, 0f), 0.11f, Color.white);
        CreateLabel("Interactive", new Vector3(5.7f, 0.28f, 0f), 0.11f, Color.white);

        var controller = new GameObject("KC059 Sprite Color Overlay Lab Controller").AddComponent<KC059SpriteColorOverlayLabController>();
        var serializedController = new SerializedObject(controller);
        serializedController.FindProperty("interactiveOverlay").objectReferenceValue = interactive;
        serializedController.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.SaveScene(scene, ScenePath);
        EnsureSceneInBuildSettings();
    }

    private static SpriteColorOverlay CreateRenderer(string name, Sprite sprite, Material material, Vector3 position, Color overlayColor)
    {
        var target = new GameObject(name, typeof(SpriteRenderer), typeof(SpriteColorOverlay));
        target.transform.position = position;
        target.transform.localScale = Vector3.one * 1.8f;
        var renderer = target.GetComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        var overlay = target.GetComponent<SpriteColorOverlay>();
        var serializedOverlay = new SerializedObject(overlay);
        serializedOverlay.FindProperty("targetRenderer").objectReferenceValue = renderer;
        serializedOverlay.FindProperty("overlayMaterial").objectReferenceValue = material;
        serializedOverlay.FindProperty("overlayColor").colorValue = overlayColor;
        serializedOverlay.ApplyModifiedPropertiesWithoutUndo();
        overlay.Refresh();
        return overlay;
    }

    private static void CreateCamera()
    {
        var cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        cameraObject.transform.position = new Vector3(0f, 1.4f, -10f);
        var camera = cameraObject.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 5.3f;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.025f, 0.04f, 0.08f, 1f);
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

    private static void EnsureSceneInBuildSettings()
    {
        var scenes = EditorBuildSettings.scenes.ToList();
        var index = scenes.FindIndex(entry => entry.path == ScenePath);
        var entry = new EditorBuildSettingsScene(ScenePath, true);
        if (index < 0) scenes.Add(entry);
        else scenes[index] = entry;
        EditorBuildSettings.scenes = scenes.ToArray();
    }
}
