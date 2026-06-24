using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class KC034ProjectileCannonMuzzleSmokeBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC034_ProjectileCannonMuzzleSmoke";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string ScenePath = SceneDirectory + "/KC034_ProjectileCannonMuzzleSmoke.unity";
    private const string ProjectileCannonPrefabPath = "Assets/Common/Prefabs/Devices/ProjectileCannon.prefab";
    private const string SolidObstaclePrefabPath = "Assets/Common/Prefabs/Environment/SolidObstacle.prefab";
    private const string PlayerPrefabPath = "Assets/Common/Prefabs/Characters/Player.prefab";
    private const string TimeRewindManagerPrefabPath = "Assets/Common/Prefabs/Systems/TimeRewindManager.prefab";

    [MenuItem("Tools/KC034/Build Or Rebuild Projectile Cannon Muzzle Smoke Validation Scene")]
    public static void BuildOrRebuild()
    {
        EnsureDirectories();

        var smokeEffectPrefab = ProjectileCannonSmokeAssetUtility.BuildOrRebuildSmokeEffectPrefab();
        ProjectileCannonSmokeAssetUtility.ConfigureCommonProjectileCannonPrefab(smokeEffectPrefab);

        BuildScene();
        EnsureSceneInBuildSettings();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }

    private static void EnsureDirectories()
    {
        Directory.CreateDirectory(SceneDirectory);
    }

    private static void BuildScene()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC034_ProjectileCannonMuzzleSmoke";

        CreateMainCamera();
        PrefabUtility.InstantiatePrefab(LoadPrefab(TimeRewindManagerPrefabPath));

        var player = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(PlayerPrefabPath));
        player.name = "Player";
        player.transform.position = new Vector3(-12f, -1.55f, 0f);

        CreateGround("Ground_Main", new Vector3(0f, -3f, 0f), new Vector3(34f, 1f, 1f));
        CreateGround("StopWall_RightLoop", new Vector3(-2.5f, -0.8f, 0f), new Vector3(1f, 4f, 1f));
        CreateGround("StopWall_LeftLoop", new Vector3(2.5f, -0.8f, 0f), new Vector3(1f, 4f, 1f));
        CreateGround("StopWall_Rapid", new Vector3(13.5f, -0.8f, 0f), new Vector3(1f, 4f, 1f));

        var rightLoopCannon = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(ProjectileCannonPrefabPath));
        rightLoopCannon.name = "SmokeValidation_RightLoop";
        rightLoopCannon.transform.position = new Vector3(-11f, -1.75f, 0f);
        ConfigureCannonInstance(rightLoopCannon, 0.35f, 2f, 0.55f, 8f, true, CannonFacingController.FacingDirection.Right);

        var leftLoopCannon = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(ProjectileCannonPrefabPath));
        leftLoopCannon.name = "SmokeValidation_LeftLoop";
        leftLoopCannon.transform.position = new Vector3(11f, -1.75f, 0f);
        ConfigureCannonInstance(leftLoopCannon, 0.35f, 2f, 0.55f, 8f, true, CannonFacingController.FacingDirection.Left);

        var rapidFireCannon = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(ProjectileCannonPrefabPath));
        rapidFireCannon.name = "SmokeValidation_RapidFire";
        rapidFireCannon.transform.position = new Vector3(1.5f, 1.65f, 0f);
        ConfigureCannonInstance(rapidFireCannon, 0.2f, 1f, 0.35f, 7f, true, CannonFacingController.FacingDirection.Right);

        EditorSceneManager.SaveScene(scene, ScenePath);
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
        cameraObject.transform.position = new Vector3(0f, -0.15f, -10f);

        var camera = cameraObject.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 5.25f;
        camera.backgroundColor = new Color(0.14f, 0.14f, 0.18f, 1f);

        cameraObject.AddComponent<AudioListener>();
    }
}
