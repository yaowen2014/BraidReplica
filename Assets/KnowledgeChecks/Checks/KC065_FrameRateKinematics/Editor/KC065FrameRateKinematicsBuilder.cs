using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Builds the KC065 validation scene: one flat floor, one fixed camera, the production Player
/// prefab and the measurement probe. The scene is generated from this builder and holds no
/// artist-authored values, so a rebuild is safe; the Player prefab is only instantiated, never
/// modified.
///
/// Rebuild target: `Assets/KnowledgeChecks/Checks/KC065_FrameRateKinematics/Scenes/KC065_FrameRateKinematics.unity`
/// </summary>
public static class KC065FrameRateKinematicsBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC065_FrameRateKinematics";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string SpriteDirectory = CheckRoot + "/Sprites";
    private const string ScenePath = SceneDirectory + "/KC065_FrameRateKinematics.unity";
    private const string SimulatedRewriteScenePath = SceneDirectory + "/KC065_SimulatedRewrite.unity";
    private const string SpritePath = SpriteDirectory + "/KC065_White.png";
    private const string PlayerPrefabPath = "Assets/Common/Prefabs/Characters/Player.prefab";
    private const string NoFrictionMaterialPath = "Assets/Common/PhysicsMaterials/NoFriction.physicsMaterial2D";

    [MenuItem("Tools/KC065/Build Or Rebuild Simulated Rewrite Demo")]
    public static void BuildOrRebuildSimulatedRewriteDemo()
    {
        EnsureDirectories();
        AssetDatabase.Refresh();

        var squareSprite = BuildOrRebuildSquareSprite();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC065_SimulatedRewrite";

        var camera = CreateCamera();
        CreateGroundLane(squareSprite, "GroundA", floorTopY: 0f);
        CreateGroundLane(squareSprite, "GroundB", floorTopY: 5f);

        var naiveStart = new Vector2(-7f, 0.45f);
        var guardedStart = new Vector2(-7f, 5.45f);
        var naive = CreateDemoBody(squareSprite, "A_NaiveSimulatedWrite", naiveStart, new Color(0.95f, 0.35f, 0.35f));
        var guarded = CreateDemoBody(squareSprite, "B_GuardedSimulatedWrite", guardedStart, new Color(0.4f, 0.9f, 0.45f));

        CreateLabel("LabelA", "A：每个固定步都写 simulated = true（朴素写法）", new Vector2(0f, 1.6f));
        CreateLabel("LabelB", "B：仅在值不同时写（边沿写法）", new Vector2(0f, 7.1f));

        var demoObject = new GameObject("SimulatedRewriteDemo");
        demoObject.AddComponent<KC065SimulatedRewriteDemo>().Configure(naive, guarded, camera, naiveStart, guardedStart);

        EditorSceneManager.SaveScene(scene, SimulatedRewriteScenePath);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[KC065] 朴素两体对照场景已生成: {SimulatedRewriteScenePath}");
    }

    private static void CreateGroundLane(Sprite sprite, string objectName, float floorTopY)
    {
        var thickness = KC065FrameRateKinematicsLayout.GroundThickness;
        var ground = CreateVisualBox(
            objectName,
            sprite,
            new Vector2(0f, floorTopY - thickness * 0.5f),
            new Vector2(KC065FrameRateKinematicsLayout.GroundWidth, thickness),
            new Color(0.25f, 0.35f, 0.3f));
        var collider = ground.AddComponent<BoxCollider2D>();
        collider.size = Vector2.one;
        var material = AssetDatabase.LoadAssetAtPath<PhysicsMaterial2D>(NoFrictionMaterialPath);
        if (material != null)
        {
            collider.sharedMaterial = material;
        }
    }

    private static Rigidbody2D CreateDemoBody(Sprite sprite, string objectName, Vector2 position, Color color)
    {
        var bodyObject = new GameObject(objectName);
        bodyObject.transform.position = new Vector3(position.x, position.y, 0f);
        var renderer = bodyObject.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.color = color;
        var box = bodyObject.AddComponent<BoxCollider2D>();
        box.size = new Vector2(0.6f, 1f);
        var body = bodyObject.AddComponent<Rigidbody2D>();
        body.gravityScale = 0f;
        body.interpolation = RigidbodyInterpolation2D.Interpolate;
        return body;
    }

    [MenuItem("Tools/KC065/Build Or Rebuild Frame Rate Kinematics")]
    public static void BuildOrRebuild()
    {
        EnsureDirectories();
        AssetDatabase.Refresh();

        var squareSprite = BuildOrRebuildSquareSprite();
        var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        if (playerPrefab == null)
        {
            throw new FileNotFoundException($"Missing Player prefab: {PlayerPrefabPath}");
        }

        if (File.Exists(ScenePath))
        {
            Debug.Log($"[KC065] 重新生成生成式场景（无美术手工值）: {ScenePath}");
        }

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC065_FrameRateKinematics";

        var camera = CreateCamera();
        CreateGround(squareSprite);
        CreateDistanceMarkers(squareSprite);

        var player = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab);
        player.name = "Player";
        var start = KC065FrameRateKinematicsLayout.PlayerStart;
        player.transform.position = new Vector3(start.x, start.y, 0f);

        var controller = player.GetComponent<PlayerController>();
        var body = player.GetComponent<Rigidbody2D>();
        if (controller == null || body == null)
        {
            throw new FileNotFoundException("The common Player prefab must contain PlayerController and Rigidbody2D.");
        }

        var probeObject = new GameObject("FrameRateKinematicsProbe");
        probeObject.AddComponent<KC065FrameRateKinematicsProbe>().Configure(controller, body, camera);

        var beforeProbeObject = new GameObject("StepTraceBeforeProbe");
        beforeProbeObject.AddComponent<KC065StepTraceBeforeProbe>().Configure(body);

        EditorSceneManager.SaveScene(scene, ScenePath);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Selection.activeGameObject = player;
        Debug.Log($"[KC065] 场景已生成: {ScenePath}（玩家起点 x={start.x}）");
    }

    private static void EnsureDirectories()
    {
        Directory.CreateDirectory(CheckRoot);
        Directory.CreateDirectory(SceneDirectory);
        Directory.CreateDirectory(SpriteDirectory);
    }

    private static Sprite BuildOrRebuildSquareSprite()
    {
        var texture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        texture.SetPixel(0, 0, Color.white);
        texture.Apply();
        File.WriteAllBytes(SpritePath, texture.EncodeToPNG());
        Object.DestroyImmediate(texture);

        AssetDatabase.ImportAsset(SpritePath, ImportAssetOptions.ForceUpdate);
        var importer = (TextureImporter)AssetImporter.GetAtPath(SpritePath);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.spritePixelsPerUnit = 1f;
        importer.filterMode = FilterMode.Point;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();

        return AssetDatabase.LoadAssetAtPath<Sprite>(SpritePath);
    }

    private static Camera CreateCamera()
    {
        var cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        cameraObject.transform.position = new Vector3(
            0f,
            KC065FrameRateKinematicsLayout.CameraCenterY,
            KC065FrameRateKinematicsLayout.CameraZ);
        var camera = cameraObject.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = KC065FrameRateKinematicsLayout.CameraOrthographicSize;
        camera.backgroundColor = new Color(0.06f, 0.09f, 0.15f, 1f);
        return camera;
    }

    private static void CreateGround(Sprite sprite)
    {
        var thickness = KC065FrameRateKinematicsLayout.GroundThickness;
        var centre = new Vector2(0f, KC065FrameRateKinematicsLayout.GroundTopY - thickness * 0.5f);
        var ground = CreateVisualBox(
            "Ground",
            sprite,
            centre,
            new Vector2(KC065FrameRateKinematicsLayout.GroundWidth, thickness),
            new Color(0.25f, 0.35f, 0.3f));
        var collider = ground.AddComponent<BoxCollider2D>();
        collider.size = Vector2.one;
        var material = AssetDatabase.LoadAssetAtPath<PhysicsMaterial2D>(NoFrictionMaterialPath);
        if (material != null)
        {
            // A flat, frictionless floor removes contact friction as a second variable.
            collider.sharedMaterial = material;
        }
    }

    private static void CreateDistanceMarkers(Sprite sprite)
    {
        // A visual ruler so the run can also be judged by eye, not only by the reports.
        for (var x = -10f; x <= 10f; x += 5f)
        {
            CreateVisualBox(
                $"Marker_{x:0}",
                sprite,
                new Vector2(x, KC065FrameRateKinematicsLayout.GroundTopY + 0.25f),
                new Vector2(0.06f, 0.5f),
                new Color(0.85f, 0.9f, 1f, 0.9f));
            CreateLabel($"MarkerLabel_{x:0}", $"x={x:0}", new Vector2(x, 1.4f));
        }

        CreateVisualBox(
            "StartLine",
            sprite,
            new Vector2(KC065FrameRateKinematicsLayout.PlayerStartX, KC065FrameRateKinematicsLayout.GroundTopY + 0.6f),
            new Vector2(0.08f, 1.2f),
            new Color(0.95f, 0.85f, 0.35f, 0.9f));
        CreateLabel(
            "StartLabel",
            $"start x={KC065FrameRateKinematicsLayout.PlayerStartX:0}",
            new Vector2(KC065FrameRateKinematicsLayout.PlayerStartX, 2.2f));
    }

    private static GameObject CreateVisualBox(string objectName, Sprite sprite, Vector2 position, Vector2 size, Color color)
    {
        var box = new GameObject(objectName);
        box.transform.position = position;
        box.transform.localScale = new Vector3(size.x, size.y, 1f);
        var renderer = box.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.color = color;
        return box;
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
    }
}
