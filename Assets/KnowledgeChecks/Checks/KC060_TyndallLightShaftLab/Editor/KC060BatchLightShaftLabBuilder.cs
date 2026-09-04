using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class KC060BatchLightShaftLabBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC060_TyndallLightShaftLab";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string ScenePath = SceneDirectory + "/KC060_ParallelSwayLab.unity";
    private const string ShaftPrefabPath = "Assets/Common/Prefabs/Effects/TyndallLightShaft.prefab";
    private const string BatchPrefabPath = "Assets/Common/Prefabs/Effects/TyndallLightShaftBatch.prefab";
    private const string World3BackgroundPath = "Assets/Images/Maps/World3/World3BGSprite.png";

    [MenuItem("Tools/KC060/Build Or Rebuild Batch Light Shaft Lab")]
    public static void BuildOrRebuild()
    {
        KC060TyndallLightShaftLabBuilder.BuildOrRebuild();
        Directory.CreateDirectory(SceneDirectory);
        Directory.CreateDirectory(Path.GetDirectoryName(BatchPrefabPath));
        AssetDatabase.Refresh();

        var shaftPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ShaftPrefabPath);
        if (shaftPrefab == null)
        {
            throw new FileNotFoundException("KC060 batch light shaft lab requires the reusable TyndallLightShaft prefab.", ShaftPrefabPath);
        }

        var batchPrefab = BuildOrReplaceBatchPrefab(shaftPrefab.GetComponent<TyndallLightShaft>());
        BuildScene(batchPrefab);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }

    private static GameObject BuildOrReplaceBatchPrefab(TyndallLightShaft shaftTemplate)
    {
        var root = new GameObject("TyndallLightShaftBatch", typeof(BoxCollider2D), typeof(TyndallLightShaftBatch));
        var area = root.GetComponent<BoxCollider2D>();
        area.isTrigger = true;
        area.size = new Vector2(12f, 1f);
        ConfigureBatch(root.GetComponent<TyndallLightShaftBatch>(), shaftTemplate, area, 10, 0.25f, 101, 3f, 10f, 1f, 0f, -17f, 2.65f, 5f, 8f, 0.15f, 1f);
        var prefab = PrefabUtility.SaveAsPrefabAsset(root, BatchPrefabPath);
        Object.DestroyImmediate(root);
        return prefab;
    }

    private static void BuildScene(GameObject batchPrefab)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC060_ParallelSwayLab";
        CreateCamera();
        CreateBackdrop();
        CreateLabel("KC060 · Batch Tyndall Light Shafts", new Vector3(0f, 4.92f, 0f), 0.16f, new Color(1f, 0.91f, 0.65f), 30);
        CreateLabel("Random top origins · X-axis length falloff · Fade In then immediate Fade Out · pooled instances", new Vector3(0f, 4.5f, 0f), 0.075f, new Color(0.9f, 0.96f, 1f), 30);

        var examples = new GameObject("Batch Light Shaft Examples");
        CreateBatchExample(batchPrefab, examples.transform, "Narrow Range", new Vector3(-5.8f, 2.65f, 0f), new Vector2(3.1f, 0.55f), 4, 0.6f, 7, 2.2f, 4.3f, 1.1f, 1.15f, 0.65f);
        CreateBatchExample(batchPrefab, examples.transform, "Center Cluster", new Vector3(0f, 2.65f, 0f), new Vector2(5.4f, 0.7f), 10, 0.25f, 29, 3.2f, 7.2f, 1.2f, 1.35f, 1f);
        CreateBatchExample(batchPrefab, examples.transform, "Slow Refill", new Vector3(5.8f, 2.65f, 0f), new Vector2(3.1f, 0.55f), 3, 1.35f, 47, 2.0f, 4.0f, 1f, 1.1f, 0.75f);

        CreateLabel("narrow range", new Vector3(-5.8f, -4.2f, 0f), 0.085f, new Color(1f, 0.89f, 0.65f), 30);
        CreateLabel("10-beam center cluster", new Vector3(0f, -4.2f, 0f), 0.085f, new Color(1f, 0.89f, 0.65f), 30);
        CreateLabel("slow pooled refill", new Vector3(5.8f, -4.2f, 0f), 0.085f, new Color(1f, 0.89f, 0.65f), 30);

        EditorSceneManager.SaveScene(scene, ScenePath);
        EnsureSceneInBuildSettings();
    }

    private static void CreateBatchExample(GameObject batchPrefab, Transform parent, string name, Vector3 position, Vector2 areaSize, int maximum, float interval, int seed, float minimumLength, float maximumLength, float falloff, float width, float intensity)
    {
        var instance = PrefabUtility.InstantiatePrefab(batchPrefab) as GameObject;
        instance.name = name;
        instance.transform.SetParent(parent);
        instance.transform.localPosition = position;
        var area = instance.GetComponent<BoxCollider2D>();
        area.size = areaSize;
        var batch = instance.GetComponent<TyndallLightShaftBatch>();
        var template = AssetDatabase.LoadAssetAtPath<GameObject>(ShaftPrefabPath).GetComponent<TyndallLightShaft>();
        ConfigureBatch(batch, template, area, maximum, interval, seed, minimumLength, maximumLength, falloff, 0f, -17f, width, 5f, 8f, 0.15f, intensity);
    }

    private static void ConfigureBatch(TyndallLightShaftBatch batch, TyndallLightShaft template, BoxCollider2D area, int maximum, float interval, int seed, float minimumLength, float maximumLength, float falloff, float randomness, float angle, float width, float minimumLifetime, float maximumLifetime, float fadeIn, float intensity)
    {
        var serialized = new SerializedObject(batch);
        serialized.FindProperty("beamTemplate").objectReferenceValue = template;
        serialized.FindProperty("emissionArea").objectReferenceValue = area;
        serialized.FindProperty("maxActiveBeams").intValue = maximum;
        serialized.FindProperty("spawnInterval").floatValue = interval;
        serialized.FindProperty("randomSeed").intValue = seed;
        serialized.FindProperty("minLength").floatValue = minimumLength;
        serialized.FindProperty("maxLength").floatValue = maximumLength;
        serialized.FindProperty("centerLengthFalloff").floatValue = falloff;
        serialized.FindProperty("lengthRandomness").floatValue = randomness;
        serialized.FindProperty("beamAngleZ").floatValue = angle;
        serialized.FindProperty("beamWidth").floatValue = width;
        serialized.FindProperty("minLifetime").floatValue = minimumLifetime;
        serialized.FindProperty("maxLifetime").floatValue = maximumLifetime;
        serialized.FindProperty("fadeInRatio").floatValue = fadeIn;
        serialized.FindProperty("targetIntensity").floatValue = intensity;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void CreateCamera()
    {
        var cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        cameraObject.transform.position = new Vector3(0f, 0.3f, -10f);
        var camera = cameraObject.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 5.4f;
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
