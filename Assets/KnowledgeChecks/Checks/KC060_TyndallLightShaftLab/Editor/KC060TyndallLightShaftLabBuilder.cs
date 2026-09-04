using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class KC060TyndallLightShaftLabBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC060_TyndallLightShaftLab";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string ScenePath = SceneDirectory + "/KC060_TyndallLightShaftLab.unity";
    private const string ShaderName = "Custom/2D/TyndallLightShaftSpriteUnlit";
    private const string MaterialPath = "Assets/Common/Materials/Sprites/TyndallLightShaftSpriteUnlit.mat";
    private const string TexturePath = "Assets/Common/Textures/Effects/TyndallLightShaftWhite.png";
    private const string PrefabPath = "Assets/Common/Prefabs/Effects/TyndallLightShaft.prefab";
    private const string World3BackgroundPath = "Assets/Images/Maps/World3/World3BGSprite.png";

    [MenuItem("Tools/KC060/Build Or Rebuild Tyndall Light Shaft Lab")]
    public static void BuildOrRebuild()
    {
        Directory.CreateDirectory(SceneDirectory);
        Directory.CreateDirectory(Path.GetDirectoryName(MaterialPath));
        Directory.CreateDirectory(Path.GetDirectoryName(TexturePath));
        Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));
        AssetDatabase.Refresh();

        var shader = Shader.Find(ShaderName);
        if (shader == null)
        {
            throw new FileNotFoundException($"KC060 requires Shader '{ShaderName}'.", ShaderName);
        }

        var sprite = BuildOrLoadWhiteSprite();
        var material = BuildOrLoadMaterial(shader);
        var prefab = BuildOrReplacePrefab(sprite, material);
        BuildScene(prefab, material);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }

    private static Sprite BuildOrLoadWhiteSprite()
    {
        if (!File.Exists(TexturePath))
        {
            var texture = new Texture2D(32, 32, TextureFormat.RGBA32, false) { name = "TyndallLightShaftWhite" };
            var pixels = Enumerable.Repeat(Color.white, 32 * 32).ToArray();
            texture.SetPixels(pixels);
            texture.Apply();
            File.WriteAllBytes(TexturePath, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(TexturePath, ImportAssetOptions.ForceUpdate);
        }

        var importer = (TextureImporter)AssetImporter.GetAtPath(TexturePath);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.spritePixelsPerUnit = 32f;
        importer.mipmapEnabled = false;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.filterMode = FilterMode.Bilinear;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(TexturePath);
    }

    private static Material BuildOrLoadMaterial(Shader shader)
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (material == null)
        {
            material = new Material(shader) { name = "TyndallLightShaftSpriteUnlit" };
            AssetDatabase.CreateAsset(material, MaterialPath);
        }

        material.shader = shader;
        material.SetColor("_ShaftColor", new Color(1f, 0.82f, 0.42f, 0.34f));
        material.SetFloat("_Intensity", 1f);
        material.SetFloat("_TopWidth", 0.16f);
        material.SetFloat("_BottomWidth", 0.42f);
        material.SetFloat("_EdgeSoftness", 0.12f);
        material.SetFloat("_CoreSharpness", 1.8f);
        material.SetFloat("_NoiseScale", 3.2f);
        material.SetFloat("_NoiseStrength", 0.52f);
        material.SetFloat("_NoiseScrollSpeed", 0.08f);
        material.SetFloat("_BreathAmount", 0.08f);
        material.SetFloat("_BreathSpeed", 0.19f);
        return material;
    }

    private static GameObject BuildOrReplacePrefab(Sprite sprite, Material material)
    {
        var root = new GameObject("TyndallLightShaft", typeof(SpriteRenderer), typeof(TyndallLightShaft));
        root.transform.localScale = new Vector3(3.5f, 11f, 1f);
        var renderer = root.GetComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.sharedMaterial = material;
        renderer.sortingOrder = 0;

        ConfigureShaft(root.GetComponent<TyndallLightShaft>(), renderer, material, new Color(1f, 0.82f, 0.42f, 0.34f), 1, 1f, 0.16f, 0.42f, 0.12f, 3.2f, 0.52f, 0.08f, 0.12f, 1.2f, 0.18f);
        var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        Object.DestroyImmediate(root);
        return prefab;
    }

    private static void BuildScene(GameObject prefab, Material material)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC060_TyndallLightShaftLab";
        CreateCamera();
        CreateBackdrop();

        CreateLabel("KC060 · Tyndall Light Shaft Lab", new Vector3(0f, 4.9f, 0f), 0.16f, new Color(1f, 0.91f, 0.65f), 30);
        CreateLabel("Observe 10 seconds: each shaft should drift and breathe independently without popping.", new Vector3(0f, 4.48f, 0f), 0.085f, new Color(0.9f, 0.96f, 1f), 30);

        var shaftsRoot = new GameObject("Tyndall Light Shafts");
        CreateShaft(prefab, shaftsRoot.transform, "Ambient Wide Shaft", new Vector3(-5.3f, 0.15f, 0f), -14f, new Vector3(4.4f, 10.8f, 1f), new Color(1f, 0.72f, 0.25f, 0.20f), 11, 0.65f, 0.20f, 0.48f, 0.16f, 2.6f, 0.64f, 0.05f, 0.18f, 1.0f, 0.14f, 0);
        CreateShaft(prefab, shaftsRoot.transform, "Reference Hero Shaft", new Vector3(0.2f, 0.25f, 0f), -18f, new Vector3(3.7f, 11.5f, 1f), new Color(1f, 0.84f, 0.42f, 0.42f), 29, 1.25f, 0.13f, 0.38f, 0.10f, 3.8f, 0.48f, 0.10f, 0.13f, 1.45f, 0.21f, 2);
        CreateShaft(prefab, shaftsRoot.transform, "Narrow Cool Shaft", new Vector3(5.0f, 0.15f, 0f), 11f, new Vector3(2.5f, 10.4f, 1f), new Color(1f, 0.92f, 0.65f, 0.27f), 47, 0.9f, 0.12f, 0.32f, 0.08f, 5.1f, 0.58f, 0.07f, 0.09f, 0.72f, 0.16f, 1);

        CreateLabel("wide ambient", new Vector3(-5.2f, -4.25f, 0f), 0.09f, new Color(1f, 0.89f, 0.65f), 30);
        CreateLabel("reference hero beam", new Vector3(0.2f, -4.25f, 0f), 0.09f, new Color(1f, 0.91f, 0.65f), 30);
        CreateLabel("independent narrow beam", new Vector3(5f, -4.25f, 0f), 0.09f, new Color(1f, 0.94f, 0.75f), 30);

        EditorSceneManager.SaveScene(scene, ScenePath);
        EnsureSceneInBuildSettings();
    }

    private static void CreateCamera()
    {
        var cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        cameraObject.transform.position = new Vector3(0f, 0.3f, -10f);
        var camera = cameraObject.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 5.35f;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.03f, 0.08f, 0.05f, 1f);
    }

    private static void CreateBackdrop()
    {
        var backgroundSprite = AssetDatabase.LoadAllAssetsAtPath(World3BackgroundPath).OfType<Sprite>().FirstOrDefault(sprite => sprite.name == "World3BGSprite_0");
        if (backgroundSprite == null)
        {
            throw new FileNotFoundException("KC060 requires World3BGSprite_0 as its forest backdrop.", World3BackgroundPath);
        }

        var background = new GameObject("World3 Forest Backdrop", typeof(SpriteRenderer));
        background.transform.position = new Vector3(0f, 0.1f, 0f);
        background.transform.localScale = new Vector3(1.42f, 1.42f, 1f);
        var renderer = background.GetComponent<SpriteRenderer>();
        renderer.sprite = backgroundSprite;
        renderer.sortingOrder = -20;
        renderer.color = new Color(0.24f, 0.3f, 0.2f, 1f);
    }

    private static TyndallLightShaft CreateShaft(GameObject prefab, Transform parent, string name, Vector3 position, float angle, Vector3 scale, Color color, int seed, float intensity, float topWidth, float bottomWidth, float edgeSoftness, float noiseScale, float noiseStrength, float noiseSpeed, float swayDistance, float swayAngle, float swaySpeed, int sortingOrder)
    {
        var instance = PrefabUtility.InstantiatePrefab(prefab) as GameObject;
        instance.name = name;
        instance.transform.SetParent(parent);
        instance.transform.localPosition = position;
        instance.transform.localRotation = Quaternion.Euler(0f, 0f, angle);
        instance.transform.localScale = scale;
        var renderer = instance.GetComponent<SpriteRenderer>();
        renderer.sortingOrder = sortingOrder;
        var shaft = instance.GetComponent<TyndallLightShaft>();
        ConfigureShaft(shaft, renderer, renderer.sharedMaterial, color, seed, intensity, topWidth, bottomWidth, edgeSoftness, noiseScale, noiseStrength, noiseSpeed, swayDistance, swayAngle, swaySpeed);
        shaft.CaptureRestPose();
        shaft.Refresh();
        return shaft;
    }

    private static void ConfigureShaft(TyndallLightShaft shaft, SpriteRenderer renderer, Material material, Color color, int seed, float intensity, float topWidth, float bottomWidth, float edgeSoftness, float noiseScale, float noiseStrength, float noiseSpeed, float swayDistance, float swayAngle, float swaySpeed)
    {
        var serialized = new SerializedObject(shaft);
        serialized.FindProperty("targetRenderer").objectReferenceValue = renderer;
        serialized.FindProperty("shaftMaterial").objectReferenceValue = material;
        serialized.FindProperty("shaftColor").colorValue = color;
        serialized.FindProperty("intensity").floatValue = intensity;
        serialized.FindProperty("topWidth").floatValue = topWidth;
        serialized.FindProperty("bottomWidth").floatValue = bottomWidth;
        serialized.FindProperty("edgeSoftness").floatValue = edgeSoftness;
        serialized.FindProperty("noiseScale").floatValue = noiseScale;
        serialized.FindProperty("noiseStrength").floatValue = noiseStrength;
        serialized.FindProperty("noiseScrollSpeed").floatValue = noiseSpeed;
        serialized.FindProperty("randomSeed").intValue = seed;
        serialized.FindProperty("animate").boolValue = true;
        serialized.FindProperty("swayDistance").floatValue = swayDistance;
        serialized.FindProperty("swayAngle").floatValue = swayAngle;
        serialized.FindProperty("swaySpeed").floatValue = swaySpeed;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void CreateLabel(string text, Vector3 position, float characterSize, Color color, int sortingOrder)
    {
        var labelObject = new GameObject(text, typeof(TextMesh));
        labelObject.transform.position = position;
        var label = labelObject.GetComponent<TextMesh>();
        label.text = text;
        label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        label.fontSize = 42;
        label.characterSize = characterSize;
        label.color = color;
        label.anchor = TextAnchor.MiddleCenter;
        label.alignment = TextAlignment.Center;
        label.GetComponent<MeshRenderer>().sortingOrder = sortingOrder;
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
