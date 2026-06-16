using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class KC032IgnoreTimeRewindLeverPlatformLinkageBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC032_IgnoreTimeRewindLeverPlatformLinkage";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string ScenePath = SceneDirectory + "/KC032_IgnoreTimeRewindLeverPlatformLinkage.unity";

    private const string PlayerPrefabPath = "Assets/Common/Prefabs/Characters/Player.prefab";
    private const string SolidObstaclePrefabPath = "Assets/Common/Prefabs/Environment/SolidObstacle.prefab";
    private const string PlatformPrefabPath = "Assets/Common/Prefabs/Environment/SolidMovingPlatform.prefab";
    private const string LeverPrefabPath = "Assets/Common/Prefabs/Devices/LeverSwitch.prefab";
    private const string TimeRewindManagerPrefabPath = "Assets/Common/Prefabs/Systems/TimeRewindManager.prefab";

    [MenuItem("Tools/KC032/Build Or Rebuild IgnoreTimeRewind Lever Platform Linkage Scene")]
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
        scene.name = "KC032_IgnoreTimeRewindLeverPlatformLinkage";

        CreateMainCamera(-30f, 30f);
        PrefabUtility.InstantiatePrefab(LoadPrefab(TimeRewindManagerPrefabPath));

        var player = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(PlayerPrefabPath));
        player.name = "Player";
        player.transform.position = new Vector3(-27f, -1.45f, 0f);
        ConfigureCameraTarget(player);

        CreateGround("Ground_Main", new Vector3(0f, -3f, 0f), new Vector3(60f, 1f, 1f));
        CreateGround("Left_Boundary", new Vector3(-30f, -0.2f, 0f), new Vector3(1f, 8f, 1f));
        CreateGround("Right_Boundary", new Vector3(30f, -0.2f, 0f), new Vector3(1f, 8f, 1f));

        CreateValidationPair(
            laneName: "Pair_Normal",
            centerX: -21f,
            explicitLeverIgnore: false,
            explicitPlatformIgnore: false);

        CreateValidationPair(
            laneName: "Pair_LeverOriginIgnore",
            centerX: -7f,
            explicitLeverIgnore: true,
            explicitPlatformIgnore: false);

        CreateValidationPair(
            laneName: "Pair_PlatformOriginIgnore",
            centerX: 7f,
            explicitLeverIgnore: false,
            explicitPlatformIgnore: true);

        CreateValidationPair(
            laneName: "Pair_BothIgnore",
            centerX: 21f,
            explicitLeverIgnore: true,
            explicitPlatformIgnore: true);

        EditorSceneManager.SaveScene(scene, ScenePath);
        EnsureSceneInBuildSettings();
    }

    private static void CreateValidationPair(
        string laneName,
        float centerX,
        bool explicitLeverIgnore,
        bool explicitPlatformIgnore)
    {
        var root = new GameObject(laneName);

        CreateGround($"{laneName}_StopWall_Left", new Vector3(centerX - 3.7f, -0.8f, 0f), new Vector3(1f, 3f, 1f), root.transform);
        CreateGround($"{laneName}_StopWall_Right", new Vector3(centerX + 3.7f, -0.8f, 0f), new Vector3(1f, 3f, 1f), root.transform);
        CreateGround($"{laneName}_LeverStand", new Vector3(centerX - 4.6f, -1.7f, 0f), new Vector3(2f, 0.75f, 1f), root.transform);

        var platform = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(PlatformPrefabPath));
        platform.name = $"{laneName}_Platform";
        platform.transform.SetParent(root.transform);
        platform.transform.position = new Vector3(centerX, -0.75f, 0f);
        ConfigurePlatform(platform.GetComponent<SolidMovingPlatform>(), 2.4f);

        var lever = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(LeverPrefabPath));
        lever.name = $"{laneName}_Lever";
        lever.transform.SetParent(root.transform);
        lever.transform.position = new Vector3(centerX - 4.6f, -1.25f, 0f);
        ConfigureLever(lever.GetComponent<LeverSwitch2D>(), platform.GetComponent<SolidMovingPlatform>());

        if (explicitLeverIgnore)
        {
            EnsureIgnoreTimeRewind(lever);
        }

        if (explicitPlatformIgnore)
        {
            EnsureIgnoreTimeRewind(platform);
        }

        IgnoreTimeRewindInheritanceUtility.ApplyForLeverSwitch(lever.GetComponent<LeverSwitch2D>());
        IgnoreTimeRewindInheritanceUtility.ApplyForMovingPlatform(platform.GetComponent<SolidMovingPlatform>());
    }

    private static void ConfigurePlatform(SolidMovingPlatform platform, float moveSpeed)
    {
        var serializedObject = new SerializedObject(platform);
        serializedObject.FindProperty("movementAxis").enumValueIndex = (int)SolidMovingPlatform.MovementAxis.Horizontal;
        serializedObject.FindProperty("defaultHorizontalDirection").enumValueIndex = (int)SolidMovingPlatform.HorizontalDirection.Right;
        serializedObject.FindProperty("defaultVerticalDirection").enumValueIndex = (int)SolidMovingPlatform.VerticalDirection.Up;
        serializedObject.FindProperty("moveSpeed").floatValue = moveSpeed;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void ConfigureLever(LeverSwitch2D lever, SolidMovingPlatform platform)
    {
        var serializedObject = new SerializedObject(lever);
        serializedObject.FindProperty("defaultDirection").enumValueIndex = 0;
        serializedObject.FindProperty("boundPlatform").objectReferenceValue = platform;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void EnsureIgnoreTimeRewind(GameObject target)
    {
        if (target == null || target.GetComponent<IgnoreTimeRewind>() != null)
        {
            return;
        }

        target.AddComponent<IgnoreTimeRewind>();
    }

    private static void CreateGround(string name, Vector3 position, Vector3 scale, Transform parent = null)
    {
        var ground = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(SolidObstaclePrefabPath));
        ground.name = name;
        ground.transform.position = position;
        ground.transform.localScale = scale;
        if (parent != null)
        {
            ground.transform.SetParent(parent);
        }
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
        cameraObject.transform.position = new Vector3(0f, 0f, -10f);

        var camera = cameraObject.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 5.5f;
        camera.backgroundColor = new Color(0.12f, 0.12f, 0.16f, 1f);

        cameraObject.AddComponent<AudioListener>();
        var follow = cameraObject.AddComponent<CameraFollowPlayer2D>();
        var serializedObject = new SerializedObject(follow);
        serializedObject.FindProperty("leftBoundaryX").floatValue = leftBoundaryX;
        serializedObject.FindProperty("rightBoundaryX").floatValue = rightBoundaryX;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();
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
