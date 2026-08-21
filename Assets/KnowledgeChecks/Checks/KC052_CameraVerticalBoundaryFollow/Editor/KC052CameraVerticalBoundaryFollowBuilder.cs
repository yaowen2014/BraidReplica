using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class KC052CameraVerticalBoundaryFollowBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC052_CameraVerticalBoundaryFollow";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string ScenePath = SceneDirectory + "/KC052_CameraVerticalBoundaryFollow.unity";
    private const string PlayerPrefabPath = "Assets/Common/Prefabs/Characters/Player.prefab";
    private const string SolidObstaclePrefabPath = "Assets/Common/Prefabs/Environment/SolidObstacle.prefab";

    [MenuItem("Tools/KC052/Build Or Rebuild Camera Vertical Boundary Follow")]
    public static void BuildOrRebuild()
    {
        EnsureDirectories();
        AssetDatabase.Refresh();

        var playerPrefab = LoadPrefab(PlayerPrefabPath);
        var solidObstaclePrefab = LoadPrefab(SolidObstaclePrefabPath);
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC052_CameraVerticalBoundaryFollow";

        var camera = CreateMainCamera();
        CreateBackdrop(solidObstaclePrefab);
        CreateGround(solidObstaclePrefab);
        CreateIntervalMarkers();

        var player = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab);
        player.name = "Player";
        player.transform.position = new Vector3(2f, 1.5f, 0f);

        var cameraFollow = camera.GetComponent<CameraFollowPlayer2D>();
        ConfigureCameraFollow(cameraFollow, player.transform);

        var diagnostics = new GameObject("CameraVerticalBoundaryDiagnostics");
        diagnostics.AddComponent<KC052CameraVerticalBoundaryDebugUI>().Configure(player.transform, camera, cameraFollow);

        EditorSceneManager.SaveScene(scene, ScenePath);
        EnsureSceneInBuildSettings();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Selection.activeGameObject = player;
    }

    private static void EnsureDirectories()
    {
        Directory.CreateDirectory(SceneDirectory);
    }

    private static Camera CreateMainCamera()
    {
        var cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        cameraObject.transform.position = new Vector3(2f, 5f, -10f);

        var camera = cameraObject.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 5f;
        camera.backgroundColor = new Color(0.06f, 0.09f, 0.15f);
        cameraObject.AddComponent<AudioListener>();
        cameraObject.AddComponent<CameraFollowPlayer2D>();
        return camera;
    }

    private static void ConfigureCameraFollow(CameraFollowPlayer2D cameraFollow, Transform player)
    {
        var serializedFollow = new SerializedObject(cameraFollow);
        serializedFollow.FindProperty("target").objectReferenceValue = player;
        serializedFollow.FindProperty("leftBoundaryX").floatValue = -8f;
        serializedFollow.FindProperty("rightBoundaryX").floatValue = 52f;

        var keyframes = serializedFollow.FindProperty("verticalBoundaryKeyframes");
        keyframes.arraySize = 5;
        SetKeyframe(keyframes.GetArrayElementAtIndex(0), 0f, 0f);
        SetKeyframe(keyframes.GetArrayElementAtIndex(1), 10f, 0f);
        SetKeyframe(keyframes.GetArrayElementAtIndex(2), 20f, -5f);
        SetKeyframe(keyframes.GetArrayElementAtIndex(3), 30f, -5f);
        SetKeyframe(keyframes.GetArrayElementAtIndex(4), 40f, -10f);
        serializedFollow.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetKeyframe(SerializedProperty keyframe, float playerX, float bottomY)
    {
        keyframe.FindPropertyRelative("playerX").floatValue = playerX;
        keyframe.FindPropertyRelative("bottomY").floatValue = bottomY;
    }

    private static void CreateBackdrop(GameObject solidObstaclePrefab)
    {
        var backdrop = (GameObject)PrefabUtility.InstantiatePrefab(solidObstaclePrefab);
        backdrop.name = "Backdrop";
        backdrop.transform.position = new Vector3(22f, 5f, 2f);
        backdrop.transform.localScale = new Vector3(64f, 30f, 1f);
        var renderer = backdrop.GetComponent<SpriteRenderer>();
        if (renderer != null)
        {
            renderer.color = new Color(0.12f, 0.17f, 0.27f);
            renderer.sortingOrder = -10;
        }

        var collider = backdrop.GetComponent<Collider2D>();
        if (collider != null)
        {
            Object.DestroyImmediate(collider);
        }
    }

    private static void CreateGround(GameObject solidObstaclePrefab)
    {
        var ground = (GameObject)PrefabUtility.InstantiatePrefab(solidObstaclePrefab);
        ground.name = "Ground";
        ground.transform.position = new Vector3(22f, -0.5f, 0f);
        ground.transform.localScale = new Vector3(64f, 1f, 1f);
        var renderer = ground.GetComponent<SpriteRenderer>();
        if (renderer != null)
        {
            renderer.color = new Color(0.24f, 0.69f, 0.5f);
            renderer.sortingOrder = -1;
        }
    }

    private static void CreateIntervalMarkers()
    {
        CreateMarker(0f, "X=0\nBottom 0");
        CreateMarker(10f, "X=10\n0 → -5");
        CreateMarker(20f, "X=20\nBottom -5");
        CreateMarker(30f, "X=30\nBottom -5");
        CreateMarker(40f, "X=40\nBottom -10");
    }

    private static void CreateMarker(float x, string text)
    {
        var marker = new GameObject($"Marker_X_{x:F0}");
        marker.transform.position = new Vector3(x, 2.5f, 0f);
        var renderer = marker.AddComponent<SpriteRenderer>();
        renderer.sprite = LoadReferenceSprite();
        renderer.color = new Color(1f, 0.8f, 0.25f, 0.9f);
        renderer.sortingOrder = 2;
        marker.transform.localScale = new Vector3(0.15f, 5f, 1f);

        var label = new GameObject($"Label_X_{x:F0}");
        label.transform.position = new Vector3(x, 5.5f, 0f);
        var textMesh = label.AddComponent<TextMesh>();
        textMesh.text = text;
        textMesh.characterSize = 0.11f;
        textMesh.fontSize = 36;
        textMesh.anchor = TextAnchor.MiddleCenter;
        textMesh.alignment = TextAlignment.Center;
        textMesh.color = Color.white;
    }

    private static Sprite LoadReferenceSprite()
    {
        var prefab = LoadPrefab(SolidObstaclePrefabPath);
        var renderer = prefab.GetComponent<SpriteRenderer>();
        if (renderer == null || renderer.sprite == null)
        {
            throw new FileNotFoundException($"Missing SpriteRenderer sprite on prefab: {SolidObstaclePrefabPath}");
        }

        return renderer.sprite;
    }

    private static void EnsureSceneInBuildSettings()
    {
        var scenes = EditorBuildSettings.scenes.ToList();
        var existingIndex = scenes.FindIndex(scene => scene.path == ScenePath);
        if (existingIndex >= 0)
        {
            scenes[existingIndex] = new EditorBuildSettingsScene(ScenePath, true);
        }
        else
        {
            scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
        }

        EditorBuildSettings.scenes = scenes.ToArray();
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
