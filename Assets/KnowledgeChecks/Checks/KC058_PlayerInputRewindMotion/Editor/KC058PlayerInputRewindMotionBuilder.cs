using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class KC058PlayerInputRewindMotionBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC058_PlayerInputRewindMotion";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string ScenePath = SceneDirectory + "/KC058_PlayerInputRewindMotion.unity";
    private const string PlayerPrefabPath = "Assets/Common/Prefabs/Characters/Player.prefab";
    private const string TimeRewindManagerPrefabPath = "Assets/Common/Prefabs/Systems/TimeRewindManager.prefab";
    private const string SolidObstaclePrefabPath = "Assets/Common/Prefabs/Environment/SolidObstacle.prefab";

    [MenuItem("Tools/KC058/Build Or Rebuild Player Input Rewind Motion")]
    public static void BuildOrRebuild()
    {
        Directory.CreateDirectory(SceneDirectory);
        AssetDatabase.Refresh();

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC058_PlayerInputRewindMotion";
        CreateCamera();
        PrefabUtility.InstantiatePrefab(LoadPrefab(TimeRewindManagerPrefabPath));

        var ground = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(SolidObstaclePrefabPath));
        ground.name = "FlatValidationGround";
        ground.transform.position = new Vector3(0f, -0.75f, 0f);
        ground.transform.localScale = new Vector3(12f, 1f, 1f);

        var player = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(PlayerPrefabPath));
        player.name = "Player";
        player.transform.position = new Vector3(0f, 0f, 0f);
        var controller = player.GetComponent<PlayerController>();
        var body = player.GetComponent<Rigidbody2D>();
        if (controller == null || body == null)
        {
            throw new MissingComponentException("The common Player prefab must contain PlayerController and Rigidbody2D.");
        }

        var diagnostics = new GameObject("PlayerInputRewindMotionDiagnostics")
            .AddComponent<KC058PlayerInputRewindMotionDiagnostics>();
        diagnostics.Configure(controller, body);

        CreateLabel("InstructionLabel", "Automated validation: move, release input, rewind, then resume without input.", new Vector2(0f, 2f));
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
        camera.orthographicSize = 4.5f;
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
