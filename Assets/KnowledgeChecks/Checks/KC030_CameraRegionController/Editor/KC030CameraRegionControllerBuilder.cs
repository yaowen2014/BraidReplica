using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class KC030CameraRegionControllerBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC030_CameraRegionController";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string ScenePath = SceneDirectory + "/KC030_CameraRegionController.unity";
    private const string SolidObstaclePrefabPath = "Assets/Common/Prefabs/Environment/SolidObstacle.prefab";
    private const string OneWayPlatformPrefabPath = "Assets/Common/Prefabs/Environment/OneWayPlatform.prefab";
    private const string PlayerPrefabPath = "Assets/Common/Prefabs/Characters/Player.prefab";
    private const string TimeRewindManagerPrefabPath = "Assets/Common/Prefabs/Systems/TimeRewindManager.prefab";

    [MenuItem("Tools/KC030/Build Or Rebuild Camera Region Controller Validation Scene")]
    public static void BuildOrRebuild()
    {
        EnsureDirectories();
        BuildOrRebuildValidationScene();
        EnsureSceneInBuildSettings();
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
        scene.name = "KC030_CameraRegionController";

        CreateMainCamera();
        PrefabUtility.InstantiatePrefab(LoadPrefab(TimeRewindManagerPrefabPath));

        var player = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(PlayerPrefabPath));
        player.name = "Player";
        player.transform.position = new Vector3(-25f, -1.55f, 0f);
        ConfigureCameraTarget(player);

        CreateGround("Ground_Main", new Vector3(31f, -3f, 0f), new Vector3(124f, 1f, 1f));
        CreateGround("Left_Boundary", new Vector3(-31f, -0.25f, 0f), new Vector3(1f, 8f, 1f));
        CreateGround("Right_Boundary", new Vector3(93f, -0.25f, 0f), new Vector3(1f, 8f, 1f));

        CreateGround("Start_Ledge", new Vector3(-22f, -0.2f, 0f), new Vector3(6f, 0.75f, 1f));
        CreateGround("Region_B_Arch_Left", new Vector3(12f, -0.15f, 0f), new Vector3(1f, 5.4f, 1f));
        CreateGround("Region_B_Arch_Right", new Vector3(34f, -0.15f, 0f), new Vector3(1f, 5.4f, 1f));
        CreateGround("Region_B_Roof", new Vector3(23f, 1.8f, 0f), new Vector3(24f, 1f, 1f));
        CreateOneWayPlatform("Return_Test_Platform", new Vector3(22f, 0.95f, 0f), new Vector3(3.2f, 0.45f, 1f));
        CreateGround("Narrow_Chamber_Left", new Vector3(34f, -0.2f, 0f), new Vector3(1f, 6f, 1f));
        CreateGround("Narrow_Chamber_Right", new Vector3(42f, -0.2f, 0f), new Vector3(1f, 6f, 1f));
        CreateGround("Narrow_Chamber_Roof", new Vector3(38f, 2.3f, 0f), new Vector3(10f, 1f, 1f));

        CreateColorBand("Band_Start", new Vector3(-9f, -1.35f, 0f), new Vector2(40f, 0.55f), new Color(0.25f, 0.55f, 0.82f, 0.5f), -2);
        CreateColorBand("Band_EntryRoom", new Vector3(23f, -1.35f, 0f), new Vector2(20f, 0.55f), new Color(0.9f, 0.62f, 0.2f, 0.5f), -2);
        CreateColorBand("Band_Narrow", new Vector3(38f, -1.35f, 0f), new Vector2(6f, 0.55f), new Color(0.86f, 0.32f, 0.34f, 0.55f), -2);
        CreateColorBand("Band_OverlapBase", new Vector3(54f, -1.35f, 0f), new Vector2(22f, 0.55f), new Color(0.32f, 0.75f, 0.46f, 0.45f), -2);
        CreateColorBand("Band_OverlapPriority", new Vector3(53f, -0.5f, 0f), new Vector2(10f, 0.45f), new Color(1f, 0.2f, 0.55f, 0.55f), -1);
        CreateColorBand("Band_FastChain", new Vector3(79f, -1.35f, 0f), new Vector2(24f, 0.55f), new Color(0.76f, 0.38f, 0.95f, 0.45f), -2);

        CreateRegion(
            "Region_A_Start",
            leftBound: -31f,
            rightBound: 8f,
            priority: 1,
            enterFromLeftRule: CameraRegionTransitionRule.None,
            enterFromRightRule: CameraRegionTransitionRule.None,
            exitToLeftRule: CameraRegionTransitionRule.None,
            exitToRightRule: CameraRegionTransitionRule.None,
            enterFromLeftPlayerOffset: 0f,
            transitionDuration: 0.75f,
            easeType: CameraRegionEaseType.EaseInOut,
            lockMode: CameraRegionLockMode.None);

        CreateRegion(
            "Region_B_EntryRoom",
            leftBound: -10f,
            rightBound: 15f,
            priority: 0,
            enterFromLeftRule: CameraRegionTransitionRule.AlignRegionLeft,
            enterFromRightRule: CameraRegionTransitionRule.None,
            exitToLeftRule: CameraRegionTransitionRule.RecenterPlayer,
            exitToRightRule: CameraRegionTransitionRule.None,
            enterFromLeftPlayerOffset: 1f,
            transitionDuration: 1f,
            easeType: CameraRegionEaseType.EaseInOut,
            lockMode: CameraRegionLockMode.LeftEdgeLocked);

        CreateRegion(
            "Region_C_Narrow",
            leftBound: 34f,
            rightBound: 42f,
            priority: 0,
            enterFromLeftRule: CameraRegionTransitionRule.None,
            enterFromRightRule: CameraRegionTransitionRule.None,
            exitToLeftRule: CameraRegionTransitionRule.None,
            exitToRightRule: CameraRegionTransitionRule.None,
            enterFromLeftPlayerOffset: 0f,
            transitionDuration: 0.65f,
            easeType: CameraRegionEaseType.EaseInOut,
            lockMode: CameraRegionLockMode.BoundedFollow);

        CreateRegion(
            "Region_D_OverlapBase",
            leftBound: 42f,
            rightBound: 66f,
            priority: 0,
            enterFromLeftRule: CameraRegionTransitionRule.None,
            enterFromRightRule: CameraRegionTransitionRule.None,
            exitToLeftRule: CameraRegionTransitionRule.None,
            exitToRightRule: CameraRegionTransitionRule.None,
            enterFromLeftPlayerOffset: 0f,
            transitionDuration: 0.75f,
            easeType: CameraRegionEaseType.EaseInOut,
            lockMode: CameraRegionLockMode.None);

        CreateRegion(
            "Region_E_OverlapPriority",
            leftBound: 48f,
            rightBound: 58f,
            priority: 10,
            enterFromLeftRule: CameraRegionTransitionRule.None,
            enterFromRightRule: CameraRegionTransitionRule.None,
            exitToLeftRule: CameraRegionTransitionRule.None,
            exitToRightRule: CameraRegionTransitionRule.None,
            enterFromLeftPlayerOffset: 0f,
            transitionDuration: 0.75f,
            easeType: CameraRegionEaseType.EaseInOut,
            lockMode: CameraRegionLockMode.None);

        CreateRegion(
            "Region_F_FastChainA",
            leftBound: 66f,
            rightBound: 74f,
            priority: 0,
            enterFromLeftRule: CameraRegionTransitionRule.None,
            enterFromRightRule: CameraRegionTransitionRule.None,
            exitToLeftRule: CameraRegionTransitionRule.None,
            exitToRightRule: CameraRegionTransitionRule.None,
            enterFromLeftPlayerOffset: 0f,
            transitionDuration: 0.5f,
            easeType: CameraRegionEaseType.Linear,
            lockMode: CameraRegionLockMode.None);

        CreateRegion(
            "Region_G_FastChainB",
            leftBound: 74f,
            rightBound: 82f,
            priority: 1,
            enterFromLeftRule: CameraRegionTransitionRule.None,
            enterFromRightRule: CameraRegionTransitionRule.None,
            exitToLeftRule: CameraRegionTransitionRule.None,
            exitToRightRule: CameraRegionTransitionRule.None,
            enterFromLeftPlayerOffset: 0f,
            transitionDuration: 0.5f,
            easeType: CameraRegionEaseType.Linear,
            lockMode: CameraRegionLockMode.None);

        CreateRegion(
            "Region_H_FastChainC",
            leftBound: 82f,
            rightBound: 93f,
            priority: 2,
            enterFromLeftRule: CameraRegionTransitionRule.None,
            enterFromRightRule: CameraRegionTransitionRule.None,
            exitToLeftRule: CameraRegionTransitionRule.None,
            exitToRightRule: CameraRegionTransitionRule.None,
            enterFromLeftPlayerOffset: 0f,
            transitionDuration: 0.5f,
            easeType: CameraRegionEaseType.Linear,
            lockMode: CameraRegionLockMode.None);

        EditorSceneManager.SaveScene(scene, ScenePath);
    }

    private static void CreateMainCamera()
    {
        var cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        cameraObject.transform.position = new Vector3(-22f, 0f, -10f);

        var camera = cameraObject.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 5f;
        camera.backgroundColor = new Color(0.14f, 0.13f, 0.18f, 1f);

        cameraObject.AddComponent<AudioListener>();

        var controller = cameraObject.AddComponent<CameraRegionController>();
        var serializedController = new SerializedObject(controller);
        serializedController.FindProperty("autoResolveTarget").boolValue = false;
        serializedController.FindProperty("autoFindRegions").boolValue = true;
        serializedController.FindProperty("lockReleasePadding").floatValue = 0.2f;
        serializedController.FindProperty("recenterCompleteThreshold").floatValue = 0.05f;
        serializedController.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void ConfigureCameraTarget(GameObject player)
    {
        var camera = Camera.main;
        if (camera == null)
        {
            return;
        }

        var controller = camera.GetComponent<CameraRegionController>();
        if (controller == null)
        {
            return;
        }

        var serializedController = new SerializedObject(controller);
        serializedController.FindProperty("target").objectReferenceValue = player.transform;
        serializedController.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void CreateRegion(
        string name,
        float leftBound,
        float rightBound,
        int priority,
        CameraRegionTransitionRule enterFromLeftRule,
        CameraRegionTransitionRule enterFromRightRule,
        CameraRegionTransitionRule exitToLeftRule,
        CameraRegionTransitionRule exitToRightRule,
        float enterFromLeftPlayerOffset,
        float transitionDuration,
        CameraRegionEaseType easeType,
        CameraRegionLockMode lockMode)
    {
        var regionObject = new GameObject(name);
        regionObject.transform.position = new Vector3((leftBound + rightBound) * 0.5f, 0f, 0f);

        var region = regionObject.AddComponent<CameraRegion2D>();
        var serializedRegion = new SerializedObject(region);
        serializedRegion.FindProperty("regionId").stringValue = name;
        serializedRegion.FindProperty("leftBound").floatValue = leftBound;
        serializedRegion.FindProperty("rightBound").floatValue = rightBound;
        serializedRegion.FindProperty("useVerticalBounds").boolValue = false;
        serializedRegion.FindProperty("topBound").floatValue = 8f;
        serializedRegion.FindProperty("bottomBound").floatValue = -8f;
        serializedRegion.FindProperty("priority").intValue = priority;
        serializedRegion.FindProperty("enterFromLeftRule").enumValueIndex = (int)enterFromLeftRule;
        serializedRegion.FindProperty("enterFromRightRule").enumValueIndex = (int)enterFromRightRule;
        serializedRegion.FindProperty("exitToLeftRule").enumValueIndex = (int)exitToLeftRule;
        serializedRegion.FindProperty("exitToRightRule").enumValueIndex = (int)exitToRightRule;
        serializedRegion.FindProperty("enterFromLeftPlayerOffset").floatValue = enterFromLeftPlayerOffset;
        serializedRegion.FindProperty("transitionDuration").floatValue = transitionDuration;
        serializedRegion.FindProperty("transitionEaseType").enumValueIndex = (int)easeType;
        serializedRegion.FindProperty("lockModeAfterTransition").enumValueIndex = (int)lockMode;
        serializedRegion.ApplyModifiedPropertiesWithoutUndo();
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

    private static void CreateColorBand(string name, Vector3 position, Vector2 size, Color color, int sortingOrder)
    {
        var band = new GameObject(name);
        band.transform.position = position;

        var renderer = band.AddComponent<SpriteRenderer>();
        renderer.sprite = LoadReferenceSprite();
        renderer.color = color;
        renderer.sortingOrder = sortingOrder;

        var spriteSize = renderer.sprite.bounds.size;
        band.transform.localScale = new Vector3(
            spriteSize.x > 0f ? size.x / spriteSize.x : size.x,
            spriteSize.y > 0f ? size.y / spriteSize.y : size.y,
            1f);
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

    private static Sprite LoadReferenceSprite()
    {
        var prefab = LoadPrefab(SolidObstaclePrefabPath);
        var spriteRenderer = prefab.GetComponent<SpriteRenderer>();
        if (spriteRenderer != null && spriteRenderer.sprite != null)
        {
            return spriteRenderer.sprite;
        }

        prefab = LoadPrefab(OneWayPlatformPrefabPath);
        spriteRenderer = prefab.GetComponent<SpriteRenderer>();
        if (spriteRenderer != null && spriteRenderer.sprite != null)
        {
            return spriteRenderer.sprite;
        }

        throw new FileNotFoundException("Unable to locate a reference sprite for KC030 builder visuals.");
    }
}
