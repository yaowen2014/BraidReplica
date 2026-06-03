using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class KC017LevelDoorSpawnPointsBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC017_LevelDoorSpawnPoints";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string SceneAPath = SceneDirectory + "/KC017_LevelDoorSpawnPoints_A.unity";
    private const string SceneBPath = SceneDirectory + "/KC017_LevelDoorSpawnPoints_B.unity";
    private const string SolidObstaclePrefabPath = "Assets/Common/Prefabs/Environment/SolidObstacle.prefab";
    private const string OneWayPlatformPrefabPath = "Assets/Common/Prefabs/Environment/OneWayPlatform.prefab";
    private const string PlayerPrefabPath = "Assets/Common/Prefabs/Characters/Player.prefab";
    private const string TimeRewindManagerPrefabPath = "Assets/Common/Prefabs/Systems/TimeRewindManager.prefab";

    [MenuItem("Tools/KC017/Build Or Rebuild Level Door Spawn Point Assets")]
    public static void BuildOrRebuild()
    {
        EnsureDirectories();
        BuildSceneA();
        BuildSceneB();
        EnsureScenesInBuildSettings();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }

    private static void EnsureDirectories()
    {
        Directory.CreateDirectory(SceneDirectory);
    }

    private static void BuildSceneA()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC017_LevelDoorSpawnPoints_A";

        var player = CreateSharedSceneScaffold("A", new Vector3(-6.5f, -1.55f, 0f), -11f, 11f);
        CreateGround("Ground_A", new Vector3(0f, -3f, 0f), new Vector3(23f, 1f, 1f));

        CreateDoor(
            "Door_A_1",
            "A_Door_1",
            new Vector3(-6.5f, -1.55f, 0f),
            SceneBPath,
            "B_Door_1",
            true,
            new Color(0.18f, 0.64f, 1f, 1f));
        CreateDoor(
            "Door_A_2",
            "A_Door_2",
            new Vector3(0f, -1.55f, 0f),
            SceneBPath,
            "B_Door_2",
            false,
            new Color(0.76f, 0.34f, 0.95f, 1f));
        CreateDoor(
            "Door_A_Invalid",
            "A_Door_Invalid",
            new Vector3(6.5f, -1.55f, 0f),
            SceneBPath,
            "B_Door_Missing",
            false,
            new Color(1f, 0.47f, 0.3f, 1f));

        ConfigureCameraTarget(player);
        EditorSceneManager.SaveScene(scene, SceneAPath);
    }

    private static void BuildSceneB()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC017_LevelDoorSpawnPoints_B";

        var player = CreateSharedSceneScaffold("B", new Vector3(-6.5f, -1.55f, 0f), -11f, 11f);
        CreateGround("Ground_B", new Vector3(0f, -3f, 0f), new Vector3(23f, 1f, 1f));

        CreateDoor(
            "Door_B_1",
            "B_Door_1",
            new Vector3(-6.5f, -1.55f, 0f),
            SceneAPath,
            "A_Door_1",
            true,
            new Color(0.18f, 0.64f, 1f, 1f));
        CreateDoor(
            "Door_B_2",
            "B_Door_2",
            new Vector3(0f, -1.55f, 0f),
            SceneAPath,
            "A_Door_2",
            false,
            new Color(0.95f, 0.78f, 0.2f, 1f));

        ConfigureCameraTarget(player);
        EditorSceneManager.SaveScene(scene, SceneBPath);
    }

    private static GameObject CreateSharedSceneScaffold(string sceneSuffix, Vector3 playerPosition, float leftBoundaryX, float rightBoundaryX)
    {
        CreateMainCamera(leftBoundaryX, rightBoundaryX);

        var bootstrap = new GameObject($"LevelSceneBootstrap_{sceneSuffix}");
        bootstrap.AddComponent<LevelSceneBootstrap>();

        PrefabUtility.InstantiatePrefab(LoadPrefab(TimeRewindManagerPrefabPath));

        var player = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(PlayerPrefabPath));
        player.name = "Player";
        player.transform.position = playerPosition;
        return player;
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
        camera.backgroundColor = new Color(0.13f, 0.14f, 0.18f, 1f);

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
        var doorObject = new GameObject(name);
        doorObject.transform.position = position;

        var spriteRenderer = doorObject.AddComponent<SpriteRenderer>();
        spriteRenderer.sprite = LoadReferenceSprite();
        spriteRenderer.color = color;
        doorObject.transform.localScale = new Vector3(1.25f, 2.2f, 1f);

        var collider = doorObject.AddComponent<BoxCollider2D>();
        collider.isTrigger = true;
        collider.size = new Vector2(1f, 1f);
        collider.offset = new Vector2(0f, 0.05f);

        var door = doorObject.AddComponent<LevelDoor>();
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
