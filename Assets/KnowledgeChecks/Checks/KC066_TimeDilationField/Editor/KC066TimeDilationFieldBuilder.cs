using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 生成 KC066 的验证场景：一个时间减速环（只读时间场）+ 一个 kinematic 探针 + 固定的相机与说明标签。
/// 场景完全由本 Builder 生成，没有美术手工值，因此重建是安全的。
///
/// 重建入口：Tools/KC066/Build Or Rebuild Time Dilation Field Scene
/// 目标场景：Assets/KnowledgeChecks/Checks/KC066_TimeDilationField/Scenes/KC066_TimeDilationField.unity
/// </summary>
public static class KC066TimeDilationFieldBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC066_TimeDilationField";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string ScenePath = SceneDirectory + "/KC066_TimeDilationField.unity";

    private const float RingRadius = 3f;
    private const float CenterSlowdown = 0.9f;
    private const float PlateauRatio = 0.7f;
    private const float CameraOrthographicSize = 6.5f;

    [MenuItem("Tools/KC066/Build Or Rebuild Time Dilation Field Scene")]
    public static void BuildOrRebuildScene()
    {
        EnsureDirectories();

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var field = CreateRingField();
        CreateCamera();
        CreateProbe(field);
        CreateLabels();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene, ScenePath);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log($"[KC066] 已生成场景：{ScenePath}");
        Selection.activeObject = AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath);
    }

    private static TimeDilationRingField CreateRingField()
    {
        var ring = new GameObject("TimeDilationRing");
        ring.transform.position = Vector3.zero;
        var field = ring.AddComponent<TimeDilationRingField>();
        var serialized = new SerializedObject(field);
        serialized.FindProperty("radius").floatValue = RingRadius;
        serialized.FindProperty("centerSlowdown").floatValue = CenterSlowdown;
        serialized.FindProperty("plateauRatio").floatValue = PlateauRatio;
        serialized.ApplyModifiedPropertiesWithoutUndo();

        CreateRingOutline(ring.transform, "RingOutline", RingRadius, new Color(0.3f, 0.8f, 1f, 0.95f), 0.06f);
        CreateRingOutline(ring.transform, "PlateauOutline", RingRadius * PlateauRatio, new Color(0.3f, 0.8f, 1f, 0.35f), 0.03f);
        return field;
    }

    private static void CreateRingOutline(Transform parent, string name, float circleRadius, Color color, float width)
    {
        const int segments = 96;
        var outline = new GameObject(name);
        outline.transform.SetParent(parent, false);
        var line = outline.AddComponent<LineRenderer>();
        line.useWorldSpace = true;
        line.loop = true;
        line.positionCount = segments;
        line.startWidth = width;
        line.endWidth = width;
        line.startColor = color;
        line.endColor = color;
        line.material = new Material(Shader.Find("Sprites/Default"));
        line.sortingOrder = 5;

        var center = parent.position;
        for (var i = 0; i < segments; i++)
        {
            var angle = i / (float)segments * Mathf.PI * 2f;
            line.SetPosition(i, center + new Vector3(Mathf.Cos(angle) * circleRadius, Mathf.Sin(angle) * circleRadius, 0f));
        }
    }

    private static void CreateProbe(TimeDilationRingField field)
    {
        var probeObject = new GameObject("TimeDilationProbe");
        probeObject.transform.position = field.Center + new Vector2(-(RingRadius + 2f), 1f);

        var body = probeObject.AddComponent<Rigidbody2D>();
        body.bodyType = RigidbodyType2D.Kinematic;
        body.simulated = true;
        body.gravityScale = 0f;

        var collider = probeObject.AddComponent<CircleCollider2D>();
        collider.isTrigger = true;
        collider.radius = 0.18f;

        var probe = probeObject.AddComponent<KC066TimeDilationProbe>();
        var serialized = new SerializedObject(probe);
        serialized.FindProperty("field").objectReferenceValue = field;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void CreateCamera()
    {
        var cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        cameraObject.transform.position = new Vector3(0f, 0f, -10f);
        var camera = cameraObject.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = CameraOrthographicSize;
        camera.backgroundColor = new Color(0.07f, 0.09f, 0.12f, 1f);
        cameraObject.AddComponent<AudioListener>();
    }

    private static void CreateLabels()
    {
        CreateLabel(
            "TitleLabel",
            "KC066 · 时间减速环（只验算术）\n环内时间变慢：f = 1 - 减速；环边 f=1，环心最慢",
            new Vector2(0f, 5.2f));
        CreateLabel(
            "HintLabel",
            "1 环外起点 / 2 环边缘起点 / 3 环心起点　R 重置\n判据：HUD 上两条解析残差应≈0；同一段距离在环内用掉的世界时间 t 应明显更大",
            new Vector2(0f, 4.3f));
        CreateLabel(
            "CenterLabel",
            "环心 f=0.1（慢十倍）",
            new Vector2(0f, 0.55f));
    }

    private static void CreateLabel(string objectName, string text, Vector2 position)
    {
        var label = new GameObject(objectName);
        label.transform.position = position;
        var mesh = label.AddComponent<TextMesh>();
        mesh.text = text;
        mesh.characterSize = 0.06f;
        mesh.fontSize = 32;
        mesh.anchor = TextAnchor.MiddleCenter;
        mesh.alignment = TextAlignment.Center;
        mesh.color = new Color(0.9f, 0.95f, 1f);
        mesh.GetComponent<MeshRenderer>().sortingOrder = 20;
    }

    private static void EnsureDirectories()
    {
        if (!Directory.Exists(SceneDirectory))
        {
            Directory.CreateDirectory(SceneDirectory);
        }
    }
}
