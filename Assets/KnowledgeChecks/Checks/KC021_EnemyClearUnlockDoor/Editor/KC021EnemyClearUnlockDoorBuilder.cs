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
    private const string DoorTemplatePrefabPath = "Assets/Common/Prefabs/Interactables/Door.prefab";
    private const string DeviceSpriteAssetPath = "Assets/Images/Environment/DeviceSprite.png";
    private const string SolidObstaclePrefabPath = "Assets/Common/Prefabs/Environment/SolidObstacle.prefab";
    private const string OneWayPlatformPrefabPath = "Assets/Common/Prefabs/Environment/OneWayPlatform.prefab";
    private const string PlayerPrefabPath = "Assets/Common/Prefabs/Characters/Player.prefab";
    private const string EnemyPrefabPath = "Assets/Common/Prefabs/Characters/PatrolEnemy.prefab";
    private const string TimeRewindManagerPrefabPath = "Assets/Common/Prefabs/Systems/TimeRewindManager.prefab";

    private static readonly string[] AliveSpriteNames =
    {
        "EnemyIcon_Alive_01",
        "EnemyIcon_Alive_02",
        "EnemyIcon_Alive_03",
        "EnemyIcon_Alive_04",
        "EnemyIcon_Alive_05",
        "EnemyIcon_Alive_06"
    };

    private static readonly string[] DeadSpriteNames =
    {
        "EnemyIcon_Dead_01",
        "EnemyIcon_Dead_02",
        "EnemyIcon_Dead_03",
        "EnemyIcon_Dead_04",
        "EnemyIcon_Dead_05",
        "EnemyIcon_Dead_06"
    };

    private static readonly string[] DeadCrossSpriteNames =
    {
        "EnemyIcon_DeadCross_01",
        "EnemyIcon_DeadCross_02",
        "EnemyIcon_DeadCross_03",
        "EnemyIcon_DeadCross_04",
        "EnemyIcon_DeadCross_05",
        "EnemyIcon_DeadCross_06"
    };

    private static readonly Vector3[] SlotLocalPositions =
    {
        new Vector3(-0.16f, 0.19f, 0f),
        new Vector3(0.16f, 0.19f, 0f),
        new Vector3(-0.16f, 0.01f, 0f),
        new Vector3(0.16f, 0.01f, 0f),
        new Vector3(-0.16f, -0.17f, 0f),
        new Vector3(0.16f, -0.17f, 0f)
    };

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
        var doorTemplate = LoadPrefab(DoorTemplatePrefabPath);
        var templateCollider = doorTemplate.GetComponent<BoxCollider2D>();
        var borderTemplate = doorTemplate.transform.Find("Border")?.GetComponent<SpriteRenderer>();
        var panelTemplate = doorTemplate.transform.Find("Panel")?.GetComponent<SpriteRenderer>();
        if (templateCollider == null || borderTemplate == null || panelTemplate == null)
        {
            throw new FileNotFoundException("Door.prefab is missing required Border/Panel/Collider setup.");
        }

        var root = new GameObject("EnemyClearUnlockDoor");
        var collider = root.AddComponent<BoxCollider2D>();
        collider.size = templateCollider.size;
        collider.offset = templateCollider.offset;
        var panelLocalPosition = panelTemplate.transform.localPosition;

        CreateSpriteRenderer(
            root.transform,
            "Border",
            borderTemplate.sprite,
            Vector3.zero,
            Vector3.one,
            sortingOrder: 5,
            color: Color.white,
            maskInteraction: SpriteMaskInteraction.None,
            enabled: true);

        var panelRenderer = CreateSpriteRenderer(
            root.transform,
            "Panel",
            panelTemplate.sprite,
            panelLocalPosition,
            Vector3.one,
            sortingOrder: 1,
            color: Color.white,
            maskInteraction: SpriteMaskInteraction.VisibleInsideMask,
            enabled: true);

        CreatePanelMask(root.transform, panelTemplate.sprite, panelLocalPosition);

        var containerRenderer = CreateSpriteRenderer(
            panelRenderer.transform,
            "EnemyCountContainer",
            LoadDeviceSprite("EnemyCountContainer"),
            new Vector3(-0.02f, 0.02f, 0f),
            Vector3.one,
            sortingOrder: 2,
            color: Color.white,
            maskInteraction: SpriteMaskInteraction.VisibleInsideMask,
            enabled: true);

        var aliveSlotRenderers = new SpriteRenderer[SlotLocalPositions.Length];
        var deadSlotRenderers = new SpriteRenderer[SlotLocalPositions.Length];
        var deadCrossSlotRenderers = new SpriteRenderer[SlotLocalPositions.Length];
        for (var i = 0; i < SlotLocalPositions.Length; i++)
        {
            var slot = new GameObject($"Slot_{i + 1:00}");
            slot.transform.SetParent(containerRenderer.transform, false);
            slot.transform.localPosition = SlotLocalPositions[i];

            aliveSlotRenderers[i] = CreateSpriteRenderer(
                slot.transform,
                "Alive",
                LoadDeviceSprite(AliveSpriteNames[i]),
                Vector3.zero,
                Vector3.one,
                sortingOrder: 3,
                color: Color.white,
                maskInteraction: SpriteMaskInteraction.VisibleInsideMask,
                enabled: true);

            deadSlotRenderers[i] = CreateSpriteRenderer(
                slot.transform,
                "Dead",
                LoadDeviceSprite(DeadSpriteNames[i]),
                Vector3.zero,
                Vector3.one,
                sortingOrder: 3,
                color: Color.white,
                maskInteraction: SpriteMaskInteraction.VisibleInsideMask,
                enabled: false);

            deadCrossSlotRenderers[i] = CreateSpriteRenderer(
                slot.transform,
                "DeadCross",
                LoadDeviceSprite(DeadCrossSpriteNames[i]),
                Vector3.zero,
                Vector3.one,
                sortingOrder: 4,
                color: Color.white,
                maskInteraction: SpriteMaskInteraction.VisibleInsideMask,
                enabled: false);
        }

        var door = root.AddComponent<EnemyClearUnlockDoor>();
        var serializedDoor = new SerializedObject(door);
        serializedDoor.FindProperty("trackAllSceneEnemies").boolValue = true;
        serializedDoor.FindProperty("blockingCollider").objectReferenceValue = collider;
        serializedDoor.FindProperty("borderRenderer").objectReferenceValue = root.transform.Find("Border")?.GetComponent<SpriteRenderer>();
        serializedDoor.FindProperty("panelRenderer").objectReferenceValue = panelRenderer;
        AssignRendererArray(serializedDoor.FindProperty("aliveSlotRenderers"), aliveSlotRenderers);
        AssignRendererArray(serializedDoor.FindProperty("deadSlotRenderers"), deadSlotRenderers);
        AssignRendererArray(serializedDoor.FindProperty("deadCrossSlotRenderers"), deadCrossSlotRenderers);
        serializedDoor.ApplyModifiedPropertiesWithoutUndo();

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, DoorPrefabPath);
        Object.DestroyImmediate(root);
        return prefab;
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
            CreateEnemy("Enemy_05", new Vector3(4.8f, -2.05f, 0f)),
            CreateEnemy("Enemy_06", new Vector3(7.6f, -2.05f, 0f))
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

    private static SpriteRenderer CreateSpriteRenderer(
        Transform parent,
        string name,
        Sprite sprite,
        Vector3 localPosition,
        Vector3 localScale,
        int sortingOrder,
        Color color,
        SpriteMaskInteraction maskInteraction,
        bool enabled)
    {
        var child = new GameObject(name);
        child.transform.SetParent(parent, false);
        child.transform.localPosition = localPosition;
        child.transform.localScale = localScale;

        var renderer = child.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.color = color;
        renderer.sortingOrder = sortingOrder;
        renderer.maskInteraction = maskInteraction;
        renderer.enabled = enabled;
        return renderer;
    }

    private static void CreatePanelMask(Transform parent, Sprite panelSprite, Vector3 localPosition)
    {
        var maskObject = new GameObject("PanelMask");
        maskObject.transform.SetParent(parent, false);
        maskObject.transform.localPosition = localPosition;

        var spriteMask = maskObject.AddComponent<SpriteMask>();
        spriteMask.sprite = panelSprite;
        spriteMask.frontSortingOrder = 4;
        spriteMask.backSortingOrder = 0;
    }

    private static void AssignRendererArray(SerializedProperty property, SpriteRenderer[] renderers)
    {
        property.arraySize = renderers.Length;
        for (var i = 0; i < renderers.Length; i++)
        {
            property.GetArrayElementAtIndex(i).objectReferenceValue = renderers[i];
        }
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

    private static Sprite LoadDeviceSprite(string name)
    {
        var sprite = AssetDatabase.LoadAllAssetsAtPath(DeviceSpriteAssetPath)
            .OfType<Sprite>()
            .FirstOrDefault(item => item.name == name);
        if (sprite == null)
        {
            throw new FileNotFoundException($"Missing device sprite named '{name}'.");
        }

        return sprite;
    }
}
