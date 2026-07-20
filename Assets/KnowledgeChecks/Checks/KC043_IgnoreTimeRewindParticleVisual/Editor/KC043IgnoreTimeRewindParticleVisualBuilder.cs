using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class KC043IgnoreTimeRewindParticleVisualBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC043_IgnoreTimeRewindParticleVisual";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string ScenePath = SceneDirectory + "/KC043_IgnoreTimeRewindParticleVisual.unity";
    private const string SolidObstaclePrefabPath = "Assets/Common/Prefabs/Environment/SolidObstacle.prefab";
    private const string TimeRewindManagerPrefabPath = "Assets/Common/Prefabs/Systems/TimeRewindManager.prefab";
    private const float DefaultDensity = 2.5f;

    [MenuItem("Tools/KC043/Build Or Rebuild IgnoreTimeRewind Particle Visual Scene")]
    public static void BuildOrRebuild()
    {
        Directory.CreateDirectory(SceneDirectory);

        var obstaclePrefab = LoadPrefab(SolidObstaclePrefabPath);
        var rewindManagerPrefab = LoadPrefab(TimeRewindManagerPrefabPath);
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC043_IgnoreTimeRewindParticleVisual";

        CreateCamera();
        PrefabUtility.InstantiatePrefab(rewindManagerPrefab);
        CreateLabel(
            "KC043 · IgnoreTimeRewind Green Particle Visual",
            new Vector3(0f, 6.5f, 0f),
            0.085f,
            Color.white);
        CreateLabel(
            "Hold Shift to enter time rewind. Green points are sampled only inside active particle-range SpriteRenderers.",
            new Vector3(0f, 5.8f, 0f),
            0.043f,
            new Color(0.78f, 0.82f, 0.86f, 1f));

        const float topRowY = 1.5f;
        CreateVisualSample(obstaclePrefab, "Normal_Control", "Normal object", "No IgnoreTimeRewind", new Vector3(-8f, topRowY, 0f), new Vector3(2.25f, 2.25f, 1f), false, 0f);
        CreateVisualSample(obstaclePrefab, "Immune_DensityZero", "Immune, density 0", "Pulse only; particles disabled", new Vector3(-4f, topRowY, 0f), new Vector3(2.25f, 2.25f, 1f), true, 0f);
        CreateVisualSample(obstaclePrefab, "Immune_DefaultDensity", "Immune, default density", "Recommended density", new Vector3(0f, topRowY, 0f), new Vector3(2.25f, 2.25f, 1f), true, DefaultDensity);
        CreateVisualSample(obstaclePrefab, "Immune_HighDensity", "Immune, high density", "More points per world unit²", new Vector3(4f, topRowY, 0f), new Vector3(2.25f, 2.25f, 1f), true, DefaultDensity * 2f);
        CreateVisualSample(obstaclePrefab, "Immune_DoubleArea", "Immune, double area", "Same density; about twice the points", new Vector3(8f, topRowY, 0f), new Vector3(4.5f, 2.25f, 1f), true, DefaultDensity);

        const float bottomRowY = -3.2f;
        CreateHiddenChildRangeSample(obstaclePrefab, new Vector3(-7f, bottomRowY, 0f));
        CreateSeparatedRendererRangeSample(obstaclePrefab, new Vector3(0f, bottomRowY, 0f));
        CreateExplicitRangeRendererSample(obstaclePrefab, new Vector3(7f, bottomRowY, 0f));

        EditorSceneManager.SaveScene(scene, ScenePath);
        EnsureSceneInBuildSettings();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }

    private static void CreateCamera()
    {
        var cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        cameraObject.transform.position = new Vector3(0f, 0f, -10f);

        var camera = cameraObject.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 7.5f;
        camera.backgroundColor = new Color(0.045f, 0.065f, 0.075f, 1f);
        cameraObject.AddComponent<AudioListener>();
    }

    private static void CreateVisualSample(
        GameObject prefab,
        string objectName,
        string title,
        string description,
        Vector3 position,
        Vector3 scale,
        bool isImmune,
        float density)
    {
        var sample = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        sample.name = objectName;
        sample.transform.position = position;
        sample.transform.localScale = scale;

        var renderer = sample.GetComponentInChildren<SpriteRenderer>();
        if (renderer == null)
        {
            throw new MissingComponentException($"{objectName} needs a SpriteRenderer to demonstrate the visual range.");
        }

        renderer.sortingOrder = 10;
        if (isImmune)
        {
            ConfigureParticleVisual(sample, density, null);
        }

        CreateRangeLabel(title, description, new[] { renderer }, density, isImmune, position.x, position.y - 2.1f);
    }

    private static void CreateHiddenChildRangeSample(GameObject prefab, Vector3 position)
    {
        var root = CreateRangeRoot("Immune_HiddenFarChild", position);
        var visibleRenderer = CreateChildVisual(prefab, root.transform, "VisibleRangeSprite", Vector3.zero, new Vector3(2.25f, 2.25f, 1f));
        var hiddenRenderer = CreateChildVisual(prefab, root.transform, "HiddenFarSprite", new Vector3(6f, 0f, 0f), new Vector3(2.25f, 2.25f, 1f));
        hiddenRenderer.gameObject.SetActive(false);

        ConfigureParticleVisual(root, DefaultDensity, null);
        CreateRangeLabel("Hidden far child", "Inactive child must not expand range", new[] { visibleRenderer }, DefaultDensity, true, position.x, position.y - 2.1f);
    }

    private static void CreateSeparatedRendererRangeSample(GameObject prefab, Vector3 position)
    {
        var root = CreateRangeRoot("Immune_SeparatedRenderers", position);
        var leftRenderer = CreateChildVisual(prefab, root.transform, "LeftSprite", new Vector3(-1.65f, 0f, 0f), new Vector3(1.25f, 2f, 1f));
        var rightRenderer = CreateChildVisual(prefab, root.transform, "RightSprite", new Vector3(1.65f, 0f, 0f), new Vector3(1.25f, 2f, 1f));

        ConfigureParticleVisual(root, DefaultDensity, null);
        CreateRangeLabel("Separated renderers", "No points in the middle gap", new[] { leftRenderer, rightRenderer }, DefaultDensity, true, position.x, position.y - 2.1f);
    }

    private static void CreateExplicitRangeRendererSample(GameObject prefab, Vector3 position)
    {
        var root = CreateRangeRoot("Immune_ExplicitRange", position);
        var selectedRenderer = CreateChildVisual(prefab, root.transform, "SelectedRangeSprite", Vector3.zero, new Vector3(2.25f, 2.25f, 1f));
        CreateChildVisual(prefab, root.transform, "ActiveFarSprite", new Vector3(7f, 0f, 0f), new Vector3(2.25f, 2.25f, 1f));

        ConfigureParticleVisual(root, DefaultDensity, new[] { selectedRenderer });
        CreateRangeLabel("Explicit range renderer", "Active far child is explicitly excluded", new[] { selectedRenderer }, DefaultDensity, true, position.x, position.y - 2.1f);
    }

    private static GameObject CreateRangeRoot(string name, Vector3 position)
    {
        var root = new GameObject(name);
        root.transform.position = position;
        return root;
    }

    private static SpriteRenderer CreateChildVisual(GameObject prefab, Transform parent, string name, Vector3 localPosition, Vector3 localScale)
    {
        var child = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        child.name = name;
        child.transform.SetParent(parent, false);
        child.transform.localPosition = localPosition;
        child.transform.localScale = localScale;

        var renderer = child.GetComponentInChildren<SpriteRenderer>();
        if (renderer == null)
        {
            throw new MissingComponentException($"{name} needs a SpriteRenderer to demonstrate the particle range.");
        }

        renderer.sortingOrder = 10;
        return renderer;
    }

    private static IgnoreTimeRewindVisual ConfigureParticleVisual(
        GameObject root,
        float density,
        SpriteRenderer[] explicitRangeRenderers)
    {
        if (root.GetComponent<IgnoreTimeRewind>() == null)
        {
            root.AddComponent<IgnoreTimeRewind>();
        }

        var visual = root.GetComponent<IgnoreTimeRewindVisual>();
        if (visual == null)
        {
            throw new MissingComponentException($"{root.name} did not receive IgnoreTimeRewindVisual.");
        }

        var serializedVisual = new SerializedObject(visual);
        serializedVisual.FindProperty("greenParticleDensity").floatValue = density;
        var rangeRenderersProperty = serializedVisual.FindProperty("particleRangeRenderers");
        rangeRenderersProperty.arraySize = explicitRangeRenderers?.Length ?? 0;
        if (explicitRangeRenderers != null)
        {
            for (var i = 0; i < explicitRangeRenderers.Length; i++)
            {
                rangeRenderersProperty.GetArrayElementAtIndex(i).objectReferenceValue = explicitRangeRenderers[i];
            }
        }

        serializedVisual.ApplyModifiedPropertiesWithoutUndo();
        return visual;
    }

    private static void CreateRangeLabel(
        string title,
        string description,
        SpriteRenderer[] rangeRenderers,
        float density,
        bool isImmune,
        float x,
        float y)
    {
        var area = rangeRenderers.Sum(renderer => renderer.bounds.size.x * renderer.bounds.size.y);
        var targetCount = isImmune ? area * density : 0f;
        var labelText = $"{title}\n{description}\nRenderers: {rangeRenderers.Length}; area: {area:0.##} world units²\nDensity: {density:0.##} / world unit²\nTarget: {targetCount:0.##} points";
        CreateLabel(
            labelText,
            new Vector3(x, y, 0f),
            0.028f,
            isImmune ? new Color(0.58f, 1f, 0.68f, 1f) : new Color(0.7f, 0.72f, 0.76f, 1f));
    }

    private static void CreateLabel(string text, Vector3 position, float characterSize, Color color)
    {
        var label = new GameObject("Label");
        label.transform.position = position;
        var textMesh = label.AddComponent<TextMesh>();
        textMesh.text = text;
        textMesh.anchor = TextAnchor.MiddleCenter;
        textMesh.alignment = TextAlignment.Center;
        textMesh.characterSize = characterSize;
        textMesh.fontSize = 42;
        textMesh.color = color;
        textMesh.GetComponent<MeshRenderer>().sortingOrder = 100;
    }

    private static GameObject LoadPrefab(string path)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null)
        {
            throw new FileNotFoundException($"Missing prefab at path: {path}");
        }

        return prefab;
    }

    private static void EnsureSceneInBuildSettings()
    {
        var scenes = EditorBuildSettings.scenes.ToList();
        var existingIndex = scenes.FindIndex(scene => scene.path == ScenePath);
        var sceneEntry = new EditorBuildSettingsScene(ScenePath, true);
        if (existingIndex >= 0)
        {
            scenes[existingIndex] = sceneEntry;
        }
        else
        {
            scenes.Add(sceneEntry);
        }

        EditorBuildSettings.scenes = scenes.ToArray();
    }
}
