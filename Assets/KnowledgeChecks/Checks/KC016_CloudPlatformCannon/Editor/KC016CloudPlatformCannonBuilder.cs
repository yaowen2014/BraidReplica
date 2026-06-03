using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class KC016CloudPlatformCannonBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC016_CloudPlatformCannon";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string ScenePath = SceneDirectory + "/KC016_CloudPlatformCannon.unity";
    private const string CommonDevicePrefabDirectory = "Assets/Common/Prefabs/Devices";
    private const string CommonEnvironmentPrefabDirectory = "Assets/Common/Prefabs/Environment";
    private const string CloudPlatformPrefabPath = CommonEnvironmentPrefabDirectory + "/CloudPlatform.prefab";
    private const string CloudPlatformCannonPrefabPath = CommonDevicePrefabDirectory + "/CloudPlatformCannon.prefab";
    private const string CannonPrefabPath = "Assets/Common/Prefabs/Devices/Cannon.prefab";
    private const string OneWayPlatformPrefabPath = "Assets/Common/Prefabs/Environment/OneWayPlatform.prefab";
    private const string SolidObstaclePrefabPath = "Assets/Common/Prefabs/Environment/SolidObstacle.prefab";
    private const string PlayerPrefabPath = "Assets/Common/Prefabs/Characters/Player.prefab";
    private const string EnemyPrefabPath = "Assets/Common/Prefabs/Characters/Enemy.prefab";
    private const string TimeRewindManagerPrefabPath = "Assets/Common/Prefabs/Systems/TimeRewindManager.prefab";

    [MenuItem("Tools/KC016/Build Or Rebuild Cloud Platform Cannon Assets")]
    public static void BuildOrRebuild()
    {
        EnsureDirectories();
        var cloudPlatformPrefab = BuildOrRebuildCloudPlatformPrefab();
        var cloudPlatformCannonPrefab = BuildOrRebuildCloudPlatformCannonPrefab(cloudPlatformPrefab);
        BuildOrRebuildValidationScene(cloudPlatformCannonPrefab);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }

    private static void EnsureDirectories()
    {
        Directory.CreateDirectory(SceneDirectory);
        Directory.CreateDirectory(CommonDevicePrefabDirectory);
        Directory.CreateDirectory(CommonEnvironmentPrefabDirectory);
    }

    private static GameObject BuildOrRebuildCloudPlatformPrefab()
    {
        var root = new GameObject("CloudPlatform");
        root.transform.localScale = new Vector3(1f, 0.4f, 1f);

        var visual = new GameObject("Visual");
        visual.transform.SetParent(root.transform, false);
        var spriteRenderer = visual.AddComponent<SpriteRenderer>();
        spriteRenderer.sprite = LoadReferenceSprite();
        spriteRenderer.color = new Color(0.9f, 0.96f, 1f, 1f);
        spriteRenderer.drawMode = SpriteDrawMode.Tiled;
        spriteRenderer.size = new Vector2(1f, 1f);

        var rigidbody = root.AddComponent<Rigidbody2D>();
        rigidbody.bodyType = RigidbodyType2D.Kinematic;
        rigidbody.gravityScale = 0f;
        rigidbody.interpolation = RigidbodyInterpolation2D.Interpolate;
        rigidbody.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        rigidbody.constraints = RigidbodyConstraints2D.FreezeRotation;

        root.AddComponent<PlatformEffector2D>();
        var edgeCollider = root.AddComponent<EdgeCollider2D>();
        edgeCollider.usedByEffector = true;
        edgeCollider.points = new[]
        {
            new Vector2(-0.5f, 0.5f),
            new Vector2(0.5f, 0.5f)
        };

        var platform = root.AddComponent<CloudPlatform>();
        ConfigureCloudPlatform(platform, spriteRenderer);

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, CloudPlatformPrefabPath);
        Object.DestroyImmediate(root);
        return prefab;
    }

    private static GameObject BuildOrRebuildCloudPlatformCannonPrefab(GameObject cloudPlatformPrefab)
    {
        var sourceCannonPrefab = LoadPrefab(CannonPrefabPath);
        var root = (GameObject)PrefabUtility.InstantiatePrefab(sourceCannonPrefab);
        root.name = "CloudPlatformCannon";

        var enemySpawner = root.GetComponent<CannonSpawner>();
        if (enemySpawner != null)
        {
            Object.DestroyImmediate(enemySpawner);
        }

        var cloudSpawner = root.AddComponent<CloudPlatformCannonSpawner>();
        var serializedObject = new SerializedObject(cloudSpawner);
        serializedObject.FindProperty("cloudPlatformPrefab").objectReferenceValue = cloudPlatformPrefab.GetComponent<CloudPlatform>();
        serializedObject.FindProperty("spawnInterval").floatValue = 2f;
        serializedObject.FindProperty("muzzleTransform").objectReferenceValue = root.transform.Find("Barrel/Muzzle");
        serializedObject.FindProperty("defaultMoveDirection").vector2Value = Vector2.right;
        serializedObject.FindProperty("defaultMoveSpeed").floatValue = 3f;
        serializedObject.FindProperty("defaultLifetime").floatValue = 5f;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, CloudPlatformCannonPrefabPath);
        Object.DestroyImmediate(root);
        return prefab;
    }

    private static void BuildOrRebuildValidationScene(GameObject cloudPlatformCannonPrefab)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC016_CloudPlatformCannon";

        CreateMainCamera();
        PrefabUtility.InstantiatePrefab(LoadPrefab(TimeRewindManagerPrefabPath));

        var player = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(PlayerPrefabPath));
        player.name = "Player";
        player.transform.position = new Vector3(-8f, -1.55f, 0f);

        var enemy = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(EnemyPrefabPath));
        enemy.name = "Enemy_On_Path";
        enemy.transform.position = new Vector3(-1f, 0.6f, 0f);

        CreateGround("Ground_Left", new Vector3(-5.5f, -3f, 0f), new Vector3(9f, 1f, 1f));
        CreateGround("Ground_Right", new Vector3(5.5f, -3f, 0f), new Vector3(9f, 1f, 1f));
        CreateGround("Ceiling_Block", new Vector3(0f, 2.8f, 0f), new Vector3(2f, 1f, 1f));
        CreateGround("Wall_Block", new Vector3(1.25f, -0.75f, 0f), new Vector3(1f, 3.5f, 1f));

        var cannonRight = (GameObject)PrefabUtility.InstantiatePrefab(cloudPlatformCannonPrefab);
        cannonRight.name = "CloudCannon_Right";
        cannonRight.transform.position = new Vector3(-6f, -1.75f, 0f);
        ConfigureCannonInstance(cannonRight, Vector2.right, 2f, 3f, 5f, false);

        var cannonLeft = (GameObject)PrefabUtility.InstantiatePrefab(cloudPlatformCannonPrefab);
        cannonLeft.name = "CloudCannon_Left";
        cannonLeft.transform.position = new Vector3(6f, -1.75f, 0f);
        cannonLeft.transform.localScale = new Vector3(-1f, 1f, 1f);
        ConfigureCannonInstance(cannonLeft, Vector2.left, 2.6f, 2.5f, 4.5f, true);

        EditorSceneManager.SaveScene(scene, ScenePath);
    }

    private static void ConfigureCloudPlatform(CloudPlatform platform, SpriteRenderer spriteRenderer)
    {
        var serializedObject = new SerializedObject(platform);
        serializedObject.FindProperty("initialMoveDirection").vector2Value = Vector2.right;
        serializedObject.FindProperty("initialVisibleLength").floatValue = 1f;
        serializedObject.FindProperty("fullVisibleLength").floatValue = 3f;
        serializedObject.FindProperty("generationDurationSeconds").floatValue = 0.45f;
        serializedObject.FindProperty("moveSpeed").floatValue = 3f;
        serializedObject.FindProperty("lifetimeSeconds").floatValue = 5f;
        serializedObject.FindProperty("destroyOnSolidObstacle").boolValue = true;
        serializedObject.FindProperty("destroyOutOfBounds").boolValue = true;
        serializedObject.FindProperty("boundsMinX").floatValue = -14f;
        serializedObject.FindProperty("boundsMaxX").floatValue = 14f;
        serializedObject.FindProperty("obstacleCheckDistance").floatValue = 0.08f;
        serializedObject.FindProperty("spriteRenderer").objectReferenceValue = spriteRenderer;
        serializedObject.FindProperty("edgeCollider").objectReferenceValue = platform.GetComponent<EdgeCollider2D>();
        serializedObject.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void ConfigureCannonInstance(
        GameObject cannon,
        Vector2 moveDirection,
        float spawnInterval,
        float moveSpeed,
        float lifetime,
        bool mirrorBarrel)
    {
        var spawner = cannon.GetComponent<CloudPlatformCannonSpawner>();
        var serializedObject = new SerializedObject(spawner);
        serializedObject.FindProperty("spawnInterval").floatValue = spawnInterval;
        serializedObject.FindProperty("defaultMoveDirection").vector2Value = moveDirection;
        serializedObject.FindProperty("defaultMoveSpeed").floatValue = moveSpeed;
        serializedObject.FindProperty("defaultLifetime").floatValue = lifetime;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();

        var barrel = cannon.transform.Find("Barrel");
        var muzzle = cannon.transform.Find("Barrel/Muzzle");
        if (barrel == null || muzzle == null)
        {
            return;
        }

        if (mirrorBarrel)
        {
            barrel.localRotation = Quaternion.Euler(0f, 0f, 180f);
        }
        else
        {
            barrel.localRotation = Quaternion.identity;
        }
    }

    private static void CreateGround(string name, Vector3 position, Vector3 scale)
    {
        var ground = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(SolidObstaclePrefabPath));
        ground.name = name;
        ground.transform.position = position;
        ground.transform.localScale = scale;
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
        cameraObject.transform.position = new Vector3(0f, -0.2f, -10f);

        var camera = cameraObject.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 5f;
        camera.backgroundColor = new Color(0.12f, 0.12f, 0.16f, 1f);

        cameraObject.AddComponent<AudioListener>();
    }
}
