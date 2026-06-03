using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class KC018SolidMovingPlatformLeverBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC018_SolidMovingPlatformLever";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string ScenePath = SceneDirectory + "/KC018_SolidMovingPlatformLever.unity";
    private const string CommonDevicePrefabDirectory = "Assets/Common/Prefabs/Devices";
    private const string CommonEnvironmentPrefabDirectory = "Assets/Common/Prefabs/Environment";
    private const string PlatformPrefabPath = CommonEnvironmentPrefabDirectory + "/SolidMovingPlatform.prefab";
    private const string LeverPrefabPath = CommonDevicePrefabDirectory + "/LeverSwitch.prefab";
    private const string NoFrictionPhysicsMaterialPath = "Assets/Common/PhysicsMaterials/NoFriction.physicsMaterial2D";
    private const string SolidObstaclePrefabPath = "Assets/Common/Prefabs/Environment/SolidObstacle.prefab";
    private const string OneWayPlatformPrefabPath = "Assets/Common/Prefabs/Environment/OneWayPlatform.prefab";
    private const string PlayerPrefabPath = "Assets/Common/Prefabs/Characters/Player.prefab";
    private const string EnemyPrefabPath = "Assets/Common/Prefabs/Characters/Enemy.prefab";
    private const string TimeRewindManagerPrefabPath = "Assets/Common/Prefabs/Systems/TimeRewindManager.prefab";

    [MenuItem("Tools/KC018/Build Or Rebuild Solid Moving Platform Lever Assets")]
    public static void BuildOrRebuild()
    {
        EnsureDirectories();
        var platformPrefab = BuildOrRebuildPlatformPrefab();
        var leverPrefab = BuildOrRebuildLeverPrefab(platformPrefab);
        BuildOrRebuildValidationScene(platformPrefab, leverPrefab);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }

    private static void EnsureDirectories()
    {
        Directory.CreateDirectory(SceneDirectory);
        Directory.CreateDirectory(CommonDevicePrefabDirectory);
        Directory.CreateDirectory(CommonEnvironmentPrefabDirectory);
    }

    private static GameObject BuildOrRebuildPlatformPrefab()
    {
        var root = new GameObject("SolidMovingPlatform");

        var spriteRenderer = root.AddComponent<SpriteRenderer>();
        spriteRenderer.sprite = LoadReferenceSprite();
        spriteRenderer.color = new Color(0.48f, 0.55f, 0.68f, 1f);
        root.transform.localScale = new Vector3(3f, 0.75f, 1f);

        var rigidbody = root.AddComponent<Rigidbody2D>();
        rigidbody.bodyType = RigidbodyType2D.Kinematic;
        rigidbody.gravityScale = 0f;
        rigidbody.interpolation = RigidbodyInterpolation2D.Interpolate;
        rigidbody.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        rigidbody.constraints = RigidbodyConstraints2D.FreezeRotation;
        rigidbody.useFullKinematicContacts = true;

        var collider = root.AddComponent<BoxCollider2D>();
        collider.size = new Vector2(1f, 1f);
        var noFrictionMaterial = LoadPhysicsMaterial(NoFrictionPhysicsMaterialPath);
        collider.sharedMaterial = noFrictionMaterial;
        var colliderSerializedObject = new SerializedObject(collider);
        colliderSerializedObject.FindProperty("m_Material").objectReferenceValue = noFrictionMaterial;
        colliderSerializedObject.ApplyModifiedPropertiesWithoutUndo();

        root.AddComponent<SolidObstacleMarker>();
        var platform = root.AddComponent<SolidMovingPlatform>();
        var serializedObject = new SerializedObject(platform);
        serializedObject.FindProperty("leftEndpointX").floatValue = -4f;
        serializedObject.FindProperty("rightEndpointX").floatValue = 4f;
        serializedObject.FindProperty("moveSpeed").floatValue = 2.5f;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, PlatformPrefabPath);
        Object.DestroyImmediate(root);
        return prefab;
    }

    private static GameObject BuildOrRebuildLeverPrefab(GameObject platformPrefab)
    {
        var root = new GameObject("LeverSwitch");

        var spriteRenderer = root.AddComponent<SpriteRenderer>();
        spriteRenderer.sprite = LoadReferenceSprite();
        spriteRenderer.color = new Color(0.86f, 0.74f, 0.22f, 1f);
        root.transform.localScale = new Vector3(0.45f, 1.35f, 1f);

        var collider = root.AddComponent<BoxCollider2D>();
        collider.isTrigger = true;
        collider.size = new Vector2(1.5f, 1.5f);

        var lever = root.AddComponent<LeverSwitch2D>();
        var serializedObject = new SerializedObject(lever);
        serializedObject.FindProperty("defaultDirection").enumValueIndex = 0;
        serializedObject.FindProperty("boundPlatform").objectReferenceValue = platformPrefab.GetComponent<SolidMovingPlatform>();
        serializedObject.FindProperty("spriteRenderer").objectReferenceValue = spriteRenderer;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, LeverPrefabPath);
        Object.DestroyImmediate(root);
        return prefab;
    }

    private static void BuildOrRebuildValidationScene(GameObject platformPrefab, GameObject leverPrefab)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC018_SolidMovingPlatformLever";

        CreateMainCamera();
        PrefabUtility.InstantiatePrefab(LoadPrefab(TimeRewindManagerPrefabPath));

        var player = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(PlayerPrefabPath));
        player.name = "Player";
        player.transform.position = new Vector3(-8.5f, -1.45f, 0f);
        ConfigureCameraTarget(player);

        CreateGround("Ground_Main", new Vector3(0f, -3f, 0f), new Vector3(24f, 1f, 1f));
        CreateGround("Left_Stop", new Vector3(-5f, -0.9f, 0f), new Vector3(1f, 2.2f, 1f));
        CreateGround("Right_Stop", new Vector3(5f, -0.9f, 0f), new Vector3(1f, 2.2f, 1f));

        var platform = (GameObject)PrefabUtility.InstantiatePrefab(platformPrefab);
        platform.name = "SolidMovingPlatform_Main";
        platform.transform.position = new Vector3(-3.5f, -0.8f, 0f);
        ConfigurePlatform(platform.GetComponent<SolidMovingPlatform>(), -3.5f, 3.5f, 2.75f);

        var lever = (GameObject)PrefabUtility.InstantiatePrefab(leverPrefab);
        lever.name = "Lever_Main";
        lever.transform.position = new Vector3(-7.2f, -1.55f, 0f);
        ConfigureLever(lever.GetComponent<LeverSwitch2D>(), platform.GetComponent<SolidMovingPlatform>());

        var enemy = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(EnemyPrefabPath));
        enemy.name = "Enemy_On_Platform";
        enemy.transform.position = new Vector3(-3.5f, 0.2f, 0f);
        ConfigureEnemy(enemy.GetComponent<EnemyPatrol>());

        CreateDynamicBlock("PushBlock", new Vector3(-2f, -1.85f, 0f));

        EditorSceneManager.SaveScene(scene, ScenePath);
    }

    private static void ConfigurePlatform(SolidMovingPlatform platform, float leftEndpointX, float rightEndpointX, float moveSpeed)
    {
        var serializedObject = new SerializedObject(platform);
        serializedObject.FindProperty("leftEndpointX").floatValue = leftEndpointX;
        serializedObject.FindProperty("rightEndpointX").floatValue = rightEndpointX;
        serializedObject.FindProperty("moveSpeed").floatValue = moveSpeed;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void ConfigureLever(LeverSwitch2D lever, SolidMovingPlatform platform)
    {
        var serializedObject = new SerializedObject(lever);
        serializedObject.FindProperty("defaultDirection").enumValueIndex = 0;
        serializedObject.FindProperty("boundPlatform").objectReferenceValue = platform;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void ConfigureEnemy(EnemyPatrol enemy)
    {
        if (enemy == null)
        {
            return;
        }

        var serializedObject = new SerializedObject(enemy);
        serializedObject.FindProperty("moveSpeed").floatValue = 0f;
        serializedObject.FindProperty("wrapAtBoundary").boolValue = false;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void CreateDynamicBlock(string name, Vector3 position)
    {
        var block = new GameObject(name);
        block.transform.position = position;
        block.transform.localScale = new Vector3(0.85f, 0.85f, 1f);

        var renderer = block.AddComponent<SpriteRenderer>();
        renderer.sprite = LoadReferenceSprite();
        renderer.color = new Color(0.78f, 0.46f, 0.22f, 1f);

        var body = block.AddComponent<Rigidbody2D>();
        body.gravityScale = 3f;
        body.interpolation = RigidbodyInterpolation2D.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        body.constraints = RigidbodyConstraints2D.FreezeRotation;

        block.AddComponent<BoxCollider2D>();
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

    private static PhysicsMaterial2D LoadPhysicsMaterial(string path)
    {
        var physicsMaterial = AssetDatabase.LoadAssetAtPath<PhysicsMaterial2D>(path);
        if (physicsMaterial == null)
        {
            throw new FileNotFoundException($"Missing physics material at path: {path}");
        }

        return physicsMaterial;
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
        var follow = cameraObject.AddComponent<CameraFollowPlayer2D>();
        var serializedObject = new SerializedObject(follow);
        serializedObject.FindProperty("leftBoundaryX").floatValue = -12f;
        serializedObject.FindProperty("rightBoundaryX").floatValue = 12f;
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
}
