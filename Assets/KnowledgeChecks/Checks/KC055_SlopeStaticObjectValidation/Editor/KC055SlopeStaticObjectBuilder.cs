using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class KC055SlopeStaticObjectBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC055_SlopeStaticObjectValidation";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string ScenePath = SceneDirectory + "/KC055_SlopeStaticObjectValidation.unity";
    private const string KeyPrefabPath = "Assets/Common/Prefabs/Interactables/Key.prefab";
    private const string UsedKeyPrefabPath = "Assets/Common/Prefabs/Interactables/UsedKey.prefab";
    private const string PatrolPrefabPath = "Assets/Common/Prefabs/Characters/PatrolEnemy.prefab";
    private const string RabbitPrefabPath = "Assets/Common/Prefabs/Characters/AmbushRabbitEnemy.prefab";
    private const string WhiteSpritePath = "Assets/KnowledgeChecks/Checks/KC050_PlayerSlopeTraversal/Sprites/KC050_White.png";

    [MenuItem("Tools/KC055/Build Or Rebuild Slope Static Object Validation")]
    public static void BuildOrRebuild()
    {
        Directory.CreateDirectory(SceneDirectory);
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC055_SlopeStaticObjectValidation";

        CreateCamera();
        var whiteSprite = AssetDatabase.LoadAssetAtPath<Sprite>(WhiteSpritePath);
        CreateSlope("Slope10_893", whiteSprite, new Vector2(-4f, -1f), 10.893f);
        CreateSlope("Slope25", whiteSprite, new Vector2(5f, 0.6f), 25f);

        var key = InstantiatePrefab<KeyPickup>(KeyPrefabPath, new Vector3(-5.2f, -0.25f, 0f));
        var usedKey = InstantiatePrefab<UsedKeyDrop>(UsedKeyPrefabPath, new Vector3(-2.7f, 0.25f, 0f));
        var patrol = InstantiatePrefab<EnemyPatrol>(PatrolPrefabPath, new Vector3(3.4f, 1.1f, 0f));
        var rabbit = InstantiatePrefab<AmbushRabbitEnemy>(RabbitPrefabPath, new Vector3(6.2f, 2.4f, 0f));
        SetSerializedFloat(patrol, "moveSpeed", 0f);

        var diagnosticsObject = new GameObject("SlopeStaticObjectDiagnostics");
        var diagnostics = diagnosticsObject.AddComponent<KC055SlopeStaticObjectDiagnostics>();
        var serializedDiagnostics = new SerializedObject(diagnostics);
        serializedDiagnostics.FindProperty("key").objectReferenceValue = key;
        serializedDiagnostics.FindProperty("usedKey").objectReferenceValue = usedKey;
        serializedDiagnostics.FindProperty("patrolEnemy").objectReferenceValue = patrol;
        serializedDiagnostics.FindProperty("ambushRabbit").objectReferenceValue = rabbit;
        serializedDiagnostics.ApplyModifiedPropertiesWithoutUndo();

        CreateLabel("Slope10Label", "10.893°", new Vector2(-4f, 2.1f));
        CreateLabel("Slope25Label", "25°", new Vector2(5f, 4.4f));
        EditorSceneManager.SaveScene(scene, ScenePath);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Selection.activeGameObject = diagnosticsObject;
    }

    private static T InstantiatePrefab<T>(string path, Vector3 position) where T : Component
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null)
        {
            throw new FileNotFoundException($"Missing prefab: {path}");
        }

        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        instance.transform.position = position;
        var component = instance.GetComponent<T>();
        if (component == null)
        {
            throw new MissingComponentException($"{path} does not contain {typeof(T).Name}.");
        }

        return component;
    }

    private static void CreateSlope(string objectName, Sprite sprite, Vector2 position, float angle)
    {
        var slope = new GameObject(objectName);
        slope.transform.position = position;
        slope.transform.rotation = Quaternion.Euler(0f, 0f, angle);
        slope.transform.localScale = new Vector3(8f, 0.6f, 1f);
        var collider = slope.AddComponent<BoxCollider2D>();
        collider.size = Vector2.one;

        if (sprite != null)
        {
            var renderer = slope.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.color = new Color(0.25f, 0.69f, 0.5f);
        }
    }

    private static void CreateCamera()
    {
        var cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        cameraObject.transform.position = new Vector3(0.5f, 1.5f, -10f);
        var camera = cameraObject.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 6f;
        camera.backgroundColor = new Color(0.06f, 0.09f, 0.15f, 1f);
    }

    private static void CreateLabel(string objectName, string text, Vector2 position)
    {
        var label = new GameObject(objectName);
        label.transform.position = position;
        var mesh = label.AddComponent<TextMesh>();
        mesh.text = text;
        mesh.characterSize = 0.08f;
        mesh.fontSize = 32;
        mesh.anchor = TextAnchor.MiddleCenter;
        mesh.alignment = TextAlignment.Center;
        mesh.color = Color.white;
    }

    private static void SetSerializedFloat(Object target, string propertyName, float value)
    {
        var serializedObject = new SerializedObject(target);
        var property = serializedObject.FindProperty(propertyName);
        if (property == null)
        {
            throw new System.MissingFieldException(target.GetType().Name, propertyName);
        }

        property.floatValue = value;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();
    }
}
