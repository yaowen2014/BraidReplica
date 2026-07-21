using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class KC029CannonProjectileHazardBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC029_CannonProjectileHazard";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string ScenePath = SceneDirectory + "/KC029_CannonProjectileHazard.unity";
    private const string CommonDevicePrefabDirectory = "Assets/Common/Prefabs/Devices";
    private const string CommonProjectilePrefabDirectory = "Assets/Common/Prefabs/Projectiles";
    private const string ProjectilePrefabPath = CommonProjectilePrefabDirectory + "/CannonProjectile.prefab";
    private const string ProjectileCannonPrefabPath = CommonDevicePrefabDirectory + "/ProjectileCannon.prefab";
    private const string SourceCannonPrefabPath = "Assets/Common/Prefabs/Devices/Cannon.prefab";
    private const string ProjectileSpritePath = "Assets/Images/Projectiles/CannonProjectile_RedCircle.png";
    private const string SolidObstaclePrefabPath = "Assets/Common/Prefabs/Environment/SolidObstacle.prefab";
    private const string PlayerPrefabPath = "Assets/Common/Prefabs/Characters/Player.prefab";
    private const string EnemyPrefabPath = "Assets/Common/Prefabs/Characters/Enemy.prefab";
    private const string TimeRewindManagerPrefabPath = "Assets/Common/Prefabs/Systems/TimeRewindManager.prefab";

    [MenuItem("Tools/KC029/Build Or Rebuild Cannon Projectile Hazard Assets")]
    public static void BuildOrRebuild()
    {
        EnsureDirectories();
        var smokeEffectPrefab = ProjectileCannonSmokeAssetUtility.BuildOrRebuildSmokeEffectPrefab();
        var projectilePrefab = BuildOrRebuildProjectilePrefab();
        var projectileCannonPrefab = BuildOrRebuildProjectileCannonPrefab(projectilePrefab, smokeEffectPrefab);
        BuildOrRebuildValidationScene(projectileCannonPrefab);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }

    private static void EnsureDirectories()
    {
        Directory.CreateDirectory(SceneDirectory);
        Directory.CreateDirectory(CommonDevicePrefabDirectory);
        Directory.CreateDirectory(CommonProjectilePrefabDirectory);
    }

    private static GameObject BuildOrRebuildProjectilePrefab()
    {
        var root = new GameObject("CannonProjectile");
        root.transform.localScale = new Vector3(0.35f, 0.35f, 1f);

        var spriteRenderer = root.AddComponent<SpriteRenderer>();
        spriteRenderer.sprite = LoadProjectileSprite();
        spriteRenderer.color = Color.white;
        spriteRenderer.sortingOrder = 2;

        var rigidbody = root.AddComponent<Rigidbody2D>();
        rigidbody.bodyType = RigidbodyType2D.Kinematic;
        rigidbody.gravityScale = 0f;
        rigidbody.interpolation = RigidbodyInterpolation2D.Interpolate;
        rigidbody.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        rigidbody.constraints = RigidbodyConstraints2D.FreezeRotation;

        var circleCollider = root.AddComponent<CircleCollider2D>();
        circleCollider.isTrigger = true;
        circleCollider.radius = 0.5f;

        var projectile = root.AddComponent<CannonProjectile>();
        var serializedObject = new SerializedObject(projectile);
        serializedObject.FindProperty("initialDirection").vector2Value = Vector2.right;
        serializedObject.FindProperty("moveSpeed").floatValue = 8f;
        serializedObject.FindProperty("spriteRenderer").objectReferenceValue = spriteRenderer;
        serializedObject.FindProperty("bodyCollider").objectReferenceValue = circleCollider;
        serializedObject.FindProperty("body").objectReferenceValue = rigidbody;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, ProjectilePrefabPath);
        Object.DestroyImmediate(root);
        return prefab;
    }

    private static GameObject BuildOrRebuildProjectileCannonPrefab(GameObject projectilePrefab, CannonMuzzleSmokeEffect smokeEffectPrefab)
    {
        var sourceCannonPrefab = LoadPrefab(SourceCannonPrefabPath);
        var root = (GameObject)PrefabUtility.InstantiatePrefab(sourceCannonPrefab);
        root.name = "ProjectileCannon";

        RemoveIfPresent<CannonSpawner>(root);
        RemoveIfPresent<CloudPlatformCannonSpawner>(root);

        var spawner = root.AddComponent<ProjectileCannonSpawner>();
        var serializedObject = new SerializedObject(spawner);
        serializedObject.FindProperty("projectilePrefab").objectReferenceValue = projectilePrefab.GetComponent<CannonProjectile>();
        serializedObject.FindProperty("spawnInterval").floatValue = 2f;
        serializedObject.FindProperty("windupDuration").floatValue = 0.55f;
        serializedObject.FindProperty("projectileSpeed").floatValue = 8f;
        serializedObject.FindProperty("initialDelay").floatValue = 0.4f;
        serializedObject.FindProperty("loopFire").boolValue = true;
        serializedObject.FindProperty("muzzleTransform").objectReferenceValue = CannonFacingUtility.FindMuzzleTransform(root.transform);
        serializedObject.FindProperty("fuseController").objectReferenceValue = root.GetComponent<CannonFuseController>();
        ProjectileCannonSmokeAssetUtility.ConfigureProjectileCannonSpawner(serializedObject, smokeEffectPrefab);
        serializedObject.ApplyModifiedPropertiesWithoutUndo();

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, ProjectileCannonPrefabPath);
        Object.DestroyImmediate(root);
        return prefab;
    }

    private static void BuildOrRebuildValidationScene(GameObject projectileCannonPrefab)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC029_CannonProjectileHazard";

        CreateMainCamera();
        PrefabUtility.InstantiatePrefab(LoadPrefab(TimeRewindManagerPrefabPath));

        var player = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(PlayerPrefabPath));
        player.name = "Player";
        player.transform.position = new Vector3(-8f, -1.55f, 0f);

        CreateGround("Ground_Main", new Vector3(0f, -3f, 0f), new Vector3(30f, 1f, 1f));
        CreateGround("Enemy_Test_Platform", new Vector3(-3f, -0.2f, 0f), new Vector3(18f, 1f, 1f));
        CreateGround("Enemy_Test_StopWall", new Vector3(5.5f, 1.3f, 0f), new Vector3(1f, 4f, 1f));
        CreateGround("SingleShot_StopWall", new Vector3(8.25f, -1.2f, 0f), new Vector3(1f, 3f, 1f));

        CreateStaticEnemy("Enemy_Line_A", new Vector3(-6f, 0.6f, 0f), EnemyPatrol.HorizontalDirection.Left);
        CreateStaticEnemy("Enemy_Line_B", new Vector3(-3.5f, 0.6f, 0f), EnemyPatrol.HorizontalDirection.Left);
        CreateStaticEnemy("Enemy_Line_C", new Vector3(-1f, 0.6f, 0f), EnemyPatrol.HorizontalDirection.Left);

        var enemyPierceCannon = (GameObject)PrefabUtility.InstantiatePrefab(projectileCannonPrefab);
        enemyPierceCannon.name = "EnemyPierceCannon_Right";
        enemyPierceCannon.transform.position = new Vector3(-11f, 1.05f, 0f);
        ConfigureCannonInstance(enemyPierceCannon, 0.4f, 3f, 0.55f, 8f, true, CannonFacingController.FacingDirection.Right);

        var playerHitCannon = (GameObject)PrefabUtility.InstantiatePrefab(projectileCannonPrefab);
        playerHitCannon.name = "PlayerHitCannon_Right";
        playerHitCannon.transform.position = new Vector3(-12f, -1.75f, 0f);
        ConfigureCannonInstance(playerHitCannon, 0.75f, 4f, 0.55f, 9f, true, CannonFacingController.FacingDirection.Right);

        var duelRightCannon = (GameObject)PrefabUtility.InstantiatePrefab(projectileCannonPrefab);
        duelRightCannon.name = "ProjectileDuelCannon_Right";
        duelRightCannon.transform.position = new Vector3(-5.5f, 3.25f, 0f);
        ConfigureCannonInstance(duelRightCannon, 0.5f, 2.5f, 0.45f, 6f, true, CannonFacingController.FacingDirection.Right);

        var duelLeftCannon = (GameObject)PrefabUtility.InstantiatePrefab(projectileCannonPrefab);
        duelLeftCannon.name = "ProjectileDuelCannon_Left";
        duelLeftCannon.transform.position = new Vector3(5.5f, 3.25f, 0f);
        ConfigureCannonInstance(duelLeftCannon, 0.5f, 2.5f, 0.45f, 6f, true, CannonFacingController.FacingDirection.Left);

        var singleShotCannon = (GameObject)PrefabUtility.InstantiatePrefab(projectileCannonPrefab);
        singleShotCannon.name = "SingleShotCannon_Left";
        singleShotCannon.transform.position = new Vector3(11f, -1.75f, 0f);
        ConfigureCannonInstance(singleShotCannon, 1.2f, 2f, 0.45f, 7f, false, CannonFacingController.FacingDirection.Left);

        EditorSceneManager.SaveScene(scene, ScenePath);
        EnsureSceneInBuildSettings();
    }

    private static void CreateStaticEnemy(string name, Vector3 position, EnemyPatrol.HorizontalDirection facingDirection)
    {
        var enemyObject = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(EnemyPrefabPath));
        enemyObject.name = name;
        enemyObject.transform.position = position;

        var enemy = enemyObject.GetComponent<EnemyPatrol>();
        if (enemy != null)
        {
            enemy.SetFacingDirection(facingDirection == EnemyPatrol.HorizontalDirection.Right ? Vector2.right : Vector2.left);

            var serializedObject = new SerializedObject(enemy);
            serializedObject.FindProperty("moveSpeed").floatValue = 0f;
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    private static void ConfigureCannonInstance(
        GameObject cannon,
        float initialDelay,
        float spawnInterval,
        float windupDuration,
        float projectileSpeed,
        bool loopFire,
        CannonFacingController.FacingDirection facingDirection)
    {
        ConfigureFacing(cannon, facingDirection);

        var spawner = cannon.GetComponent<ProjectileCannonSpawner>();
        var serializedObject = new SerializedObject(spawner);
        serializedObject.FindProperty("initialDelay").floatValue = initialDelay;
        serializedObject.FindProperty("spawnInterval").floatValue = spawnInterval;
        serializedObject.FindProperty("windupDuration").floatValue = windupDuration;
        serializedObject.FindProperty("projectileSpeed").floatValue = projectileSpeed;
        serializedObject.FindProperty("loopFire").boolValue = loopFire;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void ConfigureFacing(GameObject cannon, CannonFacingController.FacingDirection facingDirection)
    {
        var facingController = cannon.GetComponent<CannonFacingController>();
        if (facingController == null)
        {
            return;
        }

        facingController.SetFacingDirection(facingDirection);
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

    private static void CreateGround(string name, Vector3 position, Vector3 scale)
    {
        var ground = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(SolidObstaclePrefabPath));
        ground.name = name;
        ground.transform.position = position;
        ground.transform.localScale = scale;
    }

    private static Sprite LoadProjectileSprite()
    {
        var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(ProjectileSpritePath);
        if (sprite == null)
        {
            throw new FileNotFoundException($"Missing projectile sprite at path: {ProjectileSpritePath}");
        }

        return sprite;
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

    private static void RemoveIfPresent<T>(GameObject root) where T : Component
    {
        var component = root.GetComponent<T>();
        if (component != null)
        {
            Object.DestroyImmediate(component);
        }
    }

    private static void CreateMainCamera()
    {
        var cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        cameraObject.transform.position = new Vector3(0f, 0f, -10f);

        var camera = cameraObject.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 8f;
        camera.backgroundColor = new Color(0.12f, 0.12f, 0.16f, 1f);

        cameraObject.AddComponent<AudioListener>();
    }
}
