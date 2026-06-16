using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class KC033IgnoreTimeRewindKeyDoorBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC033_IgnoreTimeRewindKeyDoor";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string ScenePath = SceneDirectory + "/KC033_IgnoreTimeRewindKeyDoor.unity";

    private const string PlayerPrefabPath = "Assets/Common/Prefabs/Characters/Player.prefab";
    private const string DoorPrefabPath = "Assets/Common/Prefabs/Interactables/Door.prefab";
    private const string KeyPrefabPath = "Assets/Common/Prefabs/Interactables/Key.prefab";
    private const string SolidObstaclePrefabPath = "Assets/Common/Prefabs/Environment/SolidObstacle.prefab";
    private const string TimeRewindManagerPrefabPath = "Assets/Common/Prefabs/Systems/TimeRewindManager.prefab";

    [MenuItem("Tools/KC033/Build Or Rebuild IgnoreTimeRewind Key Door Scene")]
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
        scene.name = "KC033_IgnoreTimeRewindKeyDoor";

        CreateMainCamera(-22f, 22f);
        PrefabUtility.InstantiatePrefab(LoadPrefab(TimeRewindManagerPrefabPath));

        var player = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(PlayerPrefabPath));
        player.name = "Player";
        player.transform.position = new Vector3(-18f, -1.45f, 0f);
        ConfigureCameraTarget(player);

        CreateGround("Ground_Main", new Vector3(0f, -3f, 0f), new Vector3(44f, 1f, 1f));
        CreateGround("Left_Boundary", new Vector3(-22f, -0.25f, 0f), new Vector3(1f, 8f, 1f));
        CreateGround("Right_Boundary", new Vector3(22f, -0.25f, 0f), new Vector3(1f, 8f, 1f));

        CreateGround("Normal_Key_Pad", new Vector3(-14.5f, -1.8f, 0f), new Vector3(2f, 0.6f, 1f));
        CreateGround("Ignore_Key_Pad", new Vector3(0.5f, -1.8f, 0f), new Vector3(2f, 0.6f, 1f));

        var normalKey = CreateKeyInstance("Key_Normal", new Vector3(-14.5f, -1.15f, 0f), ignoreTimeRewind: false);
        var ignoreKey = CreateKeyInstance("Key_IgnoreTimeRewind", new Vector3(0.5f, -1.15f, 0f), ignoreTimeRewind: true);

        var normalDoor = CreateDoorInstance("Door_Normal", new Vector3(-9f, -1f, 0f), ignoreTimeRewind: false);
        var ignoreDoor = CreateDoorInstance("Door_IgnoreTimeRewind", new Vector3(6f, -1f, 0f), ignoreTimeRewind: true);

        normalKey.transform.SetParent(null);
        ignoreKey.transform.SetParent(null);
        normalDoor.transform.SetParent(null);
        ignoreDoor.transform.SetParent(null);

        EditorSceneManager.SaveScene(scene, ScenePath);
        EnsureSceneInBuildSettings();
    }

    private static GameObject CreateKeyInstance(string name, Vector3 position, bool ignoreTimeRewind)
    {
        var key = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(KeyPrefabPath));
        key.name = name;
        key.transform.position = position;
        SyncIgnoreTimeRewind(key, ignoreTimeRewind);
        return key;
    }

    private static GameObject CreateDoorInstance(string name, Vector3 position, bool ignoreTimeRewind)
    {
        var door = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(DoorPrefabPath));
        door.name = name;
        door.transform.position = position;
        SyncIgnoreTimeRewind(door, ignoreTimeRewind);
        return door;
    }

    private static void SyncIgnoreTimeRewind(GameObject target, bool enabled)
    {
        if (target == null)
        {
            return;
        }

        var ignore = target.GetComponent<IgnoreTimeRewind>();
        var visual = target.GetComponent<IgnoreTimeRewindVisual>();

        if (enabled)
        {
            if (ignore == null)
            {
                target.AddComponent<IgnoreTimeRewind>();
            }

            return;
        }

        if (visual != null)
        {
            Object.DestroyImmediate(visual);
        }

        if (ignore != null)
        {
            Object.DestroyImmediate(ignore);
        }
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

    private static void CreateMainCamera(float leftBoundaryX, float rightBoundaryX)
    {
        var cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        cameraObject.transform.position = new Vector3(0f, 0f, -10f);

        var camera = cameraObject.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 5f;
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
