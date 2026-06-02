using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class KC014HazardousSurfaceBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC014_HazardousSurfaceDeath";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string ScenePath = SceneDirectory + "/KC014_HazardousSurfaceDeath.unity";
    private const string PrefabDirectory = "Assets/Common/Prefabs/Environment";
    private const string PrefabPath = PrefabDirectory + "/DeadlySurface.prefab";
    private const string PlayerPrefabPath = "Assets/Common/Prefabs/Characters/Player.prefab";
    private const string EnemyPrefabPath = "Assets/Common/Prefabs/Characters/Enemy.prefab";
    private const string SolidObstaclePrefabPath = "Assets/Common/Prefabs/Environment/SolidObstacle.prefab";
    private const string OneWayPlatformPrefabPath = "Assets/Common/Prefabs/Environment/OneWayPlatform.prefab";
    private const string TimeRewindManagerPrefabPath = "Assets/Common/Prefabs/Systems/TimeRewindManager.prefab";

    [MenuItem("Tools/KC014/Build Or Rebuild Hazardous Surface Assets")]
    public static void BuildOrRebuild()
    {
        EnsureDirectories();
        var deadlySurfacePrefab = BuildOrRebuildDeadlySurfacePrefab();
        BuildOrRebuildValidationScene(deadlySurfacePrefab);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }

    private static void EnsureDirectories()
    {
        Directory.CreateDirectory(SceneDirectory);
        Directory.CreateDirectory(PrefabDirectory);
    }

    private static GameObject BuildOrRebuildDeadlySurfacePrefab()
    {
        var root = new GameObject("DeadlySurface");
        var rigidbody = root.AddComponent<Rigidbody2D>();
        rigidbody.bodyType = RigidbodyType2D.Kinematic;
        rigidbody.gravityScale = 0f;

        var surfaceCollider = root.AddComponent<BoxCollider2D>();
        surfaceCollider.size = new Vector2(1f, 0.35f);
        surfaceCollider.offset = new Vector2(0f, -0.1f);

        root.AddComponent<DeadlySurface>();

        var visual = new GameObject("Visual");
        visual.transform.SetParent(root.transform, false);
        visual.transform.localScale = new Vector3(2.5f, 0.55f, 1f);
        var visualRenderer = visual.AddComponent<SpriteRenderer>();
        visualRenderer.sprite = LoadReferenceSprite();
        visualRenderer.color = new Color(0.88f, 0.18f, 0.18f, 1f);

        var killZone = new GameObject("KillZone");
        killZone.transform.SetParent(root.transform, false);
        killZone.transform.localPosition = new Vector3(0f, 0.05f, 0f);
        var killZoneCollider = killZone.AddComponent<BoxCollider2D>();
        killZoneCollider.isTrigger = true;
        killZoneCollider.size = new Vector2(1f, 0.5f);

        root.SendMessage("Reset", SendMessageOptions.DontRequireReceiver);

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        Object.DestroyImmediate(root);
        return prefab;
    }

    private static void BuildOrRebuildValidationScene(GameObject deadlySurfacePrefab)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC014_HazardousSurfaceDeath";

        CreateMainCamera();

        PrefabUtility.InstantiatePrefab(LoadPrefab(TimeRewindManagerPrefabPath));

        var player = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(PlayerPrefabPath));
        player.name = "Player";
        player.transform.position = new Vector3(-6.5f, -2f, 0f);

        var enemy = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(EnemyPrefabPath));
        enemy.name = "Enemy";
        enemy.transform.position = new Vector3(2.7f, -1.55f, 0f);

        var leftGround = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(SolidObstaclePrefabPath));
        leftGround.name = "Ground_Left";
        leftGround.transform.position = new Vector3(-4.25f, -3f, 0f);
        leftGround.transform.localScale = new Vector3(7f, 1f, 1f);

        var rightGround = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(SolidObstaclePrefabPath));
        rightGround.name = "Ground_Right";
        rightGround.transform.position = new Vector3(4.25f, -3f, 0f);
        rightGround.transform.localScale = new Vector3(7f, 1f, 1f);

        var deadlySurface = (GameObject)PrefabUtility.InstantiatePrefab(deadlySurfacePrefab);
        deadlySurface.name = "DeadlySurface";
        deadlySurface.transform.position = new Vector3(0f, -2.45f, 0f);
        deadlySurface.transform.localScale = new Vector3(2.2f, 1f, 1f);

        var oneWayPlatform = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(OneWayPlatformPrefabPath));
        oneWayPlatform.name = "OneWayPlatform_Control";
        oneWayPlatform.transform.position = new Vector3(-2f, -0.8f, 0f);
        oneWayPlatform.transform.localScale = new Vector3(3f, 0.4f, 1f);

        EditorSceneManager.SaveScene(scene, ScenePath);
    }

    private static Sprite LoadReferenceSprite()
    {
        var oneWayPlatform = LoadPrefab(OneWayPlatformPrefabPath);
        var spriteRenderer = oneWayPlatform.GetComponent<SpriteRenderer>();
        if (spriteRenderer != null && spriteRenderer.sprite != null)
        {
            return spriteRenderer.sprite;
        }

        var solidObstacle = LoadPrefab(SolidObstaclePrefabPath);
        spriteRenderer = solidObstacle.GetComponent<SpriteRenderer>();
        return spriteRenderer != null ? spriteRenderer.sprite : null;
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

    private static void CreateMainCamera()
    {
        var cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        cameraObject.transform.position = new Vector3(0f, 0f, -10f);

        var camera = cameraObject.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 4f;
        camera.backgroundColor = new Color(0.12f, 0.12f, 0.15f, 1f);

        cameraObject.AddComponent<AudioListener>();
    }
}
