using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class KC027MultiLayerParallaxBackgroundBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC027_MultiLayerParallaxBackground";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string ScenePath = SceneDirectory + "/KC027_MultiLayerParallaxBackground.unity";
    private const string SolidObstaclePrefabPath = "Assets/Common/Prefabs/Environment/SolidObstacle.prefab";
    private const string OneWayPlatformPrefabPath = "Assets/Common/Prefabs/Environment/OneWayPlatform.prefab";
    private const string PlayerPrefabPath = "Assets/Common/Prefabs/Characters/Player.prefab";
    private const string TimeRewindManagerPrefabPath = "Assets/Common/Prefabs/Systems/TimeRewindManager.prefab";

    [MenuItem("Tools/KC027/Build Or Rebuild Multi Layer Parallax Background Validation Scene")]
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
        Directory.CreateDirectory(SceneDirectory);
    }

    private static void BuildOrRebuildValidationScene()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC027_MultiLayerParallaxBackground";

        CreateMainCamera(-18f, 44f);
        PrefabUtility.InstantiatePrefab(LoadPrefab(TimeRewindManagerPrefabPath));

        var delayedFiniteAccent = CreateParallaxBackground();

        var player = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(PlayerPrefabPath));
        player.name = "Player";
        player.transform.position = new Vector3(-12f, -1.55f, 0f);
        ConfigureCameraTarget(player);
        CreateRewindDiagnostics(delayedFiniteAccent);

        CreateGround("Ground_Main", new Vector3(13f, -3f, 0f), new Vector3(64f, 1f, 1f));
        CreateGround("Ground_StartRise", new Vector3(-9f, -2f, 0f), new Vector3(5f, 0.75f, 1f));
        CreateGround("Ground_MidRise", new Vector3(5f, -1.4f, 0f), new Vector3(6f, 0.75f, 1f));
        CreateGround("Ground_HighRise", new Vector3(19f, -0.7f, 0f), new Vector3(6f, 0.75f, 1f));
        CreateGround("Ground_EndRise", new Vector3(33f, -0.1f, 0f), new Vector3(6f, 0.75f, 1f));

        CreateOneWayPlatform("OneWay_Perch_A", new Vector3(-1f, 1.25f, 0f), new Vector3(2.6f, 0.45f, 1f));
        CreateOneWayPlatform("OneWay_Perch_B", new Vector3(12f, 2.05f, 0f), new Vector3(2.6f, 0.45f, 1f));
        CreateOneWayPlatform("OneWay_Perch_C", new Vector3(27f, 2.75f, 0f), new Vector3(2.6f, 0.45f, 1f));

        CreateCameraBoundaryStop("Boundary_Stop_Left", new Vector3(-18f, -0.5f, 0f));
        CreateCameraBoundaryStop("Boundary_Stop_Right", new Vector3(44f, 1.35f, 0f));

        EditorSceneManager.SaveScene(scene, ScenePath);
    }

    private static ParallaxLayer CreateParallaxBackground()
    {
        var root = new GameObject("ParallaxBackground");
        var system = root.AddComponent<ParallaxBackgroundSystem>();

        CreateLayer(
            root.transform,
            "FarBackground",
            parallaxFactor: 0.12f,
            loopHorizontally: true,
            tileWidth: 26f,
            startOffsetX: -4f,
            horizontalLoopBuffer: 4f,
            sortingOrder: -40,
            baseLocalPosition: new Vector3(0f, 5f, 0f),
            tileCount: 3,
            tileHeight: 8f,
            baseColor: new Color(0.36f, 0.49f, 0.67f, 1f),
            accentColor: new Color(0.48f, 0.63f, 0.78f, 1f),
            pillarHeightMultiplier: 0.55f);

        CreateLayer(
            root.transform,
            "MidBackground",
            parallaxFactor: 0.3f,
            loopHorizontally: true,
            tileWidth: 22f,
            startOffsetX: -1.5f,
            horizontalLoopBuffer: 3f,
            sortingOrder: -30,
            baseLocalPosition: new Vector3(0f, 2.2f, 0f),
            tileCount: 3,
            tileHeight: 5.5f,
            baseColor: new Color(0.43f, 0.58f, 0.58f, 1f),
            accentColor: new Color(0.64f, 0.82f, 0.73f, 1f),
            pillarHeightMultiplier: 0.78f);

        CreateLayer(
            root.transform,
            "NearBackground",
            parallaxFactor: 0.52f,
            loopHorizontally: true,
            tileWidth: 18f,
            startOffsetX: 1f,
            horizontalLoopBuffer: 2.5f,
            sortingOrder: -20,
            baseLocalPosition: new Vector3(0f, -0.2f, 0f),
            tileCount: 3,
            tileHeight: 4f,
            baseColor: new Color(0.55f, 0.66f, 0.49f, 1f),
            accentColor: new Color(0.78f, 0.87f, 0.64f, 1f),
            pillarHeightMultiplier: 1f);

        CreateLayer(
            root.transform,
            "Foreground",
            parallaxFactor: 0.78f,
            loopHorizontally: true,
            tileWidth: 14f,
            startOffsetX: 0.5f,
            horizontalLoopBuffer: 2f,
            sortingOrder: -10,
            baseLocalPosition: new Vector3(0f, -2.1f, 0f),
            tileCount: 3,
            tileHeight: 2.25f,
            baseColor: new Color(0.2f, 0.35f, 0.18f, 1f),
            accentColor: new Color(0.42f, 0.58f, 0.25f, 1f),
            pillarHeightMultiplier: 1.15f);

        CreateLayer(
            root.transform,
            "FiniteAccent",
            parallaxFactor: 0.62f,
            loopHorizontally: false,
            tileWidth: 16f,
            startOffsetX: 7f,
            horizontalLoopBuffer: 0f,
            sortingOrder: -15,
            baseLocalPosition: new Vector3(0f, -0.6f, 0f),
            tileCount: 1,
            tileHeight: 3.8f,
            baseColor: new Color(0.72f, 0.63f, 0.47f, 0.95f),
            accentColor: new Color(0.9f, 0.82f, 0.58f, 1f),
            pillarHeightMultiplier: 0.95f);

        var delayedFiniteAccent = CreateLayer(
            root.transform,
            "DelayedFiniteAccent",
            parallaxFactor: 0.62f,
            loopHorizontally: false,
            tileWidth: 10f,
            startOffsetX: 0f,
            horizontalLoopBuffer: 0f,
            sortingOrder: -16,
            baseLocalPosition: new Vector3(26f, 0.8f, 0f),
            tileCount: 1,
            tileHeight: 3.2f,
            baseColor: new Color(0.77f, 0.53f, 0.42f, 0.95f),
            accentColor: new Color(0.97f, 0.75f, 0.54f, 1f),
            pillarHeightMultiplier: 0.85f,
            activationMode: 1,
            activationBuffer: 3f);

        system.RefreshLayersFromChildren();
        return delayedFiniteAccent;
    }

    private static ParallaxLayer CreateLayer(
        Transform parent,
        string layerName,
        float parallaxFactor,
        bool loopHorizontally,
        float tileWidth,
        float startOffsetX,
        float horizontalLoopBuffer,
        int sortingOrder,
        Vector3 baseLocalPosition,
        int tileCount,
        float tileHeight,
        Color baseColor,
        Color accentColor,
        float pillarHeightMultiplier,
        int activationMode = 0,
        float activationBuffer = 2f)
    {
        var layerObject = new GameObject(layerName);
        layerObject.transform.SetParent(parent, false);
        layerObject.transform.localPosition = baseLocalPosition;

        var layer = layerObject.AddComponent<ParallaxLayer>();
        var serializedLayer = new SerializedObject(layer);
        serializedLayer.FindProperty("layerEnabled").boolValue = true;
        serializedLayer.FindProperty("parallaxFactor").floatValue = parallaxFactor;
        serializedLayer.FindProperty("activationMode").enumValueIndex = activationMode;
        serializedLayer.FindProperty("activationBuffer").floatValue = activationBuffer;
        serializedLayer.FindProperty("loopHorizontally").boolValue = loopHorizontally;
        serializedLayer.FindProperty("tileWidth").floatValue = tileWidth;
        serializedLayer.FindProperty("autoCalculateTileWidthFromRenderer").boolValue = false;
        serializedLayer.FindProperty("startOffsetX").floatValue = startOffsetX;
        serializedLayer.FindProperty("horizontalLoopBuffer").floatValue = horizontalLoopBuffer;
        serializedLayer.FindProperty("autoPopulateTilesFromChildren").boolValue = true;
        serializedLayer.ApplyModifiedPropertiesWithoutUndo();

        var startingIndex = -(tileCount / 2);
        for (var i = 0; i < tileCount; i++)
        {
            var tile = new GameObject($"{layerName}_Tile_{i + 1}");
            tile.transform.SetParent(layerObject.transform, false);
            tile.transform.localPosition = new Vector3((startingIndex + i) * tileWidth, 0f, 0f);

            CreateScenicTile(tile.transform, tileWidth, tileHeight, sortingOrder, baseColor, accentColor, pillarHeightMultiplier);
        }

        layer.RefreshTilesFromChildren();
        return layer;
    }

    private static void CreateRewindDiagnostics(ParallaxLayer delayedFiniteAccent)
    {
        var diagnosticsObject = new GameObject("KC027 Parallax Rewind Diagnostics");
        var diagnostics = diagnosticsObject.AddComponent<KC027ParallaxRewindDiagnostics>();
        var serializedDiagnostics = new SerializedObject(diagnostics);
        serializedDiagnostics.FindProperty("targetLayer").objectReferenceValue = delayedFiniteAccent;
        serializedDiagnostics.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void CreateScenicTile(
        Transform parent,
        float tileWidth,
        float tileHeight,
        int sortingOrder,
        Color baseColor,
        Color accentColor,
        float pillarHeightMultiplier)
    {
        CreateSpriteVisual(
            parent,
            "BaseBand",
            new Vector3(0f, -tileHeight * 0.42f, 0f),
            tileWidth,
            tileHeight * 0.38f,
            baseColor,
            sortingOrder);

        CreateSpriteVisual(
            parent,
            "Pillar_Left",
            new Vector3(-tileWidth * 0.3f, -tileHeight * 0.16f, 0f),
            tileWidth * 0.22f,
            tileHeight * pillarHeightMultiplier,
            accentColor,
            sortingOrder);

        CreateSpriteVisual(
            parent,
            "Pillar_Center",
            new Vector3(0f, -tileHeight * 0.1f, 0f),
            tileWidth * 0.26f,
            tileHeight * (pillarHeightMultiplier + 0.25f),
            baseColor * 1.08f,
            sortingOrder);

        CreateSpriteVisual(
            parent,
            "Pillar_Right",
            new Vector3(tileWidth * 0.28f, -tileHeight * 0.19f, 0f),
            tileWidth * 0.18f,
            tileHeight * (pillarHeightMultiplier * 0.85f),
            accentColor * 0.92f,
            sortingOrder);

        CreateSpriteVisual(
            parent,
            "Cap_Left",
            new Vector3(-tileWidth * 0.3f, tileHeight * 0.34f, 0f),
            tileWidth * 0.28f,
            tileHeight * 0.16f,
            accentColor * 1.08f,
            sortingOrder + 1);

        CreateSpriteVisual(
            parent,
            "Cap_Right",
            new Vector3(tileWidth * 0.28f, tileHeight * 0.23f, 0f),
            tileWidth * 0.24f,
            tileHeight * 0.14f,
            baseColor * 0.9f,
            sortingOrder + 1);
    }

    private static void CreateSpriteVisual(
        Transform parent,
        string name,
        Vector3 localPosition,
        float width,
        float height,
        Color color,
        int sortingOrder)
    {
        var sprite = LoadReferenceSprite();
        var visual = new GameObject(name);
        visual.transform.SetParent(parent, false);
        visual.transform.localPosition = localPosition;
        visual.transform.localScale = ComputeScaleForSize(sprite, width, height);

        var renderer = visual.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.color = color;
        renderer.sortingOrder = sortingOrder;
    }

    private static Vector3 ComputeScaleForSize(Sprite sprite, float width, float height)
    {
        var spriteSize = sprite.bounds.size;
        var scaleX = spriteSize.x > 0f ? width / spriteSize.x : width;
        var scaleY = spriteSize.y > 0f ? height / spriteSize.y : height;
        return new Vector3(scaleX, scaleY, 1f);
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

    private static void CreateCameraBoundaryStop(string name, Vector3 position)
    {
        var stop = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(SolidObstaclePrefabPath));
        stop.name = name;
        stop.transform.position = position;
        stop.transform.localScale = new Vector3(1f, 4f, 1f);
    }

    private static void CreateMainCamera(float leftBoundaryX, float rightBoundaryX)
    {
        var cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        cameraObject.transform.position = new Vector3(0f, 0.2f, -10f);

        var camera = cameraObject.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 5f;
        camera.backgroundColor = new Color(0.64f, 0.81f, 0.92f, 1f);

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

        throw new FileNotFoundException("Failed to resolve a reference sprite for KC027 parallax visuals.");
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
