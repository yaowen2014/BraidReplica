using System.Linq;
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
    private const string DeviceSpritePath = "Assets/Images/Environment/DeviceSprite.png";
    private const string LeverBaseSpriteName = "LeverBase_Variant01";
    private const string LeverHandleSpriteName = "LeverHandle";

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
        serializedObject.FindProperty("movementAxis").enumValueIndex = (int)SolidMovingPlatform.MovementAxis.Horizontal;
        serializedObject.FindProperty("defaultHorizontalDirection").enumValueIndex = 1;
        serializedObject.FindProperty("defaultVerticalDirection").enumValueIndex = 1;
        serializedObject.FindProperty("moveSpeed").floatValue = 2.5f;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, PlatformPrefabPath);
        Object.DestroyImmediate(root);
        return prefab;
    }

    private static GameObject BuildOrRebuildLeverPrefab(GameObject platformPrefab)
    {
        var root = new GameObject("LeverSwitch");

        var visual = new GameObject("Visual");
        visual.transform.SetParent(root.transform, false);

        var baseRenderer = visual.AddComponent<SpriteRenderer>();
        baseRenderer.sprite = LoadLeverBaseSprite();
        baseRenderer.color = Color.white;
        baseRenderer.sortingOrder = 1;

        var handlePivot = new GameObject("HandlePivot");
        handlePivot.transform.SetParent(visual.transform, false);
        handlePivot.transform.localPosition = new Vector3(0.04f, -0.05f, 0f);

        var handle = new GameObject("Handle");
        handle.transform.SetParent(handlePivot.transform, false);
        handle.transform.localPosition = new Vector3(0f, 0.36f, 0f);

        var handleRenderer = handle.AddComponent<SpriteRenderer>();
        handleRenderer.sprite = LoadLeverHandleSprite();
        handleRenderer.color = Color.white;
        handleRenderer.sortingOrder = 0;

        var collider = root.AddComponent<BoxCollider2D>();
        collider.isTrigger = true;
        collider.size = new Vector2(0.8f, 0.8f);

        var lever = root.AddComponent<LeverSwitch2D>();
        var serializedObject = new SerializedObject(lever);
        serializedObject.FindProperty("defaultDirection").enumValueIndex = 0;
        serializedObject.FindProperty("boundPlatform").objectReferenceValue = platformPrefab.GetComponent<SolidMovingPlatform>();
        serializedObject.FindProperty("spriteRenderer").objectReferenceValue = handleRenderer;
        serializedObject.FindProperty("handlePivot").objectReferenceValue = handlePivot.transform;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, LeverPrefabPath);
        Object.DestroyImmediate(root);
        return prefab;
    }

    private static void BuildOrRebuildValidationScene(GameObject platformPrefab, GameObject leverPrefab)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC018_SolidMovingPlatformLever";

        CreateMainCamera(-18f, 18f);
        PrefabUtility.InstantiatePrefab(LoadPrefab(TimeRewindManagerPrefabPath));

        var player = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(PlayerPrefabPath));
        player.name = "Player";
        player.transform.position = new Vector3(-13.5f, -1.45f, 0f);
        ConfigureCameraTarget(player);

        CreateGround("Ground_Main", new Vector3(0f, -3f, 0f), new Vector3(36f, 1f, 1f));
        CreateGround("Platform_Entry_Left", new Vector3(-11.5f, -1.7f, 0f), new Vector3(3f, 0.75f, 1f));
        CreateGround("Platform_Entry_Right", new Vector3(-1.5f, -1.7f, 0f), new Vector3(3f, 0.75f, 1f));
        CreateGround("Vertical_Lever_Stand", new Vector3(10.5f, -1.7f, 0f), new Vector3(3f, 0.75f, 1f));
        CreateGround("Horizontal_Stop_Left", new Vector3(-12f, -0.9f, 0f), new Vector3(1f, 2.2f, 1f));
        CreateGround("Horizontal_Stop_Right", new Vector3(-1f, -0.9f, 0f), new Vector3(1f, 2.2f, 1f));
        CreateGround("Vertical_Stop_Bottom", new Vector3(6f, -2.6f, 0f), new Vector3(4f, 0.8f, 1f));
        CreateGround("Vertical_Stop_Top", new Vector3(6f, 3.1f, 0f), new Vector3(4f, 0.8f, 1f));

        var horizontalPlatform = (GameObject)PrefabUtility.InstantiatePrefab(platformPrefab);
        horizontalPlatform.name = "SolidMovingPlatform_Horizontal";
        horizontalPlatform.transform.position = new Vector3(-7f, -0.8f, 0f);
        ConfigurePlatform(
            horizontalPlatform.GetComponent<SolidMovingPlatform>(),
            SolidMovingPlatform.MovementAxis.Horizontal,
            SolidMovingPlatform.HorizontalDirection.Right,
            SolidMovingPlatform.VerticalDirection.Up,
            2.75f);

        var horizontalLever = (GameObject)PrefabUtility.InstantiatePrefab(leverPrefab);
        horizontalLever.name = "Lever_Horizontal";
        horizontalLever.transform.position = new Vector3(-13.2f, -1.55f, 0f);
        ConfigureLever(horizontalLever.GetComponent<LeverSwitch2D>(), horizontalPlatform.GetComponent<SolidMovingPlatform>());

        var enemy = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(EnemyPrefabPath));
        enemy.name = "Enemy_On_Platform";
        enemy.transform.position = new Vector3(-7f, 0.2f, 0f);
        ConfigureEnemy(enemy.GetComponent<EnemyPatrol>());

        var verticalPlatform = (GameObject)PrefabUtility.InstantiatePrefab(platformPrefab);
        verticalPlatform.name = "SolidMovingPlatform_Vertical";
        verticalPlatform.transform.position = new Vector3(6f, -0.6f, 0f);
        ConfigurePlatform(
            verticalPlatform.GetComponent<SolidMovingPlatform>(),
            SolidMovingPlatform.MovementAxis.Vertical,
            SolidMovingPlatform.HorizontalDirection.Right,
            SolidMovingPlatform.VerticalDirection.Up,
            2.4f);

        var verticalLever = (GameObject)PrefabUtility.InstantiatePrefab(leverPrefab);
        verticalLever.name = "Lever_Vertical";
        verticalLever.transform.position = new Vector3(10.4f, -1.55f, 0f);
        ConfigureLever(verticalLever.GetComponent<LeverSwitch2D>(), verticalPlatform.GetComponent<SolidMovingPlatform>());

        CreateDynamicBlock("PushBlock_Horizontal", new Vector3(-5.5f, -1.85f, 0f));
        CreateDynamicBlock("PushBlock_Vertical", new Vector3(8.2f, -1.85f, 0f));

        EditorSceneManager.SaveScene(scene, ScenePath);
    }

    private static void ConfigurePlatform(
        SolidMovingPlatform platform,
        SolidMovingPlatform.MovementAxis movementAxis,
        SolidMovingPlatform.HorizontalDirection horizontalDirection,
        SolidMovingPlatform.VerticalDirection verticalDirection,
        float moveSpeed)
    {
        var serializedObject = new SerializedObject(platform);
        serializedObject.FindProperty("movementAxis").enumValueIndex = (int)movementAxis;
        serializedObject.FindProperty("defaultHorizontalDirection").enumValueIndex =
            horizontalDirection == SolidMovingPlatform.HorizontalDirection.Left ? 0 : 1;
        serializedObject.FindProperty("defaultVerticalDirection").enumValueIndex =
            verticalDirection == SolidMovingPlatform.VerticalDirection.Down ? 0 : 1;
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
        var moveSpeedProperty = serializedObject.FindProperty("moveSpeed");
        if (moveSpeedProperty != null)
        {
            moveSpeedProperty.floatValue = 0f;
        }

        var wrapAtBoundaryProperty = serializedObject.FindProperty("wrapAtBoundary");
        if (wrapAtBoundaryProperty != null)
        {
            wrapAtBoundaryProperty.boolValue = false;
        }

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

    private static Sprite LoadLeverBaseSprite()
    {
        return LoadNamedSprite(DeviceSpritePath, LeverBaseSpriteName);
    }

    private static Sprite LoadLeverHandleSprite()
    {
        return LoadNamedSprite(DeviceSpritePath, LeverHandleSpriteName);
    }

    private static Sprite LoadNamedSprite(string path, string spriteName)
    {
        return AssetDatabase.LoadAllAssetRepresentationsAtPath(path)
            .OfType<Sprite>()
            .FirstOrDefault(sprite => sprite.name == spriteName);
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
}
