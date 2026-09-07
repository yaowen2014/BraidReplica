using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

public static class KC061CloudPlatformVisualAnimationBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC061_CloudPlatformVisualAnimation";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string ScenePath = SceneDirectory + "/KC061_CloudPlatformVisualAnimation.unity";
    private const string PrefabPath = "Assets/Common/Prefabs/Environment/CloudPlatform_v2.prefab";
    private const string AtlasPath = "Assets/Images/Environment/CloudPlatform/CloudPlatformSprite.png";
    private const string RewindManagerPrefabPath = "Assets/Common/Prefabs/Systems/TimeRewindManager.prefab";
    private const string PlayerPrefabPath = "Assets/Common/Prefabs/Characters/Player.prefab";

    [MenuItem("Tools/KC061/Create Missing Cloud Platform V2 Resources")]
    public static void BuildOrRebuild()
    {
        Directory.CreateDirectory(SceneDirectory);
        Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath) ?? throw new InvalidOperationException("Prefab path has no directory."));

        var prefab = CreateOrUpdatePrefab();
        CreateValidationSceneIfMissing(prefab);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[{nameof(KC061CloudPlatformVisualAnimationBuilder)}] Created missing resources and preserved existing authored values in '{PrefabPath}' and '{ScenePath}'.");
    }

    private static GameObject CreateOrUpdatePrefab()
    {
        var sprites = LoadSprites();
        var existingPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        var isNewPrefab = existingPrefab == null;
        var root = isNewPrefab ? new GameObject("CloudPlatform_v2") : PrefabUtility.LoadPrefabContents(PrefabPath);

        try
        {
            root.name = "CloudPlatform_v2";

            var body = GetOrAddComponent<Rigidbody2D>(root, out var bodyWasAdded);
            if (bodyWasAdded)
            {
                body.bodyType = RigidbodyType2D.Kinematic;
                body.gravityScale = 0f;
                body.interpolation = RigidbodyInterpolation2D.Interpolate;
                body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
                body.constraints = RigidbodyConstraints2D.FreezeRotation;
            }

            GetOrAddComponent<PlatformEffector2D>(root, out _);
            var edgeCollider = GetOrAddComponent<EdgeCollider2D>(root, out var edgeColliderWasAdded);
            if (edgeColliderWasAdded)
            {
                edgeCollider.usedByEffector = true;
                edgeCollider.offset = new Vector2(0f, -0.1f);
                edgeCollider.points = new[]
                {
                    new Vector2(-1.75f, 0.5f),
                    new Vector2(0f, 0.5f)
                };
            }

            var platform = GetOrAddComponent<CloudPlatform>(root, out var platformWasAdded);
            var sortingGroup = GetOrAddComponent<SortingGroup>(root, out var sortingGroupWasAdded);
            if (sortingGroupWasAdded)
            {
                sortingGroup.sortingOrder = -1;
            }

            var functionalVisual = root.transform.Find("FunctionalVisual");
            var migratedFunctionalVisual = functionalVisual != null;
            if (migratedFunctionalVisual)
            {
                // Intentional one-time migration: only remove the obsolete, explicitly named node.
                UnityEngine.Object.DestroyImmediate(functionalVisual.gameObject);
            }

            var visualRoot = FindOrCreateChild(root.transform, "AnimatedVisual", out var visualRootWasAdded);
            if (visualRootWasAdded)
            {
                visualRoot.localPosition = new Vector3(-0.875f, 0f, 0f);
            }

            var fixedTop = FindOrCreateRenderer(visualRoot, "FixedTop", sprites[0], Vector3.zero, new Vector3(1.43443f, 1f, 1f), 1);
            var fixedUnderlayA = FindOrCreateRenderer(visualRoot, "FixedUnderlayA", sprites[1], new Vector3(0f, -0.105f, 0f), new Vector3(1.44629f, 1f, 1f), 0);
            var fixedUnderlayB = FindOrCreateRenderer(visualRoot, "FixedUnderlayB", sprites[2], new Vector3(0f, -0.14f, 0f), new Vector3(1.44629f, 1f, 1f), -1);

            if (isNewPrefab || platformWasAdded)
            {
                ConfigureNewPlatform(platform, edgeCollider);
            }
            else if (migratedFunctionalVisual)
            {
                MigratePlatformAwayFromFunctionalVisual(platform, edgeCollider);
            }

            var visual = GetOrAddComponent<CloudPlatformV2Visual>(root, out var visualWasAdded);
            var fixedRenderers = new[] { fixedTop, fixedUnderlayA, fixedUnderlayB };
            if (visualWasAdded)
            {
                visual.Configure(
                    platform,
                    fixedRenderers,
                    CreateMiddleConfig(sprites),
                    CreateBottomConfig(sprites),
                    CreateAmbientConfig(sprites));

                var serializedVisual = new SerializedObject(visual);
                serializedVisual.FindProperty("startupPrewarmSeconds").floatValue = 1f;
                serializedVisual.ApplyModifiedPropertiesWithoutUndo();
            }
            else
            {
                // This only fills null references; existing Inspector assignments stay authoritative.
                visual.RepairMissingReferences(platform, fixedRenderers);
            }

            return PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        }
        finally
        {
            if (isNewPrefab)
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
            else
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
    }

    private static void CreateValidationSceneIfMissing(GameObject prefab)
    {
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null)
        {
            Debug.Log($"[{nameof(KC061CloudPlatformVisualAnimationBuilder)}] Kept existing validation scene '{ScenePath}' unchanged.");
            return;
        }

        BuildValidationScene(prefab);
    }

    private static void BuildValidationScene(GameObject prefab)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC061_CloudPlatformVisualAnimation";
        CreateCamera();

        var rewindManagerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(RewindManagerPrefabPath);
        if (rewindManagerPrefab != null)
        {
            PrefabUtility.InstantiatePrefab(rewindManagerPrefab);
        }

        CreatePlatformInstance(prefab, "CloudPlatformV2_Stationary", new Vector3(-2.6f, 1.4f, 0f), Vector2.right, 0f, 1.75f);
        CreatePlatformInstance(prefab, "CloudPlatformV2_MovingRight", new Vector3(-2.6f, -0.1f, 0f), Vector2.right, 0.65f, 0f);
        CreatePlatformInstance(prefab, "CloudPlatformV2_MovingLeft", new Vector3(2.6f, -0.1f, 0f), Vector2.left, 0.65f, 0f);
        CreatePlatformInstance(prefab, "CloudPlatformV2_Generation", new Vector3(0f, 2.75f, 0f), Vector2.right, 0f, 0f);

        CreateSolidObstacle("ObstacleFadeValidation", new Vector3(4.4f, -0.1f, 0f), new Vector2(0.35f, 1.25f));
        CreateGround("Ground", new Vector3(0f, -2.55f, 0f), new Vector2(10f, 0.4f));
        CreatePlayer();

        EditorSceneManager.SaveScene(scene, ScenePath);
    }

    private static void CreatePlatformInstance(GameObject prefab, string name, Vector3 position, Vector2 direction, float speed, float initialLength)
    {
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        instance.name = name;
        instance.transform.position = position;
        var serializedPlatform = new SerializedObject(instance.GetComponent<CloudPlatform>());
        serializedPlatform.FindProperty("initialMoveDirection").vector2Value = direction;
        serializedPlatform.FindProperty("initialVisibleLength").floatValue = initialLength;
        serializedPlatform.FindProperty("fullVisibleLength").floatValue = 1.75f;
        serializedPlatform.FindProperty("generationDurationSeconds").floatValue = 0.45f;
        serializedPlatform.FindProperty("moveSpeed").floatValue = speed;
        serializedPlatform.FindProperty("destroyOnSolidObstacle").boolValue = true;
        serializedPlatform.FindProperty("solidObstacleFadeOutDurationSeconds").floatValue = 0.2f;
        serializedPlatform.FindProperty("obstacleCheckDistance").floatValue = 0.08f;
        serializedPlatform.ApplyModifiedPropertiesWithoutUndo();

        instance.GetComponent<CloudPlatformV2Visual>()?.SetFacing(
            direction.x < 0f ? CloudPlatformV2Visual.Facing.Left : CloudPlatformV2Visual.Facing.Right);
    }

    private static void CreateCamera()
    {
        var cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        cameraObject.transform.position = new Vector3(0f, 0.2f, -10f);
        var camera = cameraObject.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 4.2f;
        camera.backgroundColor = new Color(0.11f, 0.17f, 0.25f);
        cameraObject.AddComponent<AudioListener>();
    }

    private static void CreateSolidObstacle(string name, Vector3 position, Vector2 size)
    {
        var obstacle = new GameObject(name);
        obstacle.transform.position = position;
        var collider = obstacle.AddComponent<BoxCollider2D>();
        collider.size = size;
        obstacle.AddComponent<SolidObstacleMarker>();
    }

    private static void CreateGround(string name, Vector3 position, Vector2 size)
    {
        var ground = new GameObject(name);
        ground.transform.position = position;
        var collider = ground.AddComponent<BoxCollider2D>();
        collider.size = size;
    }

    private static void CreatePlayer()
    {
        var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        if (playerPrefab == null)
        {
            Debug.LogWarning($"[{nameof(KC061CloudPlatformVisualAnimationBuilder)}] Player prefab is missing at '{PlayerPrefabPath}'.");
            return;
        }

        var player = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab);
        player.name = "Player_CollisionValidation";
        player.transform.position = new Vector3(-2.6f, -2.05f, 0f);
    }

    private static T GetOrAddComponent<T>(GameObject target, out bool wasAdded) where T : Component
    {
        var component = target.GetComponent<T>();
        wasAdded = component == null;
        return component ?? target.AddComponent<T>();
    }

    private static Transform FindOrCreateChild(Transform parent, string name, out bool wasAdded)
    {
        var child = parent.Find(name);
        wasAdded = child == null;
        if (child == null)
        {
            child = new GameObject(name).transform;
            child.SetParent(parent, false);
        }

        return child;
    }

    private static SpriteRenderer FindOrCreateRenderer(Transform parent, string name, Sprite sprite, Vector3 localPosition, Vector3 localScale, int sortingOrder)
    {
        var child = FindOrCreateChild(parent, name, out var childWasAdded);
        var renderer = GetOrAddComponent<SpriteRenderer>(child.gameObject, out var rendererWasAdded);
        if (childWasAdded)
        {
            child.localPosition = localPosition;
            child.localScale = localScale;
        }

        // Existing artist-selected sprites, order, material, color, and Transform are authoritative.
        if (rendererWasAdded || renderer.sprite == null)
        {
            renderer.sprite = sprite;
        }

        if (rendererWasAdded)
        {
            renderer.sortingOrder = sortingOrder;
        }

        return renderer;
    }

    private static void ConfigureNewPlatform(CloudPlatform platform, EdgeCollider2D edgeCollider)
    {
        var serializedPlatform = new SerializedObject(platform);
        serializedPlatform.FindProperty("initialMoveDirection").vector2Value = Vector2.right;
        serializedPlatform.FindProperty("initialVisibleLength").floatValue = 0f;
        serializedPlatform.FindProperty("fullVisibleLength").floatValue = 1.75f;
        serializedPlatform.FindProperty("generationDurationSeconds").floatValue = 0.45f;
        serializedPlatform.FindProperty("moveSpeed").floatValue = 3f;
        serializedPlatform.FindProperty("destroyOnSolidObstacle").boolValue = true;
        serializedPlatform.FindProperty("solidObstacleFadeOutDurationSeconds").floatValue = 0.2f;
        serializedPlatform.FindProperty("obstacleCheckDistance").floatValue = 0.08f;
        serializedPlatform.FindProperty("useExternalVisual").boolValue = true;
        serializedPlatform.FindProperty("externalVisualBoundsOffset").vector2Value = new Vector2(0f, -0.2f);
        serializedPlatform.FindProperty("externalVisualBoundsSize").vector2Value = new Vector2(1.75f, 0.7f);
        serializedPlatform.FindProperty("fullSprite").objectReferenceValue = null;
        serializedPlatform.FindProperty("spriteRenderer").objectReferenceValue = null;
        serializedPlatform.FindProperty("edgeCollider").objectReferenceValue = edgeCollider;
        serializedPlatform.FindProperty("edgeColliderSurfaceLocalY").floatValue = 0.154f;
        serializedPlatform.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void MigratePlatformAwayFromFunctionalVisual(CloudPlatform platform, EdgeCollider2D edgeCollider)
    {
        var serializedPlatform = new SerializedObject(platform);
        serializedPlatform.FindProperty("useExternalVisual").boolValue = true;
        serializedPlatform.FindProperty("fullSprite").objectReferenceValue = null;
        serializedPlatform.FindProperty("spriteRenderer").objectReferenceValue = null;
        if (serializedPlatform.FindProperty("edgeCollider").objectReferenceValue == null)
        {
            serializedPlatform.FindProperty("edgeCollider").objectReferenceValue = edgeCollider;
        }

        serializedPlatform.ApplyModifiedPropertiesWithoutUndo();
    }

    private static CloudPlatformV2Visual.EmitterConfig CreateMiddleConfig(Sprite[] sprites)
    {
        return new CloudPlatformV2Visual.EmitterConfig
        {
            displayName = "中部云团（Sprite 3~5）",
            gizmoColor = new Color(1f, 0.68f, 0.16f, 0.9f),
            sprites = sprites.Skip(3).Take(3).ToArray(),
            spawnRegionCenter = new Vector2(-0.52f, -0.36f),
            spawnRegionSize = new Vector2(0.5f, 0.18f),
            spawnIntervalMin = 0.20f,
            spawnIntervalMax = 0.34f,
            relativeOpposingSpeedMin = 0.16f,
            relativeOpposingSpeedMax = 0.29f,
            lifetimeMin = 0.88f,
            lifetimeMax = 1.25f,
            scaleRange = new Vector2(0.78f, 1.08f),
            maxAlpha = 0.84f,
            maxAliveCount = 4,
            sortingOrderOffset = -2
        };
    }

    private static CloudPlatformV2Visual.EmitterConfig CreateBottomConfig(Sprite[] sprites)
    {
        return new CloudPlatformV2Visual.EmitterConfig
        {
            displayName = "底部云团（Sprite 22~25）",
            gizmoColor = new Color(0.22f, 0.9f, 1f, 0.9f),
            sprites = sprites.Skip(22).Take(4).ToArray(),
            spawnRegionCenter = new Vector2(-0.18f, -0.62f),
            spawnRegionSize = new Vector2(1.12f, 0.12f),
            spawnIntervalMin = 0.15f,
            spawnIntervalMax = 0.27f,
            relativeOpposingSpeedMin = 0.24f,
            relativeOpposingSpeedMax = 0.42f,
            lifetimeMin = 0.72f,
            lifetimeMax = 1.08f,
            scaleRange = new Vector2(0.58f, 0.88f),
            maxAlpha = 0.68f,
            maxAliveCount = 5,
            sortingOrderOffset = -3
        };
    }

    private static CloudPlatformV2Visual.EmitterConfig CreateAmbientConfig(Sprite[] sprites)
    {
        return new CloudPlatformV2Visual.EmitterConfig
        {
            displayName = "环绕云气（Sprite 6~21）",
            gizmoColor = new Color(0.62f, 1f, 0.42f, 0.9f),
            sprites = sprites.Skip(6).Take(16).ToArray(),
            spawnRegionCenter = new Vector2(-0.08f, -0.37f),
            spawnRegionSize = new Vector2(1.38f, 0.42f),
            spawnIntervalMin = 0.10f,
            spawnIntervalMax = 0.19f,
            relativeOpposingSpeedMin = 0.13f,
            relativeOpposingSpeedMax = 0.31f,
            lifetimeMin = 0.76f,
            lifetimeMax = 1.18f,
            scaleRange = new Vector2(0.46f, 0.78f),
            maxAlpha = 0.72f,
            maxAliveCount = 8,
            sortingOrderOffset = -1
        };
    }

    private static Sprite[] LoadSprites()
    {
        var sprites = AssetDatabase.LoadAllAssetsAtPath(AtlasPath)
            .OfType<Sprite>()
            .OrderBy(sprite => int.Parse(sprite.name.Substring("CloudPlatformSprite_".Length)))
            .ToArray();
        if (sprites.Length != 26)
        {
            throw new InvalidOperationException($"Expected 26 sprites at '{AtlasPath}', found {sprites.Length}.");
        }

        return sprites;
    }
}
