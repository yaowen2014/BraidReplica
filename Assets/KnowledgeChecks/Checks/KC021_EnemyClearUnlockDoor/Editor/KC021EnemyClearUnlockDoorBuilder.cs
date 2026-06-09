using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class KC021EnemyClearUnlockDoorBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC021_EnemyClearUnlockDoor";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string ScenePath = SceneDirectory + "/KC021_EnemyClearUnlockDoor.unity";
    private const string DoorPrefabDirectory = "Assets/Common/Prefabs/Interactables";
    private const string DoorPrefabPath = DoorPrefabDirectory + "/EnemyClearUnlockDoor.prefab";
    private const string SolidObstaclePrefabPath = "Assets/Common/Prefabs/Environment/SolidObstacle.prefab";
    private const string OneWayPlatformPrefabPath = "Assets/Common/Prefabs/Environment/OneWayPlatform.prefab";
    private const string PlayerPrefabPath = "Assets/Common/Prefabs/Characters/Player.prefab";
    private const string EnemyPrefabPath = "Assets/Common/Prefabs/Characters/Enemy.prefab";
    private const string TimeRewindManagerPrefabPath = "Assets/Common/Prefabs/Systems/TimeRewindManager.prefab";

    [MenuItem("Tools/KC021/Build Or Rebuild Enemy Clear Unlock Door Validation Scene")]
    public static void BuildOrRebuild()
    {
        EnsureDirectories();
        var doorPrefab = BuildOrRebuildDoorPrefab();
        BuildOrRebuildValidationScene(doorPrefab);
        EnsureSceneInBuildSettings();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }

    private static void EnsureDirectories()
    {
        Directory.CreateDirectory(SceneDirectory);
        Directory.CreateDirectory(DoorPrefabDirectory);
    }

    private static GameObject BuildOrRebuildDoorPrefab()
    {
        var root = new GameObject("EnemyClearUnlockDoor");

        var collider = root.AddComponent<BoxCollider2D>();
        collider.size = new Vector2(1.2f, 2.6f);
        collider.offset = new Vector2(0f, 0.15f);

        var lockedVisual = CreateDoorVisual(root.transform, "LockedVisual", new Color(0.86f, 0.24f, 0.2f, 1f), true);
        var unlockedVisual = CreateDoorVisual(root.transform, "UnlockedVisual", new Color(0.22f, 0.8f, 0.42f, 1f), false);
        var countText = CreateCountText(root.transform);

        var door = root.AddComponent<EnemyClearUnlockDoor>();
        var serializedDoor = new SerializedObject(door);
        serializedDoor.FindProperty("trackAllSceneEnemies").boolValue = true;
        serializedDoor.FindProperty("blockingCollider").objectReferenceValue = collider;
        serializedDoor.FindProperty("lockedVisual").objectReferenceValue = lockedVisual;
        serializedDoor.FindProperty("unlockedVisual").objectReferenceValue = unlockedVisual;
        serializedDoor.FindProperty("remainingCountText").objectReferenceValue = countText;
        serializedDoor.ApplyModifiedPropertiesWithoutUndo();

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, DoorPrefabPath);
        Object.DestroyImmediate(root);
        return prefab;
    }

    private static SpriteRenderer CreateDoorVisual(Transform parent, string name, Color color, bool enabled)
    {
        var visual = new GameObject(name);
        visual.transform.SetParent(parent, false);
        visual.transform.localPosition = new Vector3(0f, 0.15f, 0f);
        visual.transform.localScale = new Vector3(1.4f, 2.9f, 1f);

        var renderer = visual.AddComponent<SpriteRenderer>();
        renderer.sprite = LoadReferenceSprite();
        renderer.color = color;
        renderer.sortingOrder = 4;
        renderer.enabled = enabled;
        return renderer;
    }

    private static TextMesh CreateCountText(Transform parent)
    {
        var count = new GameObject("RemainingCount");
        count.transform.SetParent(parent, false);
        count.transform.localPosition = new Vector3(0f, 0.62f, -0.1f);

        var textMesh = count.AddComponent<TextMesh>();
        textMesh.text = "0";
        textMesh.anchor = TextAnchor.MiddleCenter;
        textMesh.alignment = TextAlignment.Center;
        textMesh.characterSize = 0.18f;
        textMesh.fontSize = 48;
        textMesh.color = Color.white;
        textMesh.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        var meshRenderer = count.GetComponent<MeshRenderer>();
        if (meshRenderer != null)
        {
            meshRenderer.sharedMaterial = textMesh.font != null ? textMesh.font.material : meshRenderer.sharedMaterial;
            meshRenderer.sortingOrder = 6;
        }

        return textMesh;
    }

    private static void BuildOrRebuildValidationScene(GameObject doorPrefab)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC021_EnemyClearUnlockDoor";

        CreateMainCamera(-14f, 18f);
        PrefabUtility.InstantiatePrefab(LoadPrefab(TimeRewindManagerPrefabPath));

        var player = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(PlayerPrefabPath));
        player.name = "Player";
        player.transform.position = new Vector3(-11f, -1.55f, 0f);
        ConfigureCameraTarget(player);

        CreateGround("Ground_Main", new Vector3(1.5f, -3f, 0f), new Vector3(33f, 1f, 1f));
        CreateGround("Start_Ledge", new Vector3(-10.5f, -0.5f, 0f), new Vector3(3f, 0.75f, 1f));
        CreateOneWayPlatform("Perch_01", new Vector3(-7.5f, 0.65f, 0f), new Vector3(2.2f, 0.5f, 1f));
        CreateOneWayPlatform("Perch_02", new Vector3(-2.5f, 1.1f, 0f), new Vector3(2.2f, 0.5f, 1f));
        CreateOneWayPlatform("Perch_03", new Vector3(2.5f, 0.8f, 0f), new Vector3(2.2f, 0.5f, 1f));
        CreateGround("Door_Left_Pillar", new Vector3(8f, -0.35f, 0f), new Vector3(1f, 4.5f, 1f));
        CreateGround("Door_Roof", new Vector3(11f, 1.7f, 0f), new Vector3(8f, 1f, 1f));
        CreateGround("Door_Right_Pillar", new Vector3(14f, -0.35f, 0f), new Vector3(1f, 4.5f, 1f));
        CreateGround("Goal_Stop", new Vector3(17f, -0.5f, 0f), new Vector3(1f, 4f, 1f));

        var enemies = new[]
        {
            CreateEnemy("Enemy_01", new Vector3(-8.5f, -2.05f, 0f)),
            CreateEnemy("Enemy_02", new Vector3(-5.5f, -2.05f, 0f)),
            CreateEnemy("Enemy_03", new Vector3(-2f, -2.05f, 0f)),
            CreateEnemy("Enemy_04", new Vector3(1.5f, -2.05f, 0f)),
            CreateEnemy("Enemy_05", new Vector3(4.8f, -2.05f, 0f))
        };

        var door = (GameObject)PrefabUtility.InstantiatePrefab(doorPrefab);
        door.name = "EnemyClearDoor_Main";
        door.transform.position = new Vector3(11f, -1.55f, 0f);
        ConfigureDoor(door.GetComponent<EnemyClearUnlockDoor>(), enemies);

        EditorSceneManager.SaveScene(scene, ScenePath);
    }

    private static void ConfigureDoor(EnemyClearUnlockDoor door, EnemyPatrol[] enemies)
    {
        if (door == null)
        {
            return;
        }

        var serializedDoor = new SerializedObject(door);
        serializedDoor.FindProperty("trackAllSceneEnemies").boolValue = false;
        serializedDoor.FindProperty("trackedEnemies").arraySize = enemies.Length;
        for (var i = 0; i < enemies.Length; i++)
        {
            serializedDoor.FindProperty("trackedEnemies").GetArrayElementAtIndex(i).objectReferenceValue = enemies[i];
        }

        serializedDoor.ApplyModifiedPropertiesWithoutUndo();
    }

    private static EnemyPatrol CreateEnemy(string name, Vector3 position)
    {
        var enemyObject = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(EnemyPrefabPath));
        enemyObject.name = name;
        enemyObject.transform.position = position;

        var enemy = enemyObject.GetComponent<EnemyPatrol>();
        if (enemy != null)
        {
            var serializedEnemy = new SerializedObject(enemy);
            serializedEnemy.FindProperty("moveSpeed").floatValue = 0f;
            serializedEnemy.ApplyModifiedPropertiesWithoutUndo();
        }

        return enemy;
    }

    private static void CreateGround(string name, Vector3 position, Vector3 scale)
    {
        var ground = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(SolidObstaclePrefabPath));
        ground.name = name;
        ground.transform.position = position;
        ground.transform.localScale = scale;
    }

    private static void CreateOneWayPlatform(string name, Vector3 position, Vector3 scale)
    {
        var platform = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(OneWayPlatformPrefabPath));
        platform.name = name;
        platform.transform.position = position;
        platform.transform.localScale = scale;
    }

    private static void CreateMainCamera(float leftBoundaryX, float rightBoundaryX)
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
        var serializedFollow = new SerializedObject(follow);
        serializedFollow.FindProperty("leftBoundaryX").floatValue = leftBoundaryX;
        serializedFollow.FindProperty("rightBoundaryX").floatValue = rightBoundaryX;
        serializedFollow.ApplyModifiedPropertiesWithoutUndo();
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

        var serializedFollow = new SerializedObject(follow);
        serializedFollow.FindProperty("target").objectReferenceValue = player.transform;
        serializedFollow.ApplyModifiedPropertiesWithoutUndo();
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

    private static Sprite LoadReferenceSprite()
    {
        var prefab = LoadPrefab(OneWayPlatformPrefabPath);
        var spriteRenderer = prefab.GetComponent<SpriteRenderer>();
        if (spriteRenderer != null && spriteRenderer.sprite != null)
        {
            return spriteRenderer.sprite;
        }

        prefab = LoadPrefab(SolidObstaclePrefabPath);
        spriteRenderer = prefab.GetComponent<SpriteRenderer>();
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
}
