using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class KC028PlayerDeathWorldFreezeBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC028_PlayerDeathWorldFreeze";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string ScenePath = SceneDirectory + "/KC028_PlayerDeathWorldFreeze.unity";
    private const string BackgroundMusicPrefabPath = "Assets/Common/Prefabs/Audio/BackgroundMusic.prefab";
    private const string CannonPrefabPath = "Assets/Common/Prefabs/Devices/Cannon.prefab";
    private const string CloudPlatformCannonPrefabPath = "Assets/Common/Prefabs/Devices/CloudPlatformCannon.prefab";
    private const string PlayerPrefabPath = "Assets/Common/Prefabs/Characters/Player.prefab";
    private const string EnemyPrefabPath = "Assets/Common/Prefabs/Characters/Enemy.prefab";
    private const string DeadlySurfacePrefabPath = "Assets/Common/Prefabs/Environment/DeadlySurface.prefab";
    private const string SolidObstaclePrefabPath = "Assets/Common/Prefabs/Environment/SolidObstacle.prefab";
    private const string TimeRewindManagerPrefabPath = "Assets/Common/Prefabs/Systems/TimeRewindManager.prefab";

    [MenuItem("Tools/KC028/Build Or Rebuild Player Death World Freeze Validation Scene")]
    public static void BuildOrRebuild()
    {
        EnsureDirectories();
        BuildScene();
        EnsureSceneInBuildSettings();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }

    private static void EnsureDirectories()
    {
        Directory.CreateDirectory(SceneDirectory);
    }

    private static void BuildScene()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC028_PlayerDeathWorldFreeze";

        CreateMainCamera(-12f, 16f);

        var timeManagerObject = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(TimeRewindManagerPrefabPath));
        timeManagerObject.name = "TimeRewindManager";
        if (timeManagerObject.GetComponent<PlayerDeathWorldFreezeController>() == null)
        {
            timeManagerObject.AddComponent<PlayerDeathWorldFreezeController>();
        }

        var backgroundMusic = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(BackgroundMusicPrefabPath));
        backgroundMusic.name = "BackgroundMusic";

        var player = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(PlayerPrefabPath));
        player.name = "Player";
        player.transform.position = new Vector3(-7f, -1.55f, 0f);
        ConfigureCameraTarget(player);

        var enemy = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(EnemyPrefabPath));
        enemy.name = "Enemy_Patrol";
        enemy.transform.position = new Vector3(4f, -2.05f, 0f);

        CreateGround("Ground_Left", new Vector3(-6.5f, -3f, 0f), new Vector3(7f, 1f, 1f));
        CreateGround("Ground_Right", new Vector3(4.75f, -3f, 0f), new Vector3(12.5f, 1f, 1f));
        CreateGround("Enemy_BackStop", new Vector3(10.75f, -0.7f, 0f), new Vector3(1f, 4f, 1f));
        CreateGround("Cannon_Left_Base", new Vector3(-8.9f, -2.4f, 0f), new Vector3(2f, 0.6f, 1f));
        CreateGround("Cannon_Right_Base", new Vector3(8.9f, -2.4f, 0f), new Vector3(2f, 0.6f, 1f));

        var deadlySurface = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(DeadlySurfacePrefabPath));
        deadlySurface.name = "DeathPit";
        deadlySurface.transform.position = new Vector3(-1.2f, -2.45f, 0f);
        deadlySurface.transform.localScale = new Vector3(2.4f, 1f, 1f);

        var enemyCannon = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(CannonPrefabPath));
        enemyCannon.name = "EnemyCannon_Right";
        enemyCannon.transform.position = new Vector3(8.9f, -1.75f, 0f);
        ConfigureEnemyCannon(enemyCannon, 1.8f, 0.55f, 18f, CannonFacingController.FacingDirection.Right);

        var cloudCannon = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(CloudPlatformCannonPrefabPath));
        cloudCannon.name = "CloudCannon_Left";
        cloudCannon.transform.position = new Vector3(-8.9f, -1.75f, 0f);
        ConfigureCloudCannon(cloudCannon, Vector2.right, 2.2f, 0.6f, 2.2f, CannonFacingController.FacingDirection.Right);

        EditorSceneManager.SaveScene(scene, ScenePath);
    }

    private static void ConfigureEnemyCannon(
        GameObject cannon,
        float spawnInterval,
        float windupDuration,
        float initialSpeed,
        CannonFacingController.FacingDirection facingDirection)
    {
        ConfigureFacing(cannon, facingDirection);

        var spawner = cannon.GetComponent<CannonSpawner>();
        if (spawner != null)
        {
            var serializedObject = new SerializedObject(spawner);
            serializedObject.FindProperty("spawnInterval").floatValue = spawnInterval;
            serializedObject.FindProperty("windupDuration").floatValue = windupDuration;
            serializedObject.FindProperty("initialSpeed").floatValue = initialSpeed;
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    private static void ConfigureCloudCannon(
        GameObject cannon,
        Vector2 moveDirection,
        float spawnInterval,
        float windupDuration,
        float moveSpeed,
        CannonFacingController.FacingDirection facingDirection)
    {
        ConfigureFacing(cannon, facingDirection);

        var spawner = cannon.GetComponent<CloudPlatformCannonSpawner>();
        if (spawner != null)
        {
            var serializedObject = new SerializedObject(spawner);
            serializedObject.FindProperty("spawnInterval").floatValue = spawnInterval;
            serializedObject.FindProperty("windupDuration").floatValue = windupDuration;
            serializedObject.FindProperty("defaultMoveDirection").vector2Value = moveDirection;
            serializedObject.FindProperty("defaultMoveSpeed").floatValue = moveSpeed;
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    private static void ConfigureFacing(GameObject cannon, CannonFacingController.FacingDirection facingDirection)
    {
        var facingController = cannon.GetComponent<CannonFacingController>();
        if (facingController == null)
        {
            return;
        }

        facingController.SetFacingDirection(facingDirection);
    }

    private static void CreateGround(string name, Vector3 position, Vector3 scale)
    {
        var ground = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(SolidObstaclePrefabPath));
        ground.name = name;
        ground.transform.position = position;
        ground.transform.localScale = scale;
    }

    private static void CreateMainCamera(float leftBoundaryX, float rightBoundaryX)
    {
        var cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        cameraObject.transform.position = new Vector3(0f, -0.2f, -10f);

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
