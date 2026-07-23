using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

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
        CreateCameraStateDebugUi();

        CreateGround("Ground_Main", new Vector3(51.5f, -3f, 0f), new Vector3(165f, 1f, 1f));
        CreateGround("Left_Boundary", new Vector3(-31f, -0.25f, 0f), new Vector3(1f, 8f, 1f));
        CreateGround("Right_Boundary", new Vector3(134f, -0.25f, 0f), new Vector3(1f, 8f, 1f));

        CreateGround("Start_Ledge", new Vector3(-22f, -0.2f, 0f), new Vector3(6f, 0.75f, 1f));
        CreateGround("Region_B_Arch_Left", new Vector3(-8.97f, 1.51f, 0f), new Vector3(1f, 5.4f, 1f));
        CreateGround("Region_B_Arch_Right", new Vector3(34f, -0.15f, 0f), new Vector3(1f, 5.4f, 1f));
        CreateGround("Region_B_Roof", new Vector3(1.7999992f, 2.15f, 0f), new Vector3(24f, 1f, 1f));
        CreateOneWayPlatform("Return_Test_Platform", new Vector3(0.79999924f, 1.3f, 0f), new Vector3(3.2f, 0.45f, 1f));
        CreateGround("Narrow_Chamber_Left", new Vector3(34f, -0.2f, 0f), new Vector3(1f, 6f, 1f));
        CreateGround("Narrow_Chamber_Right", new Vector3(42f, -0.2f, 0f), new Vector3(1f, 6f, 1f));
        CreateGround("Narrow_Chamber_Roof", new Vector3(38f, 2.3f, 0f), new Vector3(10f, 1f, 1f));
        CreateOneWayPlatform("Vertical_Test_LowerPlatform", new Vector3(114f, 3.5f, 0f), new Vector3(8f, 0.45f, 1f));
        CreateOneWayPlatform("Vertical_Test_UpperPlatform", new Vector3(114f, 9.5f, 0f), new Vector3(8f, 0.45f, 1f));
        CreateOneWayPlatform("Vertical_Test_TopPlatform", new Vector3(114f, 15.5f, 0f), new Vector3(8f, 0.45f, 1f));

        CreateColorBand("Band_Start", new Vector3(-9f, -1.35f, 0f), new Vector2(40f, 0.55f), new Color(0.25f, 0.55f, 0.82f, 0.5f), -2);
        CreateColorBand("Band_EntryRoom", new Vector3(23f, -1.35f, 0f), new Vector2(20f, 0.55f), new Color(0.9f, 0.62f, 0.2f, 0.5f), -2);
        CreateColorBand("Band_Narrow", new Vector3(38f, -1.35f, 0f), new Vector2(6f, 0.55f), new Color(0.86f, 0.32f, 0.34f, 0.55f), -2);
        CreateColorBand("Band_OverlapBase", new Vector3(54f, -1.35f, 0f), new Vector2(22f, 0.55f), new Color(0.32f, 0.75f, 0.46f, 0.45f), -2);
        CreateColorBand("Band_OverlapPriority", new Vector3(53f, -0.5f, 0f), new Vector2(10f, 0.45f), new Color(1f, 0.2f, 0.55f, 0.55f), -1);
        CreateColorBand("Band_FastChain", new Vector3(79f, -1.35f, 0f), new Vector2(24f, 0.55f), new Color(0.76f, 0.38f, 0.95f, 0.45f), -2);
        CreateColorBand("Band_VerticalLower", new Vector3(114f, -1.35f, 0f), new Vector2(28f, 0.55f), new Color(0.2f, 0.78f, 0.88f, 0.5f), -2);
        CreateColorBand("Band_VerticalOverlap", new Vector3(130f, -1.35f, 0f), new Vector2(8f, 0.45f), new Color(1f, 0.62f, 0.2f, 0.62f), -1);

        CreateRegion(
            "Region_A_Start",
            leftBound: -31f,
            rightBound: 8f,
            priority: 1,
            enterFromLeftRule: CameraRegionTransitionRule.None,
            enterFromRightRule: CameraRegionTransitionRule.None,
            exitToLeftRule: CameraRegionTransitionRule.None,
            exitToRightRule: CameraRegionTransitionRule.None,
            enterFromLeftActivationOffset: 0f,
            enterFromLeftPlayerOffset: 0f,
            transitionDuration: 0.75f,
            easeType: CameraRegionEaseType.EaseInOut);

        CreateRegion(
            "Region_B_EntryRoom",
            leftBound: -10f,
            rightBound: 15f,
            priority: 0,
            enterFromLeftRule: CameraRegionTransitionRule.AlignRegionLeft,
            enterFromRightRule: CameraRegionTransitionRule.None,
            exitToLeftRule: CameraRegionTransitionRule.RecenterPlayer,
            exitToRightRule: CameraRegionTransitionRule.None,
            enterFromLeftActivationOffset: 5f,
            enterFromLeftPlayerOffset: 5f,
            transitionDuration: 1f,
            easeType: CameraRegionEaseType.SmoothDamp,
            regionObjectPosition: new Vector3(1.7999992f, 0.35000002f, 0f));

        CreateRegion(
            "Region_C_Narrow",
            leftBound: 34f,
            rightBound: 42f,
            priority: 0,
            enterFromLeftRule: CameraRegionTransitionRule.None,
            enterFromRightRule: CameraRegionTransitionRule.None,
            exitToLeftRule: CameraRegionTransitionRule.None,
            exitToRightRule: CameraRegionTransitionRule.None,
            enterFromLeftActivationOffset: 0f,
            enterFromLeftPlayerOffset: 0f,
            transitionDuration: 0.65f,
            easeType: CameraRegionEaseType.EaseInOut);

        CreateRegion(
            "Region_D_OverlapBase",
            leftBound: 42f,
            rightBound: 66f,
            priority: 0,
            enterFromLeftRule: CameraRegionTransitionRule.None,
            enterFromRightRule: CameraRegionTransitionRule.None,
            exitToLeftRule: CameraRegionTransitionRule.None,
            exitToRightRule: CameraRegionTransitionRule.None,
            enterFromLeftActivationOffset: 0f,
            enterFromLeftPlayerOffset: 0f,
            transitionDuration: 0.75f,
            easeType: CameraRegionEaseType.EaseInOut);

        CreateRegion(
            "Region_E_OverlapPriority",
            leftBound: 48f,
            rightBound: 58f,
            priority: 10,
            enterFromLeftRule: CameraRegionTransitionRule.None,
            enterFromRightRule: CameraRegionTransitionRule.None,
            exitToLeftRule: CameraRegionTransitionRule.None,
            exitToRightRule: CameraRegionTransitionRule.None,
            enterFromLeftActivationOffset: 0f,
            enterFromLeftPlayerOffset: 0f,
            transitionDuration: 0.75f,
            easeType: CameraRegionEaseType.EaseInOut);

        CreateRegion(
            "Region_F_FastChainA",
            leftBound: 66f,
            rightBound: 74f,
            priority: 0,
            enterFromLeftRule: CameraRegionTransitionRule.None,
            enterFromRightRule: CameraRegionTransitionRule.None,
            exitToLeftRule: CameraRegionTransitionRule.None,
            exitToRightRule: CameraRegionTransitionRule.None,
            enterFromLeftActivationOffset: 0f,
            enterFromLeftPlayerOffset: 0f,
            transitionDuration: 0.5f,
            easeType: CameraRegionEaseType.Linear);

        CreateRegion(
            "Region_G_FastChainB",
            leftBound: 74f,
            rightBound: 82f,
            priority: 1,
            enterFromLeftRule: CameraRegionTransitionRule.None,
            enterFromRightRule: CameraRegionTransitionRule.None,
            exitToLeftRule: CameraRegionTransitionRule.None,
            exitToRightRule: CameraRegionTransitionRule.None,
            enterFromLeftActivationOffset: 0f,
            enterFromLeftPlayerOffset: 0f,
            transitionDuration: 0.5f,
            easeType: CameraRegionEaseType.Linear);

        CreateRegion(
            "Region_H_FastChainC",
            leftBound: 82f,
            rightBound: 93f,
            priority: 2,
            enterFromLeftRule: CameraRegionTransitionRule.None,
            enterFromRightRule: CameraRegionTransitionRule.None,
            exitToLeftRule: CameraRegionTransitionRule.None,
            exitToRightRule: CameraRegionTransitionRule.None,
            enterFromLeftActivationOffset: 0f,
            enterFromLeftPlayerOffset: 0f,
            transitionDuration: 0.5f,
            easeType: CameraRegionEaseType.Linear);

        CreateRegion(
            "Region_I_VerticalLower",
            leftBound: 100f,
            rightBound: 128f,
            priority: 0,
            enterFromLeftRule: CameraRegionTransitionRule.AlignRegionLeft,
            enterFromRightRule: CameraRegionTransitionRule.None,
            exitToLeftRule: CameraRegionTransitionRule.None,
            exitToRightRule: CameraRegionTransitionRule.None,
            enterFromLeftActivationOffset: 0f,
            enterFromLeftPlayerOffset: 0f,
            transitionDuration: 0.75f,
            easeType: CameraRegionEaseType.Linear,
            useVerticalBounds: true,
            topBound: 7f,
            bottomBound: -3f,
            enterFromTopRule: CameraRegionTransitionRule.AlignRegionTop,
            exitToTopRule: CameraRegionTransitionRule.RecenterPlayer);

        CreateRegion(
            "Region_J_VerticalUpper",
            leftBound: 100f,
            rightBound: 128f,
            priority: 0,
            enterFromLeftRule: CameraRegionTransitionRule.None,
            enterFromRightRule: CameraRegionTransitionRule.None,
            exitToLeftRule: CameraRegionTransitionRule.None,
            exitToRightRule: CameraRegionTransitionRule.None,
            enterFromLeftActivationOffset: 0f,
            enterFromLeftPlayerOffset: 0f,
            transitionDuration: 0.75f,
            easeType: CameraRegionEaseType.Linear,
            useVerticalBounds: true,
            topBound: 20f,
            bottomBound: 7f,
            enterFromBottomRule: CameraRegionTransitionRule.AlignRegionBottom,
            exitToBottomRule: CameraRegionTransitionRule.RecenterPlayer,
            enterFromBottomActivationOffset: 1f,
            enterFromTopActivationOffset: 1f);

        CreateRegion(
            "Region_K_VerticalOverlapLower",
            leftBound: 128f,
            rightBound: 146f,
            priority: 0,
            enterFromLeftRule: CameraRegionTransitionRule.None,
            enterFromRightRule: CameraRegionTransitionRule.None,
            exitToLeftRule: CameraRegionTransitionRule.None,
            exitToRightRule: CameraRegionTransitionRule.None,
            enterFromLeftActivationOffset: 0f,
            enterFromLeftPlayerOffset: 0f,
            transitionDuration: 0.75f,
            easeType: CameraRegionEaseType.Linear,
            useVerticalBounds: true,
            topBound: 9f,
            bottomBound: -3f);

        CreateRegion(
            "Region_L_VerticalOverlapUpper",
            leftBound: 128f,
            rightBound: 146f,
            priority: 100,
            enterFromLeftRule: CameraRegionTransitionRule.None,
            enterFromRightRule: CameraRegionTransitionRule.None,
            exitToLeftRule: CameraRegionTransitionRule.None,
            exitToRightRule: CameraRegionTransitionRule.None,
            enterFromLeftActivationOffset: 0f,
            enterFromLeftPlayerOffset: 0f,
            transitionDuration: 0.75f,
            easeType: CameraRegionEaseType.Linear,
            useVerticalBounds: true,
            topBound: 17f,
            bottomBound: 5f);

        CreateRegion(
            "Region_M_ReturnFixedY",
            leftBound: 146f,
            rightBound: 165f,
            priority: 0,
            enterFromLeftRule: CameraRegionTransitionRule.AlignRegionLeft,
            enterFromRightRule: CameraRegionTransitionRule.None,
            exitToLeftRule: CameraRegionTransitionRule.None,
            exitToRightRule: CameraRegionTransitionRule.None,
            enterFromLeftActivationOffset: 0f,
            enterFromLeftPlayerOffset: 0f,
            transitionDuration: 0.75f,
            easeType: CameraRegionEaseType.Linear);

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
        serializedController.FindProperty("panTransitionSpeed").floatValue = 10f;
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

    private static void CreateCameraStateDebugUi()
    {
        var camera = Camera.main;
        var controller = camera != null ? camera.GetComponent<CameraRegionController>() : null;
        if (controller == null)
        {
            return;
        }

        var canvasObject = new GameObject("CameraRegionDebugCanvas", typeof(RectTransform));
        var canvas = canvasObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = short.MaxValue - 8;

        var scaler = canvasObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

        var panelObject = new GameObject("StatePanel", typeof(RectTransform), typeof(Image));
        panelObject.transform.SetParent(canvasObject.transform, false);
        var panelRect = panelObject.GetComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0f, 1f);
        panelRect.anchorMax = new Vector2(0f, 1f);
        panelRect.pivot = new Vector2(0f, 1f);
        panelRect.anchoredPosition = new Vector2(16f, -16f);
        panelRect.sizeDelta = new Vector2(460f, 52f);
        var panelImage = panelObject.GetComponent<Image>();
        panelImage.color = new Color(0.08f, 0.1f, 0.13f, 0.88f);
        panelImage.raycastTarget = false;

        var textObject = new GameObject("StateText", typeof(RectTransform), typeof(Text));
        textObject.transform.SetParent(panelObject.transform, false);
        var textRect = textObject.GetComponent<RectTransform>();
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(12f, 6f);
        textRect.offsetMax = new Vector2(-12f, -6f);

        var stateText = textObject.GetComponent<Text>();
        stateText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        stateText.fontSize = 22;
        stateText.fontStyle = FontStyle.Bold;
        stateText.alignment = TextAnchor.MiddleLeft;
        stateText.color = Color.white;
        stateText.horizontalOverflow = HorizontalWrapMode.Overflow;
        stateText.verticalOverflow = VerticalWrapMode.Truncate;
        stateText.raycastTarget = false;

        var markerObject = new GameObject("TransitionTargetMarker", typeof(RectTransform), typeof(Image));
        markerObject.transform.SetParent(canvasObject.transform, false);
        var markerRect = markerObject.GetComponent<RectTransform>();
        markerRect.anchorMin = new Vector2(0.5f, 0f);
        markerRect.anchorMax = new Vector2(0.5f, 1f);
        markerRect.pivot = new Vector2(0.5f, 0.5f);
        markerRect.sizeDelta = new Vector2(4f, 0f);
        var markerImage = markerObject.GetComponent<Image>();
        markerImage.color = new Color(0.2f, 0.9f, 1f, 0.9f);
        markerImage.raycastTarget = false;

        var markerLabelObject = new GameObject("TargetLabel", typeof(RectTransform), typeof(Text));
        markerLabelObject.transform.SetParent(markerObject.transform, false);
        var markerLabel = markerLabelObject.GetComponent<Text>();
        markerLabel.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        markerLabel.fontSize = 16;
        markerLabel.fontStyle = FontStyle.Bold;
        markerLabel.alignment = TextAnchor.UpperCenter;
        markerLabel.color = new Color(0.2f, 0.9f, 1f, 1f);
        markerLabel.horizontalOverflow = HorizontalWrapMode.Overflow;
        markerLabel.verticalOverflow = VerticalWrapMode.Truncate;
        markerLabel.raycastTarget = false;

        var horizontalMarkerObject = new GameObject("TransitionTargetHorizontalMarker", typeof(RectTransform), typeof(Image));
        horizontalMarkerObject.transform.SetParent(canvasObject.transform, false);
        var horizontalMarkerRect = horizontalMarkerObject.GetComponent<RectTransform>();
        horizontalMarkerRect.anchorMin = new Vector2(0f, 0.5f);
        horizontalMarkerRect.anchorMax = new Vector2(1f, 0.5f);
        horizontalMarkerRect.pivot = new Vector2(0.5f, 0.5f);
        horizontalMarkerRect.sizeDelta = new Vector2(0f, 4f);
        var horizontalMarkerImage = horizontalMarkerObject.GetComponent<Image>();
        horizontalMarkerImage.color = new Color(1f, 0.7f, 0.2f, 0.9f);
        horizontalMarkerImage.raycastTarget = false;

        var horizontalLabelObject = new GameObject("TargetYLabel", typeof(RectTransform), typeof(Text));
        horizontalLabelObject.transform.SetParent(horizontalMarkerObject.transform, false);
        var horizontalLabel = horizontalLabelObject.GetComponent<Text>();
        horizontalLabel.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        horizontalLabel.fontSize = 16;
        horizontalLabel.fontStyle = FontStyle.Bold;
        horizontalLabel.alignment = TextAnchor.MiddleRight;
        horizontalLabel.color = new Color(1f, 0.7f, 0.2f, 1f);
        horizontalLabel.horizontalOverflow = HorizontalWrapMode.Overflow;
        horizontalLabel.verticalOverflow = VerticalWrapMode.Truncate;
        horizontalLabel.raycastTarget = false;

        canvasObject.AddComponent<CameraRegionControllerDebugUI>().Configure(
            controller,
            stateText,
            canvasObject.GetComponent<RectTransform>(),
            markerRect,
            horizontalMarkerRect,
            markerLabel,
            horizontalLabel);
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
        float enterFromLeftActivationOffset,
        float enterFromLeftPlayerOffset,
        float transitionDuration,
        CameraRegionEaseType easeType,
        Vector3? regionObjectPosition = null,
        bool useVerticalBounds = false,
        float topBound = 8f,
        float bottomBound = -8f,
        CameraRegionTransitionRule enterFromBottomRule = CameraRegionTransitionRule.None,
        CameraRegionTransitionRule enterFromTopRule = CameraRegionTransitionRule.None,
        CameraRegionTransitionRule exitToBottomRule = CameraRegionTransitionRule.None,
        CameraRegionTransitionRule exitToTopRule = CameraRegionTransitionRule.None,
        float enterFromBottomActivationOffset = 0f,
        float enterFromTopActivationOffset = 0f)
    {
        var regionObject = new GameObject(name);
        regionObject.transform.position = regionObjectPosition
            ?? new Vector3((leftBound + rightBound) * 0.5f, 0f, 0f);

        var region = regionObject.AddComponent<CameraRegion2D>();
        var serializedRegion = new SerializedObject(region);
        serializedRegion.FindProperty("regionId").stringValue = name;
        serializedRegion.FindProperty("leftBound").floatValue = leftBound;
        serializedRegion.FindProperty("rightBound").floatValue = rightBound;
        serializedRegion.FindProperty("useVerticalBounds").boolValue = useVerticalBounds;
        serializedRegion.FindProperty("topBound").floatValue = topBound;
        serializedRegion.FindProperty("bottomBound").floatValue = bottomBound;
        serializedRegion.FindProperty("priority").intValue = priority;
        serializedRegion.FindProperty("enterFromLeftRule").enumValueIndex = (int)enterFromLeftRule;
        serializedRegion.FindProperty("enterFromRightRule").enumValueIndex = (int)enterFromRightRule;
        serializedRegion.FindProperty("exitToLeftRule").enumValueIndex = (int)exitToLeftRule;
        serializedRegion.FindProperty("exitToRightRule").enumValueIndex = (int)exitToRightRule;
        serializedRegion.FindProperty("enterFromBottomRule").enumValueIndex = (int)enterFromBottomRule;
        serializedRegion.FindProperty("enterFromTopRule").enumValueIndex = (int)enterFromTopRule;
        serializedRegion.FindProperty("exitToBottomRule").enumValueIndex = (int)exitToBottomRule;
        serializedRegion.FindProperty("exitToTopRule").enumValueIndex = (int)exitToTopRule;
        serializedRegion.FindProperty("enterFromLeftActivationOffset").floatValue = enterFromLeftActivationOffset;
        serializedRegion.FindProperty("enterFromLeftPlayerOffset").floatValue = enterFromLeftPlayerOffset;
        serializedRegion.FindProperty("enterFromBottomActivationOffset").floatValue = enterFromBottomActivationOffset;
        serializedRegion.FindProperty("enterFromTopActivationOffset").floatValue = enterFromTopActivationOffset;
        serializedRegion.FindProperty("transitionDuration").floatValue = transitionDuration;
        serializedRegion.FindProperty("transitionEaseType").enumValueIndex = (int)easeType;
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
