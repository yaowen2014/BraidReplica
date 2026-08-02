using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class KC044RewindImmunitySupportSurfaceBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC044_RewindImmunitySupportSurface";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string ScenePath = SceneDirectory + "/KC044_RewindImmunitySupportSurface.unity";
    private const string PlayerPrefabPath = "Assets/Common/Prefabs/Characters/Player.prefab";
    private const string SolidObstaclePrefabPath = "Assets/Common/Prefabs/Environment/SolidObstacle.prefab";
    private const string MovingPlatformPrefabPath = "Assets/Common/Prefabs/Environment/SolidMovingPlatform.prefab";
    private const string TimeRewindManagerPrefabPath = "Assets/Common/Prefabs/Systems/TimeRewindManager.prefab";

    [MenuItem("Tools/KC044/Build Or Rebuild Rewind Immunity Support Surface Scene")]
    public static void BuildOrRebuild()
    {
        Directory.CreateDirectory(SceneDirectory);

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC044_RewindImmunitySupportSurface";

        CreateCamera();
        PrefabUtility.InstantiatePrefab(LoadPrefab(TimeRewindManagerPrefabPath));
        CreatePlayer();
        CreateInstructionLabel();
        CreateGround("Ground", new Vector3(0f, -3.5f, 0f), new Vector3(30f, 1f, 1f), false);

        CreateGround("Protected_SolidObstacle", new Vector3(-8f, -1f, 0f), new Vector3(4f, 0.75f, 1f), true);
        CreateLabel("Protected SolidObstacle\nStand here: player ignores rewind", new Vector3(-8f, 0.8f, 0f), Color.green);

        CreateGround("Unprotected_Control", new Vector3(-2f, -1f, 0f), new Vector3(3f, 0.75f, 1f), false);
        CreateLabel("Control (no component)\nPlayer rewinds normally", new Vector3(-2f, 0.8f, 0f), Color.white);

        CreateProtectedMovingPlatform();
        CreateLabel("Protected SolidMovingPlatform\nPlatform rewinds; player does not", new Vector3(5.5f, 1.15f, 0f), Color.green);

        CreateGround("Protected_SideWall", new Vector3(11.25f, -1f, 0f), new Vector3(0.75f, 3.5f, 1f), true);
        CreateLabel("Side collision only\nmust not protect player", new Vector3(11.25f, 1.7f, 0f), Color.yellow);

        EditorSceneManager.SaveScene(scene, ScenePath);
        EnsureSceneInBuildSettings();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }

    private static void CreateCamera()
    {
        var cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        cameraObject.transform.position = new Vector3(0f, 0f, -10f);

        var camera = cameraObject.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 5.5f;
        camera.backgroundColor = new Color(0.08f, 0.1f, 0.14f, 1f);
        cameraObject.AddComponent<AudioListener>();
    }

    private static void CreatePlayer()
    {
        var player = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(PlayerPrefabPath));
        player.name = "Player";
        player.transform.position = new Vector3(-8f, 0.4f, 0f);
    }

    private static void CreateInstructionLabel()
    {
        CreateLabel(
            "KC044 · Rewind Immunity Support Surface\nHold Shift while standing on a green-labelled top surface. Leave it, then rewind again.",
            new Vector3(0f, 4.1f, 0f),
            new Color(0.82f, 0.9f, 1f, 1f),
            0.055f);
    }

    private static void CreateGround(string name, Vector3 position, Vector3 scale, bool addProtection)
    {
        var ground = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(SolidObstaclePrefabPath));
        ground.name = name;
        ground.transform.position = position;
        ground.transform.localScale = scale;
        if (addProtection)
        {
            ground.AddComponent<RewindImmunitySupportSurface>();
        }
    }

    private static void CreateProtectedMovingPlatform()
    {
        var platform = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(MovingPlatformPrefabPath));
        platform.name = "Protected_SolidMovingPlatform";
        platform.transform.position = new Vector3(5.5f, -1f, 0f);
        platform.AddComponent<RewindImmunitySupportSurface>();

        var movingPlatform = platform.GetComponent<SolidMovingPlatform>();
        var serializedPlatform = new SerializedObject(movingPlatform);
        serializedPlatform.FindProperty("movementAxis").enumValueIndex = (int)SolidMovingPlatform.MovementAxis.Horizontal;
        serializedPlatform.FindProperty("defaultHorizontalDirection").enumValueIndex = (int)SolidMovingPlatform.HorizontalDirection.Right;
        serializedPlatform.FindProperty("moveSpeed").floatValue = 1.5f;
        serializedPlatform.ApplyModifiedPropertiesWithoutUndo();

        CreateGround("Platform_Stop_Left", new Vector3(2.5f, -1f, 0f), new Vector3(0.5f, 2f, 1f), false);
        CreateGround("Platform_Stop_Right", new Vector3(8.5f, -1f, 0f), new Vector3(0.5f, 2f, 1f), false);
    }

    private static void CreateLabel(string text, Vector3 position, Color color, float characterSize = 0.038f)
    {
        var label = new GameObject("Label");
        label.transform.position = position;
        var textMesh = label.AddComponent<TextMesh>();
        textMesh.text = text;
        textMesh.anchor = TextAnchor.MiddleCenter;
        textMesh.alignment = TextAlignment.Center;
        textMesh.characterSize = characterSize;
        textMesh.fontSize = 42;
        textMesh.color = color;
        textMesh.GetComponent<MeshRenderer>().sortingOrder = 100;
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
        var sceneEntry = new EditorBuildSettingsScene(ScenePath, true);
        var existingIndex = scenes.FindIndex(scene => scene.path == ScenePath);
        if (existingIndex >= 0)
        {
            scenes[existingIndex] = sceneEntry;
        }
        else
        {
            scenes.Add(sceneEntry);
        }

        EditorBuildSettings.scenes = scenes.ToArray();
    }
}
