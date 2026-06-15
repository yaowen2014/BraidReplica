using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class KC031IgnoreTimeRewindGeneratedObjectInheritanceBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC031_IgnoreTimeRewindGeneratedObjectInheritance";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string ScenePath = SceneDirectory + "/KC031_IgnoreTimeRewindGeneratedObjectInheritance.unity";

    private const string CannonPrefabPath = "Assets/Common/Prefabs/Devices/Cannon.prefab";
    private const string CloudPlatformCannonPrefabPath = "Assets/Common/Prefabs/Devices/CloudPlatformCannon.prefab";
    private const string ProjectileCannonPrefabPath = "Assets/Common/Prefabs/Devices/ProjectileCannon.prefab";
    private const string PlayerPrefabPath = "Assets/Common/Prefabs/Characters/Player.prefab";
    private const string SolidObstaclePrefabPath = "Assets/Common/Prefabs/Environment/SolidObstacle.prefab";
    private const string TimeRewindManagerPrefabPath = "Assets/Common/Prefabs/Systems/TimeRewindManager.prefab";

    [MenuItem("Tools/KC031/Build Or Rebuild IgnoreTimeRewind Generated Object Inheritance Scene")]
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
        scene.name = "KC031_IgnoreTimeRewindGeneratedObjectInheritance";

        CreateMainCamera();
        PrefabUtility.InstantiatePrefab(LoadPrefab(TimeRewindManagerPrefabPath));

        var player = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(PlayerPrefabPath));
        player.name = "Player";
        player.transform.position = new Vector3(-11.5f, -5.1f, 0f);

        CreateGround("Player_Ground", new Vector3(0f, -6.2f, 0f), new Vector3(28f, 1f, 1f));

        CreateEnemyValidationLanes();
        CreateCloudPlatformValidationLanes();
        CreateProjectileValidationLanes();

        EditorSceneManager.SaveScene(scene, ScenePath);
        EnsureSceneInBuildSettings();
    }

    private static void CreateEnemyValidationLanes()
    {
        CreateGround("Enemy_Normal_Ground", new Vector3(-7f, 2.45f, 0f), new Vector3(8f, 1f, 1f));
        CreateGround("Enemy_Normal_StopWall", new Vector3(-2.2f, 4f, 0f), new Vector3(1f, 4f, 1f));
        var normalCannon = CreatePrefabInstance(CannonPrefabPath, "EnemyCannon_Normal", new Vector3(-11.25f, 3.75f, 0f));
        ConfigureEnemyCannon(normalCannon, 1.5f, 0.35f, 4f, 2);

        CreateGround("Enemy_Ignore_Ground", new Vector3(5f, 2.45f, 0f), new Vector3(8f, 1f, 1f));
        CreateGround("Enemy_Ignore_StopWall", new Vector3(9.8f, 4f, 0f), new Vector3(1f, 4f, 1f));
        var ignoreCannon = CreatePrefabInstance(CannonPrefabPath, "EnemyCannon_IgnoreTimeRewind", new Vector3(0.75f, 3.75f, 0f));
        ConfigureEnemyCannon(ignoreCannon, 1.5f, 0.35f, 4f, 2);
        EnsureIgnoreTimeRewind(ignoreCannon);
    }

    private static void CreateCloudPlatformValidationLanes()
    {
        var normalCannon = CreatePrefabInstance(
            CloudPlatformCannonPrefabPath,
            "CloudPlatformCannon_Normal",
            new Vector3(-11.25f, 0f, 0f));
        ConfigureCloudPlatformCannon(normalCannon, 2f, 2.75f, 4.5f);

        var ignoreCannon = CreatePrefabInstance(
            CloudPlatformCannonPrefabPath,
            "CloudPlatformCannon_IgnoreTimeRewind",
            new Vector3(0.75f, 0f, 0f));
        ConfigureCloudPlatformCannon(ignoreCannon, 2f, 2.75f, 4.5f);
        EnsureIgnoreTimeRewind(ignoreCannon);
    }

    private static void CreateProjectileValidationLanes()
    {
        CreateGround("Projectile_Normal_Ground", new Vector3(-7f, -3.85f, 0f), new Vector3(8f, 1f, 1f));
        CreateGround("Projectile_Normal_StopWall", new Vector3(-2.1f, -2.15f, 0f), new Vector3(1f, 4f, 1f));
        var normalCannon = CreatePrefabInstance(
            ProjectileCannonPrefabPath,
            "ProjectileCannon_Normal",
            new Vector3(-11.25f, -3.05f, 0f));
        ConfigureProjectileCannon(normalCannon, 0.3f, 1.5f, 0.35f, 7f, true);

        CreateGround("Projectile_Ignore_Ground", new Vector3(5f, -3.85f, 0f), new Vector3(8f, 1f, 1f));
        CreateGround("Projectile_Ignore_StopWall", new Vector3(9.9f, -2.15f, 0f), new Vector3(1f, 4f, 1f));
        var ignoreCannon = CreatePrefabInstance(
            ProjectileCannonPrefabPath,
            "ProjectileCannon_IgnoreTimeRewind",
            new Vector3(0.75f, -3.05f, 0f));
        ConfigureProjectileCannon(ignoreCannon, 0.3f, 1.5f, 0.35f, 7f, true);
        EnsureIgnoreTimeRewind(ignoreCannon);
    }

    private static GameObject CreatePrefabInstance(string prefabPath, string name, Vector3 position)
    {
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(prefabPath));
        instance.name = name;
        instance.transform.position = position;
        return instance;
    }

    private static void ConfigureEnemyCannon(
        GameObject cannon,
        float spawnInterval,
        float windupDuration,
        float initialSpeed,
        int maxSpawnedEnemyCount)
    {
        var spawner = cannon.GetComponent<CannonSpawner>();
        var serializedObject = new SerializedObject(spawner);
        serializedObject.FindProperty("spawnInterval").floatValue = spawnInterval;
        serializedObject.FindProperty("windupDuration").floatValue = windupDuration;
        serializedObject.FindProperty("initialSpeed").floatValue = initialSpeed;
        serializedObject.FindProperty("maxSpawnedEnemyCount").intValue = maxSpawnedEnemyCount;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void ConfigureCloudPlatformCannon(
        GameObject cannon,
        float spawnInterval,
        float moveSpeed,
        float lifetime)
    {
        var spawner = cannon.GetComponent<CloudPlatformCannonSpawner>();
        var serializedObject = new SerializedObject(spawner);
        serializedObject.FindProperty("spawnInterval").floatValue = spawnInterval;
        serializedObject.FindProperty("defaultMoveDirection").vector2Value = Vector2.right;
        serializedObject.FindProperty("defaultMoveSpeed").floatValue = moveSpeed;
        serializedObject.FindProperty("defaultLifetime").floatValue = lifetime;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void ConfigureProjectileCannon(
        GameObject cannon,
        float initialDelay,
        float spawnInterval,
        float windupDuration,
        float projectileSpeed,
        bool loopFire)
    {
        var spawner = cannon.GetComponent<ProjectileCannonSpawner>();
        var serializedObject = new SerializedObject(spawner);
        serializedObject.FindProperty("initialDelay").floatValue = initialDelay;
        serializedObject.FindProperty("spawnInterval").floatValue = spawnInterval;
        serializedObject.FindProperty("windupDuration").floatValue = windupDuration;
        serializedObject.FindProperty("projectileSpeed").floatValue = projectileSpeed;
        serializedObject.FindProperty("loopFire").boolValue = loopFire;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void EnsureIgnoreTimeRewind(GameObject target)
    {
        if (target.GetComponent<IgnoreTimeRewind>() == null)
        {
            target.AddComponent<IgnoreTimeRewind>();
        }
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

    private static void CreateGround(string name, Vector3 position, Vector3 scale)
    {
        var ground = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(SolidObstaclePrefabPath));
        ground.name = name;
        ground.transform.position = position;
        ground.transform.localScale = scale;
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

    private static void CreateMainCamera()
    {
        var cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        cameraObject.transform.position = new Vector3(-0.5f, -1f, -10f);

        var camera = cameraObject.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 7f;
        camera.backgroundColor = new Color(0.12f, 0.12f, 0.16f, 1f);

        cameraObject.AddComponent<AudioListener>();
    }
}
