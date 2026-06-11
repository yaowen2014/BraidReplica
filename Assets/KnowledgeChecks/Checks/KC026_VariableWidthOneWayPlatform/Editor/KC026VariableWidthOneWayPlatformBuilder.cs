using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class KC026VariableWidthOneWayPlatformBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC026_VariableWidthOneWayPlatform";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string ScenePath = SceneDirectory + "/KC026_VariableWidthOneWayPlatform.unity";
    private const string PrefabDirectory = "Assets/Common/Prefabs/Environment";
    private const string VariablePlatformPrefabPath = PrefabDirectory + "/VariableWidthOneWayPlatform.prefab";
    private const string OneWayPlatformPrefabPath = PrefabDirectory + "/OneWayPlatform.prefab";
    private const string SolidObstaclePrefabPath = PrefabDirectory + "/SolidObstacle.prefab";
    private const string PlayerPrefabPath = "Assets/Common/Prefabs/Characters/Player.prefab";
    private const string TimeRewindManagerPrefabPath = "Assets/Common/Prefabs/Systems/TimeRewindManager.prefab";
    private const string LeftSpritePath = "Assets/Images/Environment/OneWayPlatforms/Sliced/one_way_platform_left.png";
    private const string MiddleSpritePath = "Assets/Images/Environment/OneWayPlatforms/Sliced/one_way_platform_middle.png";
    private const string RightSpritePath = "Assets/Images/Environment/OneWayPlatforms/Sliced/one_way_platform_right.png";

    [MenuItem("Tools/KC026/Build Or Rebuild Variable Width One Way Platform Assets")]
    public static void BuildOrRebuild()
    {
        EnsureDirectories();
        AssetDatabase.Refresh();
        var variablePlatformPrefab = BuildOrRebuildVariablePlatformPrefab();
        BuildOrRebuildValidationScene(variablePlatformPrefab);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }

    private static void EnsureDirectories()
    {
        Directory.CreateDirectory(SceneDirectory);
        Directory.CreateDirectory(PrefabDirectory);
    }

    private static GameObject BuildOrRebuildVariablePlatformPrefab()
    {
        var root = new GameObject("VariableWidthOneWayPlatform");
        var platform = root.AddComponent<VariableWidthOneWayPlatform>();

        var serializedObject = new SerializedObject(platform);
        serializedObject.FindProperty("width").intValue = 2;
        serializedObject.FindProperty("leftSprite").objectReferenceValue = LoadSprite(LeftSpritePath);
        serializedObject.FindProperty("middleSprite").objectReferenceValue = LoadSprite(MiddleSpritePath);
        serializedObject.FindProperty("rightSprite").objectReferenceValue = LoadSprite(RightSpritePath);
        serializedObject.FindProperty("sortingLayerName").stringValue = "Default";
        serializedObject.FindProperty("sortingOrder").intValue = 0;
        serializedObject.FindProperty("surfaceY").floatValue = 0.92f;
        serializedObject.FindProperty("leftSurfaceStartX").floatValue = 0.18f;
        serializedObject.FindProperty("leftSurfaceEndX").floatValue = 4.42f;
        serializedObject.FindProperty("middleSurfaceStartX").floatValue = 0.06f;
        serializedObject.FindProperty("middleSurfaceEndX").floatValue = 5.50f;
        serializedObject.FindProperty("rightSurfaceStartX").floatValue = 0.08f;
        serializedObject.FindProperty("rightSurfaceEndX").floatValue = 3.98f;
        serializedObject.FindProperty("edgeBevelWidth").floatValue = 0.45f;
        serializedObject.FindProperty("edgeBevelDrop").floatValue = 0.35f;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();

        platform.Rebuild();

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, VariablePlatformPrefabPath);
        Object.DestroyImmediate(root);
        return prefab;
    }

    private static void BuildOrRebuildValidationScene(GameObject variablePlatformPrefab)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC026_VariableWidthOneWayPlatform";

        CreateMainCamera(-18f, 18f);
        PrefabUtility.InstantiatePrefab(LoadPrefab(TimeRewindManagerPrefabPath));

        var player = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(PlayerPrefabPath));
        player.name = "Player";
        player.transform.position = new Vector3(-15f, -1.55f, 0f);
        ConfigureCameraTarget(player);

        CreateGround("Ground_Main", new Vector3(0f, -3f, 0f), new Vector3(42f, 1f, 1f));
        CreateGround("Step_Left", new Vector3(-11.5f, -1.95f, 0f), new Vector3(3f, 0.75f, 1f));
        CreateGround("Step_Center", new Vector3(-2.5f, -1.15f, 0f), new Vector3(3f, 0.75f, 1f));
        CreateGround("Step_Right", new Vector3(9.5f, -0.35f, 0f), new Vector3(3f, 0.75f, 1f));

        CreateVariablePlatform(variablePlatformPrefab, "VariableWidth_2", new Vector3(-11.5f, -0.7f, 0f), 2);
        CreateVariablePlatform(variablePlatformPrefab, "VariableWidth_3", new Vector3(-2.5f, 0f, 0f), 3);
        CreateVariablePlatform(variablePlatformPrefab, "VariableWidth_5", new Vector3(6.5f, 0.7f, 0f), 5);

        var legacyPlatform = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(OneWayPlatformPrefabPath));
        legacyPlatform.name = "LegacyOneWayPlatform_Control";
        legacyPlatform.transform.position = new Vector3(14.5f, 1.15f, 0f);
        legacyPlatform.transform.localScale = new Vector3(3f, 0.4f, 1f);

        EditorSceneManager.SaveScene(scene, ScenePath);
    }

    private static void CreateVariablePlatform(GameObject variablePlatformPrefab, string name, Vector3 position, int width)
    {
        var platformObject = (GameObject)PrefabUtility.InstantiatePrefab(variablePlatformPrefab);
        platformObject.name = name;
        platformObject.transform.position = position;

        var platform = platformObject.GetComponent<VariableWidthOneWayPlatform>();
        var serializedObject = new SerializedObject(platform);
        serializedObject.FindProperty("width").intValue = width;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();
        platform.Rebuild();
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
        cameraObject.transform.position = new Vector3(0f, 0.5f, -10f);

        var camera = cameraObject.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 7f;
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

    private static Sprite LoadSprite(string path)
    {
        var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        if (sprite == null)
        {
            throw new FileNotFoundException($"Missing sprite at path: {path}");
        }

        return sprite;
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
