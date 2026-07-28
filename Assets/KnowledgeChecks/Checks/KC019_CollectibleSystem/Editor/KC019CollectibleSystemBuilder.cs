using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class KC019CollectibleSystemBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC019_CollectibleSystem";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string SceneAPath = SceneDirectory + "/KC019_CollectibleSystem_A.unity";
    private const string SceneBPath = SceneDirectory + "/KC019_CollectibleSystem_B.unity";
    private const string CommonCollectiblePrefabDirectory = "Assets/Common/Prefabs/Collectibles";
    private const string CollectiblePrefabPath = CommonCollectiblePrefabDirectory + "/Collectible.prefab";
    private const string SolidObstaclePrefabPath = "Assets/Common/Prefabs/Environment/SolidObstacle.prefab";
    private const string OneWayPlatformPrefabPath = "Assets/Common/Prefabs/Environment/OneWayPlatform.prefab";
    private const string PlayerPrefabPath = "Assets/Common/Prefabs/Characters/Player.prefab";
    private const string TimeRewindManagerPrefabPath = "Assets/Common/Prefabs/Systems/TimeRewindManager.prefab";
    private const string LevelDoorPrefabPath = "Assets/Common/Prefabs/LevelFlow/LevelDoor.prefab";

    [MenuItem("Tools/KC019/Build Or Rebuild Collectible System Assets")]
    public static void BuildOrRebuild()
    {
        EnsureDirectories();
        var collectiblePrefab = BuildOrRebuildCollectiblePrefab();
        BuildSceneA(collectiblePrefab);
        BuildSceneB(collectiblePrefab);
        EnsureScenesInBuildSettings();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }

    private static void EnsureDirectories()
    {
        Directory.CreateDirectory(SceneDirectory);
        Directory.CreateDirectory(CommonCollectiblePrefabDirectory);
    }

    private static GameObject BuildOrRebuildCollectiblePrefab()
    {
        var root = new GameObject("Collectible");

        var collider = root.AddComponent<BoxCollider2D>();
        collider.isTrigger = true;
        collider.size = new Vector2(1.2f, 1.2f);

        var rigidbody = root.AddComponent<Rigidbody2D>();
        rigidbody.bodyType = RigidbodyType2D.Kinematic;
        rigidbody.gravityScale = 0f;
        rigidbody.constraints = RigidbodyConstraints2D.FreezeRotation;

        root.AddComponent<Collectible>();

        var uncollectedVisual = new GameObject("Visual_Uncollected");
        uncollectedVisual.transform.SetParent(root.transform, false);
        var uncollectedRenderer = uncollectedVisual.AddComponent<SpriteRenderer>();
        uncollectedRenderer.sprite = LoadReferenceSprite();
        uncollectedRenderer.color = new Color(1f, 0.88f, 0.24f, 1f);
        uncollectedRenderer.sortingOrder = 4;
        uncollectedVisual.transform.localScale = new Vector3(0.65f, 0.65f, 1f);

        var collectedFrame = new GameObject("Visual_CollectedFrame");
        collectedFrame.transform.SetParent(root.transform, false);
        CreateFrameBar("Top", collectedFrame.transform, new Vector3(0f, 0.38f, 0f), new Vector3(0.8f, 0.12f, 1f));
        CreateFrameBar("Bottom", collectedFrame.transform, new Vector3(0f, -0.38f, 0f), new Vector3(0.8f, 0.12f, 1f));
        CreateFrameBar("Left", collectedFrame.transform, new Vector3(-0.38f, 0f, 0f), new Vector3(0.12f, 0.8f, 1f));
        CreateFrameBar("Right", collectedFrame.transform, new Vector3(0.38f, 0f, 0f), new Vector3(0.12f, 0.8f, 1f));
        collectedFrame.SetActive(false);

        var serializedObject = new SerializedObject(root.GetComponent<Collectible>());
        serializedObject.FindProperty("triggerCollider").objectReferenceValue = collider;
        serializedObject.FindProperty("body").objectReferenceValue = rigidbody;
        serializedObject.FindProperty("uncollectedVisualRoot").objectReferenceValue = uncollectedVisual;
        serializedObject.FindProperty("collectedVisualRoot").objectReferenceValue = collectedFrame;
        serializedObject.FindProperty("fragmentSpriteRenderer").objectReferenceValue = uncollectedRenderer;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, CollectiblePrefabPath);
        Object.DestroyImmediate(root);
        return prefab;
    }

    private static void BuildSceneA(GameObject collectiblePrefab)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC019_CollectibleSystem_A";

        var player = CreateSharedSceneScaffold(new Vector3(-7.25f, -1.55f, 0f), -12f, 12f);
        CreateGround("Ground_A", new Vector3(0f, -3f, 0f), new Vector3(24f, 1f, 1f));

        CreateDoor(
            "Door_A_To_B",
            "A_Door_1",
            new Vector3(-7.25f, -1.55f, 0f),
            SceneBPath,
            "B_Door_1",
            true,
            new Color(0.2f, 0.67f, 1f, 1f));

        CreateCollectible(collectiblePrefab, "Collectible_A_01", new Vector3(-4.5f, -1.6f, 0f), "fragment_001");
        CreateCollectible(collectiblePrefab, "Collectible_A_02", new Vector3(-1.25f, -1.6f, 0f), "fragment_002");
        CreateCollectible(collectiblePrefab, "Collectible_A_03", new Vector3(3.5f, -1.6f, 0f), "fragment_003");

        ConfigureCameraTarget(player);
        EditorSceneManager.SaveScene(scene, SceneAPath);
    }

    private static void BuildSceneB(GameObject collectiblePrefab)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC019_CollectibleSystem_B";

        var player = CreateSharedSceneScaffold(new Vector3(-7.25f, -1.55f, 0f), -12f, 12f);
        CreateGround("Ground_B", new Vector3(0f, -3f, 0f), new Vector3(24f, 1f, 1f));

        CreateDoor(
            "Door_B_To_A",
            "B_Door_1",
            new Vector3(-7.25f, -1.55f, 0f),
            SceneAPath,
            "A_Door_1",
            true,
            new Color(0.96f, 0.76f, 0.22f, 1f));

        CreateCollectible(collectiblePrefab, "Collectible_B_01", new Vector3(-2.75f, -1.6f, 0f), "fragment_004");
        CreateCollectible(collectiblePrefab, "Collectible_B_02", new Vector3(2.25f, -1.6f, 0f), "fragment_005");

        ConfigureCameraTarget(player);
        EditorSceneManager.SaveScene(scene, SceneBPath);
    }

    private static GameObject CreateSharedSceneScaffold(Vector3 playerPosition, float leftBoundaryX, float rightBoundaryX)
    {
        CreateMainCamera(leftBoundaryX, rightBoundaryX);

        var bootstrap = new GameObject("LevelSceneBootstrap");
        bootstrap.AddComponent<LevelSceneBootstrap>();

        var debugController = new GameObject("KC019CollectibleSlotDebugController");
        debugController.AddComponent<KC019CollectibleSlotDebugController>();

        PrefabUtility.InstantiatePrefab(LoadPrefab(TimeRewindManagerPrefabPath));

        var player = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(PlayerPrefabPath));
        player.name = "Player";
        player.transform.position = playerPosition;
        return player;
    }

    private static void CreateCollectible(GameObject collectiblePrefab, string name, Vector3 position, string fragmentId)
    {
        var collectibleObject = (GameObject)PrefabUtility.InstantiatePrefab(collectiblePrefab);
        collectibleObject.name = name;
        collectibleObject.transform.position = position;

        var serializedObject = new SerializedObject(collectibleObject.GetComponent<Collectible>());
        serializedObject.FindProperty("fragmentId").stringValue = fragmentId;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();

    }

    private static void CreateFrameBar(string name, Transform parent, Vector3 localPosition, Vector3 localScale)
    {
        var bar = new GameObject(name);
        bar.transform.SetParent(parent, false);
        bar.transform.localPosition = localPosition;
        bar.transform.localScale = localScale;

        var renderer = bar.AddComponent<SpriteRenderer>();
        renderer.sprite = LoadReferenceSprite();
        renderer.color = new Color(0.56f, 0.58f, 0.64f, 1f);
        renderer.sortingOrder = 4;
    }

    private static void ConfigureCameraTarget(GameObject player)
    {
        var camera = Camera.main;
        if (camera == null)
        {
            return;
        }

        var follow = camera.GetComponent<CameraFollowPlayer2D>();
        if (follow == null)
        {
            return;
        }

        var serializedObject = new SerializedObject(follow);
        serializedObject.FindProperty("target").objectReferenceValue = player.transform;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void CreateMainCamera(float leftBoundaryX, float rightBoundaryX)
    {
        var cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        cameraObject.transform.position = new Vector3(0f, -0.2f, -10f);

        var camera = cameraObject.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 5f;
        camera.backgroundColor = new Color(0.11f, 0.12f, 0.16f, 1f);

        cameraObject.AddComponent<AudioListener>();
        var follow = cameraObject.AddComponent<CameraFollowPlayer2D>();
        var serializedObject = new SerializedObject(follow);
        serializedObject.FindProperty("leftBoundaryX").floatValue = leftBoundaryX;
        serializedObject.FindProperty("rightBoundaryX").floatValue = rightBoundaryX;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void CreateGround(string name, Vector3 position, Vector3 scale)
    {
        var ground = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(SolidObstaclePrefabPath));
        ground.name = name;
        ground.transform.position = position;
        ground.transform.localScale = scale;
    }

    private static void CreateDoor(
        string name,
        string doorId,
        Vector3 position,
        string targetLevel,
        string targetDoorId,
        bool isDefaultEntry,
        Color color)
    {
        var doorObject = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(LevelDoorPrefabPath));
        doorObject.name = name;
        doorObject.transform.position = position;
        doorObject.transform.localScale = new Vector3(1.25f, 2.2f, 1f);

        var spriteRenderer = doorObject.GetComponent<SpriteRenderer>();
        var collider = doorObject.GetComponent<BoxCollider2D>();
        var door = doorObject.GetComponent<LevelDoor>();
        if (spriteRenderer == null || collider == null || door == null)
        {
            throw new System.InvalidOperationException($"LevelDoor prefab at '{LevelDoorPrefabPath}' is missing a required component.");
        }

        spriteRenderer.color = color;
        collider.isTrigger = true;
        collider.size = new Vector2(1f, 1f);

        var serializedObject = new SerializedObject(door);
        serializedObject.FindProperty("doorId").stringValue = doorId;
        serializedObject.FindProperty("targetLevel").stringValue = targetLevel;
        serializedObject.FindProperty("targetDoorId").stringValue = targetDoorId;
        serializedObject.FindProperty("isDefaultEntry").boolValue = isDefaultEntry;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void EnsureScenesInBuildSettings()
    {
        var existingScenes = EditorBuildSettings.scenes.ToList();
        AddOrEnableScene(existingScenes, SceneAPath);
        AddOrEnableScene(existingScenes, SceneBPath);
        EditorBuildSettings.scenes = existingScenes.ToArray();
    }

    private static void AddOrEnableScene(System.Collections.Generic.List<EditorBuildSettingsScene> scenes, string scenePath)
    {
        for (var i = 0; i < scenes.Count; i++)
        {
            if (scenes[i].path != scenePath)
            {
                continue;
            }

            scenes[i] = new EditorBuildSettingsScene(scenePath, true);
            return;
        }

        scenes.Add(new EditorBuildSettingsScene(scenePath, true));
    }

    private static Sprite LoadReferenceSprite()
    {
        var prefab = LoadPrefab(OneWayPlatformPrefabPath);
        var spriteRenderer = prefab.GetComponent<SpriteRenderer>();
        if (spriteRenderer != null && spriteRenderer.sprite != null)
        {
            return spriteRenderer.sprite;
        }

        prefab = LoadPrefab(SolidObstaclePrefabPath);
        spriteRenderer = prefab.GetComponent<SpriteRenderer>();
        return spriteRenderer != null ? spriteRenderer.sprite : null;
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
}
