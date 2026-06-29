using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class KC035StaticBackgroundImageBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC035_StaticBackgroundImage";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string ScenePath = SceneDirectory + "/KC035_StaticBackgroundImage.unity";
    private const string BackgroundSpritePath = "Assets/Images/world2-bg.jpg";
    private const string SolidObstaclePrefabPath = "Assets/Common/Prefabs/Environment/SolidObstacle.prefab";
    private const string OneWayPlatformPrefabPath = "Assets/Common/Prefabs/Environment/OneWayPlatform.prefab";
    private const string PlayerPrefabPath = "Assets/Common/Prefabs/Characters/Player.prefab";
    private const string TimeRewindManagerPrefabPath = "Assets/Common/Prefabs/Systems/TimeRewindManager.prefab";

    [MenuItem("Tools/KC035/Build Or Rebuild Static Background Image Validation Scene")]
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
        scene.name = "KC035_StaticBackgroundImage";

        var camera = CreateMainCamera(-16f, 30f);
        PrefabUtility.InstantiatePrefab(LoadPrefab(TimeRewindManagerPrefabPath));
        CreateStaticBackground(camera);

        var player = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(PlayerPrefabPath));
        player.name = "Player";
        player.transform.position = new Vector3(-11f, -1.55f, 0f);
        ConfigureCameraTarget(player);

        CreateGround("Ground_Main", new Vector3(7f, -3f, 0f), new Vector3(50f, 1f, 1f));
        CreateGround("Ground_StartRise", new Vector3(-8f, -2.15f, 0f), new Vector3(5f, 0.75f, 1f));
        CreateGround("Ground_MidRise", new Vector3(4f, -1.55f, 0f), new Vector3(5f, 0.75f, 1f));
        CreateGround("Ground_EndRise", new Vector3(18f, -0.95f, 0f), new Vector3(6f, 0.75f, 1f));

        CreateOneWayPlatform("OneWay_Left", new Vector3(-2f, 1.15f, 0f), new Vector3(2.4f, 0.45f, 1f));
        CreateOneWayPlatform("OneWay_Mid", new Vector3(10f, 1.95f, 0f), new Vector3(2.8f, 0.45f, 1f));
        CreateOneWayPlatform("OneWay_Right", new Vector3(23f, 2.85f, 0f), new Vector3(2.8f, 0.45f, 1f));

        CreateCameraBoundaryStop("Boundary_Stop_Left", new Vector3(-16f, -0.5f, 0f));
        CreateCameraBoundaryStop("Boundary_Stop_Right", new Vector3(30f, 1.35f, 0f));

        EditorSceneManager.SaveScene(scene, ScenePath);
    }

    private static Camera CreateMainCamera(float leftBoundaryX, float rightBoundaryX)
    {
        var cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        cameraObject.transform.position = new Vector3(0f, 0.2f, -10f);

        var camera = cameraObject.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 5f;
        camera.backgroundColor = new Color(0.86f, 0.93f, 0.98f, 1f);

        cameraObject.AddComponent<AudioListener>();
        var follow = cameraObject.AddComponent<CameraFollowPlayer2D>();
        var serializedFollow = new SerializedObject(follow);
        serializedFollow.FindProperty("leftBoundaryX").floatValue = leftBoundaryX;
        serializedFollow.FindProperty("rightBoundaryX").floatValue = rightBoundaryX;
        serializedFollow.ApplyModifiedPropertiesWithoutUndo();
        return camera;
    }

    private static void CreateStaticBackground(Camera camera)
    {
        var sprite = LoadBackgroundSprite();
        var backgroundRoot = new GameObject("BackgroundRoot");
        backgroundRoot.transform.SetParent(camera.transform, false);
        backgroundRoot.transform.localPosition = Vector3.zero;

        var background = new GameObject("StaticBackground");
        background.transform.SetParent(backgroundRoot.transform, false);
        background.transform.localPosition = new Vector3(0f, 0.25f, 10f);
        background.transform.localScale = ComputeCoverScale(camera, sprite, 1.08f);

        var renderer = background.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.sortingOrder = -100;
        renderer.maskInteraction = SpriteMaskInteraction.None;
    }

    private static Vector3 ComputeCoverScale(Camera camera, Sprite sprite, float paddingMultiplier)
    {
        var spriteSize = sprite.bounds.size;
        var viewHeight = camera.orthographicSize * 2f;
        var viewWidth = viewHeight * camera.aspect;

        var scale = Mathf.Max(
            spriteSize.x > 0f ? viewWidth / spriteSize.x : 1f,
            spriteSize.y > 0f ? viewHeight / spriteSize.y : 1f);

        scale *= paddingMultiplier;
        return new Vector3(scale, scale, 1f);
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

    private static Sprite LoadBackgroundSprite()
    {
        var sprites = AssetDatabase.LoadAllAssetsAtPath(BackgroundSpritePath).OfType<Sprite>().ToArray();
        if (sprites.Length == 0)
        {
            throw new FileNotFoundException($"Missing background sprite at path: {BackgroundSpritePath}");
        }

        return sprites[0];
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
