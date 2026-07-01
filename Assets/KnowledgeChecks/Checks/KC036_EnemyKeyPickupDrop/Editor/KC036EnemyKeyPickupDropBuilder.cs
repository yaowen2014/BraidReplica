using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class KC036EnemyKeyPickupDropBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC036_EnemyKeyPickupDrop";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string ScenePath = SceneDirectory + "/KC036_EnemyKeyPickupDrop.unity";

    private const string PlayerPrefabPath = "Assets/Common/Prefabs/Characters/Player.prefab";
    private const string EnemyPrefabPath = "Assets/Common/Prefabs/Characters/PatrolEnemy.prefab";
    private const string DoorPrefabPath = "Assets/Common/Prefabs/Interactables/Door.prefab";
    private const string KeyPrefabPath = "Assets/Common/Prefabs/Interactables/Key.prefab";
    private const string SolidObstaclePrefabPath = "Assets/Common/Prefabs/Environment/SolidObstacle.prefab";
    private const string OneWayPlatformPrefabPath = "Assets/Common/Prefabs/Environment/OneWayPlatform.prefab";
    private const string TimeRewindManagerPrefabPath = "Assets/Common/Prefabs/Systems/TimeRewindManager.prefab";

    [MenuItem("Tools/KC036/Build Or Rebuild Enemy Key Pickup Drop Scene")]
    public static void BuildOrRebuild()
    {
        EnsureDirectories();
        BuildOrRebuildValidationScene();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }

    private static void EnsureDirectories()
    {
        Directory.CreateDirectory(CheckRoot);
        Directory.CreateDirectory(SceneDirectory);
    }

    private static void BuildOrRebuildValidationScene()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC036_EnemyKeyPickupDrop";

        CreateMainCamera(-22f, 36f);
        PrefabUtility.InstantiatePrefab(LoadPrefab(TimeRewindManagerPrefabPath));

        var player = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(PlayerPrefabPath));
        player.name = "Player";
        player.transform.position = new Vector3(-19f, -1.45f, 0f);
        ConfigureCameraTarget(player);

        CreateGround("Ground_Main", new Vector3(7f, -3f, 0f), new Vector3(58f, 1f, 1f));
        CreateGround("Left_Boundary", new Vector3(-22f, -0.25f, 0f), new Vector3(1f, 8f, 1f));
        CreateGround("Right_Boundary", new Vector3(36f, -0.25f, 0f), new Vector3(1f, 8f, 1f));

        CreateOneWayPlatform("GroundPickup_StompPerch", new Vector3(-1f, 0.75f, 0f), new Vector3(6f, 0.5f, 1f));
        CreateOneWayPlatform("Access_Step_01", new Vector3(11.5f, -0.15f, 0f), new Vector3(3f, 0.5f, 1f));
        CreateOneWayPlatform("Access_Step_02", new Vector3(15f, 0.75f, 0f), new Vector3(3f, 0.5f, 1f));
        CreateGround("AirPickup_Ledge", new Vector3(19.5f, 1.1f, 0f), new Vector3(4f, 0.75f, 1f));
        CreateOneWayPlatform("AirPickup_StompPerch", new Vector3(26f, 1.4f, 0f), new Vector3(4f, 0.5f, 1f));

        CreateKey("Key_GroundPrimary", new Vector3(-10f, -1.15f, 0f));
        CreateKey("Key_GroundIgnored", new Vector3(-5.5f, -1.15f, 0f));
        CreateKey("Key_Airborne", new Vector3(22.1f, 0.55f, 0f));

        CreateDoor("Door_PlayerOnly", new Vector3(5.5f, -1f, 0f));

        CreateEnemy(
            "Enemy_GroundCarrier",
            new Vector3(-14f, -2.05f, 0f),
            1.5f,
            EnemyPatrol.HorizontalDirection.Right,
            EnemyPatrol.PlatformEdgeBehavior.TurnBack);

        CreateEnemy(
            "Enemy_AirCarrier",
            new Vector3(18.4f, 1.55f, 0f),
            1.5f,
            EnemyPatrol.HorizontalDirection.Right,
            EnemyPatrol.PlatformEdgeBehavior.WalkOff);

        CreateEnemy(
            "Enemy_Repickup",
            new Vector3(31f, -2.05f, 0f),
            1.2f,
            EnemyPatrol.HorizontalDirection.Left,
            EnemyPatrol.PlatformEdgeBehavior.TurnBack);

        EditorSceneManager.SaveScene(scene, ScenePath);
        EnsureSceneInBuildSettings();
    }

    private static void CreateKey(string name, Vector3 position)
    {
        var key = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(KeyPrefabPath));
        key.name = name;
        key.transform.position = position;
    }

    private static void CreateDoor(string name, Vector3 position)
    {
        var door = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(DoorPrefabPath));
        door.name = name;
        door.transform.position = position;
    }

    private static EnemyPatrol CreateEnemy(
        string name,
        Vector3 position,
        float moveSpeed,
        EnemyPatrol.HorizontalDirection facingDirection,
        EnemyPatrol.PlatformEdgeBehavior edgeBehavior)
    {
        var enemyObject = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(EnemyPrefabPath));
        enemyObject.name = name;
        enemyObject.transform.position = position;

        var enemy = enemyObject.GetComponent<EnemyPatrol>();
        if (enemy == null)
        {
            return null;
        }

        var serializedEnemy = new SerializedObject(enemy);
        serializedEnemy.FindProperty("moveSpeed").floatValue = moveSpeed;
        serializedEnemy.FindProperty("platformEdgeBehavior").enumValueIndex = (int)edgeBehavior;
        serializedEnemy.FindProperty("facingDirection").enumValueIndex =
            facingDirection == EnemyPatrol.HorizontalDirection.Left ? 0 : 1;
        serializedEnemy.ApplyModifiedPropertiesWithoutUndo();
        return enemy;
    }

    private static void CreateGround(string name, Vector3 position, Vector3 scale)
    {
        var ground = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(SolidObstaclePrefabPath));
        ground.name = name;
        ground.transform.position = position;
        ground.transform.localScale = scale;
    }

    private static void CreateOneWayPlatform(string name, Vector3 position, Vector3 scale)
    {
        var platform = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(OneWayPlatformPrefabPath));
        platform.name = name;
        platform.transform.position = position;
        platform.transform.localScale = scale;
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

    private static void CreateMainCamera(float leftBoundaryX, float rightBoundaryX)
    {
        var cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        cameraObject.transform.position = new Vector3(7f, 0f, -10f);

        var camera = cameraObject.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 5f;
        camera.backgroundColor = new Color(0.12f, 0.12f, 0.16f, 1f);

        cameraObject.AddComponent<AudioListener>();
        var follow = cameraObject.AddComponent<CameraFollowPlayer2D>();
        var serializedFollow = new SerializedObject(follow);
        serializedFollow.FindProperty("leftBoundaryX").floatValue = leftBoundaryX;
        serializedFollow.FindProperty("rightBoundaryX").floatValue = rightBoundaryX;
        serializedFollow.ApplyModifiedPropertiesWithoutUndo();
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

        var serializedFollow = new SerializedObject(follow);
        serializedFollow.FindProperty("target").objectReferenceValue = player.transform;
        serializedFollow.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void EnsureSceneInBuildSettings()
    {
        var existingScenes = EditorBuildSettings.scenes.ToList();
        for (var i = 0; i < existingScenes.Count; i++)
        {
            if (existingScenes[i].path != ScenePath)
            {
                continue;
            }

            existingScenes[i] = new EditorBuildSettingsScene(ScenePath, true);
            EditorBuildSettings.scenes = existingScenes.ToArray();
            return;
        }

        existingScenes.Add(new EditorBuildSettingsScene(ScenePath, true));
        EditorBuildSettings.scenes = existingScenes.ToArray();
    }
}
