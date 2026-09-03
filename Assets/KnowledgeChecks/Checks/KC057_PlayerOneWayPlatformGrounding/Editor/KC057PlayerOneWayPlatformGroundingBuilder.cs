using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class KC057PlayerOneWayPlatformGroundingBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC057_PlayerOneWayPlatformGrounding";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string ScenePath = SceneDirectory + "/KC057_PlayerOneWayPlatformGrounding.unity";
    private const string PlayerPrefabPath = "Assets/Common/Prefabs/Characters/Player.prefab";
    private const string TimeRewindManagerPrefabPath = "Assets/Common/Prefabs/Systems/TimeRewindManager.prefab";
    private const string OneWayPlatformPrefabPath = "Assets/Common/Prefabs/Environment/OneWayPlatform.prefab";
    private const string SolidObstaclePrefabPath = "Assets/Common/Prefabs/Environment/SolidObstacle.prefab";

    [MenuItem("Tools/KC057/Build Or Rebuild Player One-Way Platform Grounding")]
    public static void BuildOrRebuild()
    {
        Directory.CreateDirectory(SceneDirectory);
        AssetDatabase.Refresh();

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC057_PlayerOneWayPlatformGrounding";
        CreateCamera();
        PrefabUtility.InstantiatePrefab(LoadPrefab(TimeRewindManagerPrefabPath));

        var platform = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(OneWayPlatformPrefabPath));
        platform.name = "OneWayPlatform_UnderpassTarget";
        platform.transform.position = new Vector3(0f, 0f, 0f);
        platform.transform.localScale = new Vector3(4f, 1f, 1f);
        var platformEdge = platform.GetComponentInChildren<EdgeCollider2D>();
        if (platformEdge == null)
        {
            throw new MissingComponentException("The one-way platform prefab must contain an EdgeCollider2D.");
        }

        var ground = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(SolidObstaclePrefabPath));
        ground.name = "SafetyGround";
        ground.transform.position = new Vector3(-1.12f, -3.58f, 0f);
        ground.transform.rotation = Quaternion.Euler(0f, 0f, -21.763f);
        ground.transform.localScale = new Vector3(12f, 1f, 1f);

        var player = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(PlayerPrefabPath));
        player.name = "Player";
        player.transform.position = new Vector3(-2.05f, -0.47f, 0f);
        var controller = player.GetComponent<PlayerController>();
        var body = player.GetComponent<Rigidbody2D>();
        var collider = player.GetComponent<Collider2D>();
        if (controller == null || body == null || collider == null)
        {
            throw new MissingComponentException("The common Player prefab must contain PlayerController, Rigidbody2D, and Collider2D.");
        }

        var diagnostics = new GameObject("OneWayPlatformGroundingDiagnostics")
            .AddComponent<KC057PlayerOneWayPlatformGroundingDiagnostics>();
        diagnostics.Configure(controller, body, collider, platformEdge);
        diagnostics.enabled = false;

        CreateLabel("ValidationLabel", "Automatic check: pass upward through the platform, then land on top.", new Vector2(0f, 3.4f));
        EditorSceneManager.SaveScene(scene, ScenePath);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Selection.activeGameObject = player;
    }

    private static void CreateCamera()
    {
        var cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        cameraObject.transform.position = new Vector3(0f, 0f, -10f);
        var camera = cameraObject.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 5f;
        camera.backgroundColor = new Color(0.1f, 0.13f, 0.2f, 1f);
        cameraObject.AddComponent<AudioListener>();
    }

    private static void CreateLabel(string name, string text, Vector2 position)
    {
        var label = new GameObject(name);
        label.transform.position = position;
        var textMesh = label.AddComponent<TextMesh>();
        textMesh.text = text;
        textMesh.anchor = TextAnchor.MiddleCenter;
        textMesh.alignment = TextAlignment.Center;
        textMesh.characterSize = 0.07f;
        textMesh.fontSize = 32;
        textMesh.color = new Color(0.9f, 0.95f, 1f);
    }

    private static GameObject LoadPrefab(string path)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null)
        {
            throw new FileNotFoundException($"Missing prefab: {path}");
        }

        return prefab;
    }
}
