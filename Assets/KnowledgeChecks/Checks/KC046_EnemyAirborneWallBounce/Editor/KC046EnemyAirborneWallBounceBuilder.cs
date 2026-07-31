using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class KC046EnemyAirborneWallBounceBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC046_EnemyAirborneWallBounce";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string ScenePath = SceneDirectory + "/KC046_EnemyAirborneWallBounce.unity";
    private const string EnemyPrefabPath = "Assets/Common/Prefabs/Characters/PatrolEnemy.prefab";
    private const string SolidObstaclePrefabPath = "Assets/Common/Prefabs/Environment/SolidObstacle.prefab";

    [MenuItem("Tools/KC046/Build Or Rebuild Enemy Airborne Wall Bounce Validation")]
    public static void BuildOrRebuild()
    {
        Directory.CreateDirectory(CheckRoot);
        Directory.CreateDirectory(SceneDirectory);

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC046_EnemyAirborneWallBounce";

        CreateMainCamera();
        CreateStaticBlock("Ground", new Vector3(5f, -4f, 0f), new Vector3(30f, 1f, 1f));
        CreateStaticBlock("CannonLane_LeftWall", new Vector3(-9f, -0.25f, 0f), new Vector3(0.5f, 7.5f, 1f));
        CreateStaticBlock("CannonLane_RightWall", new Vector3(-2f, -0.25f, 0f), new Vector3(0.5f, 7.5f, 1f));
        CreateStaticBlock("FallingLane_LeftWall", new Vector3(0f, 2f, 0f), new Vector3(0.5f, 12f, 1f));
        CreateStaticBlock("FallingLane_RightWall", new Vector3(7f, 2f, 0f), new Vector3(0.5f, 12f, 1f));
        CreateStaticBlock("GroundPatrol_LeftWall", new Vector3(9f, -0.25f, 0f), new Vector3(0.5f, 7.5f, 1f));
        CreateStaticBlock("GroundPatrol_RightWall", new Vector3(15f, -0.25f, 0f), new Vector3(0.5f, 7.5f, 1f));

        CreateEnemy(
            "Enemy_CannonLaunch_Right",
            new Vector3(-6.5f, 1.5f, 0f),
            KC046AirborneWallBounceLauncher.InitialMotionMode.Launch,
            Vector2.right,
            7f,
            0.1f,
            1.5f,
            0.5f,
            0.5f);

        CreateEnemy(
            "Enemy_CannonLaunch_Left",
            new Vector3(-4.5f, 5f, 0f),
            KC046AirborneWallBounceLauncher.InitialMotionMode.Launch,
            Vector2.left,
            7f,
            0.1f,
            1.5f,
            0.5f,
            0.5f);

        CreateEnemy(
            "Enemy_Falling_Right",
            new Vector3(2f, 4.5f, 0f),
            KC046AirborneWallBounceLauncher.InitialMotionMode.SetVelocity,
            Vector2.right,
            6f,
            0.1f,
            2.25f,
            0.5f,
            0.5f);

        CreateEnemy(
            "Enemy_HighSpeed_Right",
            new Vector3(1f, 7f, 0f),
            KC046AirborneWallBounceLauncher.InitialMotionMode.SetVelocity,
            Vector2.right,
            30f,
            0.1f,
            1.5f,
            0.5f,
            0.5f);

        CreateEnemy(
            "Enemy_GroundBounce_Drop",
            new Vector3(18f, 5.5f, 0f),
            KC046AirborneWallBounceLauncher.InitialMotionMode.SetVelocity,
            Vector2.down,
            8f,
            0.1f,
            1.5f,
            0.5f,
            0.5f);

        CreateGroundPatrolEnemy();

        EditorSceneManager.SaveScene(scene, ScenePath);
        EnsureSceneInBuildSettings();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }

    private static void CreateMainCamera()
    {
        var cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        cameraObject.transform.position = new Vector3(3f, 0.5f, -10f);

        var camera = cameraObject.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 6f;
        camera.backgroundColor = new Color(0.12f, 0.12f, 0.16f, 1f);
        cameraObject.AddComponent<AudioListener>();
    }

    private static void CreateEnemy(
        string name,
        Vector3 position,
        KC046AirborneWallBounceLauncher.InitialMotionMode motionMode,
        Vector2 direction,
        float speed,
        float speedRetention,
        float minimumHorizontalSpeed,
        float groundBounceSpeedRetention,
        float minimumGroundBounceVerticalSpeed)
    {
        var enemyObject = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(EnemyPrefabPath));
        enemyObject.name = name;
        enemyObject.transform.position = position;

        var enemy = enemyObject.GetComponent<EnemyPatrol>();
        var serializedEnemy = new SerializedObject(enemy);
        serializedEnemy.FindProperty("wallBounceSpeedRetention").floatValue = speedRetention;
        serializedEnemy.FindProperty("minimumWallBounceHorizontalSpeed").floatValue = minimumHorizontalSpeed;
        serializedEnemy.FindProperty("groundBounceSpeedRetention").floatValue = groundBounceSpeedRetention;
        serializedEnemy.FindProperty("minimumGroundBounceVerticalSpeed").floatValue = minimumGroundBounceVerticalSpeed;
        serializedEnemy.ApplyModifiedPropertiesWithoutUndo();

        var launcher = enemyObject.AddComponent<KC046AirborneWallBounceLauncher>();
        var serializedLauncher = new SerializedObject(launcher);
        serializedLauncher.FindProperty("initialMotionMode").enumValueIndex = (int)motionMode;
        serializedLauncher.FindProperty("direction").vector2Value = direction;
        serializedLauncher.FindProperty("speed").floatValue = speed;
        serializedLauncher.ApplyModifiedPropertiesWithoutUndo();

        var observer = enemyObject.AddComponent<KC046AirborneWallBounceObserver>();
        var serializedObserver = new SerializedObject(observer);
        serializedObserver.FindProperty("expectedSpeedRetention").floatValue = speedRetention;
        serializedObserver.FindProperty("expectedMinimumHorizontalSpeed").floatValue = minimumHorizontalSpeed;
        serializedObserver.FindProperty("expectedGroundBounceSpeedRetention").floatValue = groundBounceSpeedRetention;
        serializedObserver.FindProperty("expectedMinimumGroundBounceVerticalSpeed").floatValue = minimumGroundBounceVerticalSpeed;
        serializedObserver.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void CreateGroundPatrolEnemy()
    {
        var enemyObject = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(EnemyPrefabPath));
        enemyObject.name = "Enemy_GroundPatrol_NoAirBounce";
        enemyObject.transform.position = new Vector3(11f, -3.2f, 0f);

        var enemy = enemyObject.GetComponent<EnemyPatrol>();
        var serializedEnemy = new SerializedObject(enemy);
        serializedEnemy.FindProperty("moveSpeed").floatValue = 1.5f;
        serializedEnemy.FindProperty("facingDirection").enumValueIndex =
            (int)EnemyPatrol.HorizontalDirection.Right;
        serializedEnemy.ApplyModifiedPropertiesWithoutUndo();
        enemy.SetFacingDirection(Vector2.right);
    }

    private static void CreateStaticBlock(string name, Vector3 position, Vector3 scale)
    {
        var block = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(SolidObstaclePrefabPath));
        block.name = name;
        block.transform.position = position;
        block.transform.localScale = scale;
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
        var index = scenes.FindIndex(scene => scene.path == ScenePath);
        var scene = new EditorBuildSettingsScene(ScenePath, true);
        if (index >= 0)
        {
            scenes[index] = scene;
        }
        else
        {
            scenes.Add(scene);
        }

        EditorBuildSettings.scenes = scenes.ToArray();
    }
}
