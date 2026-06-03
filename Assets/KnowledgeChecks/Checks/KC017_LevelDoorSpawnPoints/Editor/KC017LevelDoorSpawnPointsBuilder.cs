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

        var player = CreateSharedSceneScaffold("A", new Vector3(-8f, -1.5f, 0f), -11f, 11f);
        CreateGround("Ground_A", new Vector3(0f, -3f, 0f), new Vector3(23f, 1f, 1f));

        CreateSpawnPoint("A_Default", new Vector3(-8f, -1.5f, 0f), true, new Color(0.36f, 0.85f, 0.42f, 1f));
        CreateSpawnPoint("A_ReturnFromB", new Vector3(8f, -1.5f, 0f), false, new Color(0.95f, 0.78f, 0.2f, 1f));

        CreateDoor(
            "Door_To_B_Entry1",
            new Vector3(-4.5f, -1.55f, 0f),
            SceneBPath,
            "B_Entry_1",
            new Color(0.18f, 0.64f, 1f, 1f));
        CreateDoor(
            "Door_To_B_Entry2",
            new Vector3(0f, -1.55f, 0f),
            SceneBPath,
            "B_Entry_2",
            new Color(0.76f, 0.34f, 0.95f, 1f));
        CreateDoor(
            "Door_To_B_InvalidSpawn",
            new Vector3(4.5f, -1.55f, 0f),
            SceneBPath,
            "B_Missing_Spawn",
            new Color(1f, 0.47f, 0.3f, 1f));

        ConfigureCameraTarget(player);
        EditorSceneManager.SaveScene(scene, SceneAPath);
    }

    private static void BuildSceneB()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC017_LevelDoorSpawnPoints_B";

        var player = CreateSharedSceneScaffold("B", new Vector3(0f, -1.5f, 0f), -11f, 11f);
        CreateGround("Ground_B", new Vector3(0f, -3f, 0f), new Vector3(23f, 1f, 1f));

        CreateSpawnPoint("B_Default", new Vector3(0f, -1.5f, 0f), true, new Color(0.36f, 0.85f, 0.42f, 1f));
        CreateSpawnPoint("B_Entry_1", new Vector3(-7f, -1.5f, 0f), false, new Color(0.18f, 0.64f, 1f, 1f));
        CreateSpawnPoint("B_Entry_2", new Vector3(7f, -1.5f, 0f), false, new Color(0.76f, 0.34f, 0.95f, 1f));

        CreateDoor(
            "Door_Back_To_A",
            new Vector3(4.5f, -1.55f, 0f),
            SceneAPath,
            "A_ReturnFromB",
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

    private static void CreateSpawnPoint(string spawnPointId, Vector3 position, bool isDefault, Color color)
    {
        var markerObject = new GameObject(spawnPointId);
        markerObject.transform.position = position;

        var spriteRenderer = markerObject.AddComponent<SpriteRenderer>();
        spriteRenderer.sprite = LoadReferenceSprite();
        spriteRenderer.color = color;
        markerObject.transform.localScale = new Vector3(0.55f, 0.55f, 1f);

        var spawnPoint = markerObject.AddComponent<LevelSpawnPoint>();
        var serializedObject = new SerializedObject(spawnPoint);
        serializedObject.FindProperty("spawnPointId").stringValue = spawnPointId;
        serializedObject.FindProperty("isDefault").boolValue = isDefault;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void CreateDoor(string name, Vector3 position, string targetLevel, string targetSpawnPointId, Color color)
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
        serializedObject.FindProperty("targetLevel").stringValue = targetLevel;
        serializedObject.FindProperty("targetSpawnPointId").stringValue = targetSpawnPointId;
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
