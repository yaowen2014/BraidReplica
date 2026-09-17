using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Builds the deterministic starting point for centralized rewind validation.</summary>
public static class KC062TimeRewindAuthoritativeWorldStateBuilder
{
    private const string Root = "Assets/KnowledgeChecks/Checks/KC062_TimeRewindAuthoritativeWorldState";
    private const string ScenePath = Root + "/Scenes/KC062_TimeRewindAuthoritativeWorldState.unity";
    private const string ManagerPrefabPath = "Assets/Common/Prefabs/Systems/TimeRewindManager.prefab";
    private const string CloudPlatformPrefabPath = "Assets/Common/Prefabs/Environment/CloudPlatform_v2.prefab";
    private const string CloudPlatformCannonPrefabPath = "Assets/Common/Prefabs/Devices/CloudPlatformCannon.prefab";
    private const string ProjectileCannonPrefabPath = "Assets/Common/Prefabs/Devices/ProjectileCannon.prefab";
    private const string PlayerPrefabPath = "Assets/Common/Prefabs/Characters/Player.prefab";
    private const string EnemyPrefabPath = "Assets/Common/Prefabs/Characters/PatrolEnemy.prefab";
    private const string AmbushRabbitPrefabPath = "Assets/Common/Prefabs/Characters/AmbushRabbitEnemy.prefab";
    private const string PipePlantPrefabPath = "Assets/Common/Prefabs/Environment/PipePlantEnemy.prefab";
    private const string KeyPrefabPath = "Assets/Common/Prefabs/Interactables/Key.prefab";
    private const string DoorPrefabPath = "Assets/Common/Prefabs/Interactables/Door.prefab";
    private const string ClearDoorPrefabPath = "Assets/Common/Prefabs/Interactables/EnemyClearUnlockDoor.prefab";
    private const string LeverPrefabPath = "Assets/Common/Prefabs/Devices/LeverSwitch.prefab";
    private const string MovingPlatformPrefabPath = "Assets/Common/Prefabs/Environment/SolidMovingPlatform.prefab";
    private const string BackgroundMusicPrefabPath = "Assets/Common/Prefabs/Audio/BackgroundMusic.prefab";

    [MenuItem("Tools/KC062/Build Authoritative World State Scene")]
    public static void Build()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC062_TimeRewindAuthoritativeWorldState";

        CreateCamera();
        var manager = InstantiateRequiredPrefab(ManagerPrefabPath, "TimeRewindManager", Vector3.zero);
        manager.AddComponent<KC062GlobalFrameDiagnostics>();
        // KC062 drives its own finite rewind probe. A player death during setup
        // must not pause fixed-frame capture before the diagnostic runs.
        var deathFreezeController = manager.GetComponent<PlayerDeathWorldFreezeController>();
        if (deathFreezeController != null)
        {
            deathFreezeController.enabled = false;
        }
        CreateGround();
        CreateCloudPlatform("CloudPlatform_Right", new Vector3(-2.5f, 0.5f, 0f), Vector2.right);
        CreateCloudPlatform("CloudPlatform_Left", new Vector3(2.5f, 1.5f, 0f), Vector2.left);
        CreateLifecycleGenerator(CloudPlatformCannonPrefabPath, "Lifecycle_CloudPlatformCannon", new Vector3(-5.5f, -1.8f, 0f), ignoreTimeRewind: true);
        CreateLifecycleGenerator(ProjectileCannonPrefabPath, "Lifecycle_ProjectileCannon", new Vector3(5.5f, -1.8f, 0f));
        CreateRelationStation();
        CreatePresentationAndImmunityStation();
        CreateInstructions();

        EditorSceneManager.SaveScene(scene, ScenePath);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[{nameof(KC062TimeRewindAuthoritativeWorldStateBuilder)}] Built '{ScenePath}'.");
    }

    private static void CreateCamera()
    {
        var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
        cameraObject.transform.position = new Vector3(0f, 0f, -10f);
        var camera = cameraObject.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 4.5f;
        camera.backgroundColor = new Color(0.09f, 0.12f, 0.18f);
        cameraObject.AddComponent<AudioListener>();
    }

    private static void CreateGround()
    {
        var ground = new GameObject("Ground");
        ground.transform.position = new Vector3(0f, -2.5f, 0f);
        ground.AddComponent<BoxCollider2D>().size = new Vector2(14f, 0.5f);
        ground.AddComponent<SolidObstacleMarker>();
    }

    private static void CreateCloudPlatform(string name, Vector3 position, Vector2 direction)
    {
        var instance = InstantiateRequiredPrefab(CloudPlatformPrefabPath, name, position);
        var platform = instance.GetComponent<CloudPlatform>();
        if (platform == null)
        {
            throw new InvalidDataException($"'{CloudPlatformPrefabPath}' has no {nameof(CloudPlatform)}.");
        }

        var serialized = new SerializedObject(platform);
        serialized.FindProperty("initialMoveDirection").vector2Value = direction;
        serialized.FindProperty("moveSpeed").floatValue = 1.5f;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        instance.GetComponent<CloudPlatformV2Visual>()?.SetFacing(
            direction.x < 0f ? CloudPlatformV2Visual.Facing.Left : CloudPlatformV2Visual.Facing.Right);
    }

    private static void CreateLifecycleGenerator(string prefabPath, string name, Vector3 position, bool ignoreTimeRewind = false)
    {
        var instance = InstantiateRequiredPrefab(prefabPath, name, position);
        if (instance.GetComponent<RewindEntity>() == null)
        {
            instance.AddComponent<RewindEntity>();
        }

        if (ignoreTimeRewind)
        {
            instance.AddComponent<IgnoreTimeRewind>();
        }
    }

    private static void CreateRelationStation()
    {
        // Keep the player lane free of autonomous enemies.  The stations still
        // coexist in one world, but the fixed-frame probe can now drive each
        // interaction without an incidental enemy collision ending the run.
        InstantiateRequiredPrefab(PlayerPrefabPath, "Player_RelationStation", new Vector3(-5.5f, -1.6f, 0f));
        InstantiateRequiredPrefab(KeyPrefabPath, "Key_Relation", new Vector3(-4.2f, -1.5f, 0f));
        InstantiateRequiredPrefab(DoorPrefabPath, "KeyDoor_Relation", new Vector3(-2.8f, -1.35f, 0f));
        var lever = InstantiateRequiredPrefab(LeverPrefabPath, "Lever_Relation", new Vector3(-1.1f, -1.65f, 0f));
        var platform = InstantiateRequiredPrefab(MovingPlatformPrefabPath, "MovingPlatform_Relation", new Vector3(0f, 2.7f, 0f));
        var leverSwitch = lever.GetComponent<LeverSwitch2D>();
        var movingPlatform = platform.GetComponent<SolidMovingPlatform>();
        if (leverSwitch == null || movingPlatform == null)
        {
            throw new InvalidDataException("KC062 relation station requires a LeverSwitch2D and SolidMovingPlatform.");
        }

        var serializedLever = new SerializedObject(leverSwitch);
        serializedLever.FindProperty("boundPlatform").objectReferenceValue = movingPlatform;
        serializedLever.ApplyModifiedPropertiesWithoutUndo();

        InstantiateRequiredPrefab(EnemyPrefabPath, "Enemy_KeyRelation", new Vector3(3.2f, -1.5f, 0f));
        InstantiateRequiredPrefab(ClearDoorPrefabPath, "EnemyClearDoor_Relation", new Vector3(1.7f, -1.35f, 0f));
        InstantiateRequiredPrefab(AmbushRabbitPrefabPath, "AmbushRabbit_RewindStation", new Vector3(4.7f, -1.5f, 0f));
        InstantiateRequiredPrefab(PipePlantPrefabPath, "PipePlant_RewindStation", new Vector3(6.2f, -2.1f, 0f));
    }

    private static void CreatePresentationAndImmunityStation()
    {
        InstantiateRequiredPrefab(BackgroundMusicPrefabPath, "BackgroundMusic_RewindStation", Vector3.zero);

        var parallaxRoot = new GameObject("Parallax_RewindStation");
        var parallaxSystem = parallaxRoot.AddComponent<ParallaxBackgroundSystem>();
        var layer = new GameObject("ParallaxLayer");
        layer.transform.SetParent(parallaxRoot.transform, false);
        layer.transform.localPosition = new Vector3(0f, 3f, 0f);
        layer.AddComponent<ParallaxLayer>();
        var serializedParallax = new SerializedObject(parallaxSystem);
        serializedParallax.FindProperty("autoFindChildLayers").boolValue = true;
        serializedParallax.ApplyModifiedPropertiesWithoutUndo();

        var immune = new GameObject("IgnoreTimeRewind_Station");
        immune.transform.position = new Vector3(-5.7f, 2.5f, 0f);
        immune.AddComponent<SpriteRenderer>().color = Color.magenta;
        immune.AddComponent<IgnoreTimeRewind>();
    }

    private static GameObject InstantiateRequiredPrefab(string path, string name, Vector3 position)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null)
        {
            throw new FileNotFoundException($"Missing required prefab: {path}");
        }

        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        instance.name = name;
        instance.transform.position = position;
        return instance;
    }

    private static void CreateInstructions()
    {
        var instructions = new GameObject("KC062_Instructions");
        var text = instructions.AddComponent<TextMesh>();
        text.text = "KC062: Shift rewinds. Validate lifecycle, relations, immunity, parallax, and music.";
        text.characterSize = 0.12f;
        text.anchor = TextAnchor.MiddleCenter;
        instructions.transform.position = new Vector3(0f, 3.35f, 0f);
    }
}
