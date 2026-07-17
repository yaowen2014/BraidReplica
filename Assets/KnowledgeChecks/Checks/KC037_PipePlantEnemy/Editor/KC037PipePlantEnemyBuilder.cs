using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class KC037PipePlantEnemyBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC037_PipePlantEnemy";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string ScenePath = SceneDirectory + "/KC037_PipePlantEnemy.unity";
    private const string PrefabDirectory = "Assets/Common/Prefabs/Environment";
    private const string PrefabPath = PrefabDirectory + "/PipePlantEnemy.prefab";
    private const string GeneratedRoot = "Assets/Generated/ChomperPlant";
    private const string ClipDirectory = GeneratedRoot + "/Clips";
    private const string HiddenClipPath = ClipDirectory + "/ChomperPlantHidden.anim";
    private const string EmergeClipPath = ClipDirectory + "/ChomperPlantEmerge.anim";
    private const string ExposedClipPath = ClipDirectory + "/ChomperPlantExposed.anim";
    private const string ControllerPath = GeneratedRoot + "/ChomperPlant.controller";

    private const string PlayerPrefabPath = "Assets/Common/Prefabs/Characters/Player.prefab";
    private const string EnemyPrefabPath = "Assets/Common/Prefabs/Characters/PatrolEnemy.prefab";
    private const string SolidObstaclePrefabPath = "Assets/Common/Prefabs/Environment/SolidObstacle.prefab";
    private const string TimeRewindManagerPrefabPath = "Assets/Common/Prefabs/Systems/TimeRewindManager.prefab";
    private const string DeviceSpriteAssetPath = "Assets/Images/Environment/DeviceSprite.png";
    private const string ChomperSpriteAssetPath = "Assets/Images/Environment/ChomperPlant/ChomperPlantSprite.png";

    [MenuItem("Tools/KC037/Build Or Rebuild Pipe Plant Enemy Assets")]
    public static void BuildOrRebuild()
    {
        EnsureDirectories();
        var controller = BuildOrRebuildAnimationAssets();
        var prefab = BuildOrRebuildPrefab(controller);
        BuildOrRebuildScene(prefab);
        EnsureSceneInBuildSettings();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }

    private static void EnsureDirectories()
    {
        Directory.CreateDirectory(CheckRoot);
        Directory.CreateDirectory(SceneDirectory);
        Directory.CreateDirectory(PrefabDirectory);
        Directory.CreateDirectory(GeneratedRoot);
        Directory.CreateDirectory(ClipDirectory);
    }

    private static RuntimeAnimatorController BuildOrRebuildAnimationAssets()
    {
        var frames = LoadPlantFrames();
        if (frames.Count == 0)
        {
            throw new FileNotFoundException("Missing chomper plant animation frames.");
        }

        var hiddenClip = CreateOrUpdateStaticSpriteClip(HiddenClipPath, frames.First());
        var emergeClip = CreateOrUpdateSpriteSequenceClip(EmergeClipPath, frames, true);
        var exposedClip = CreateOrUpdateStaticSpriteClip(ExposedClipPath, frames.Last());
        return CreateOrUpdateAnimatorController(hiddenClip, emergeClip, exposedClip);
    }

    private static GameObject BuildOrRebuildPrefab(RuntimeAnimatorController controller)
    {
        var root = new GameObject("PipePlantEnemy");
        var rootTransform = root.transform;

        var body = root.AddComponent<Rigidbody2D>();
        body.bodyType = RigidbodyType2D.Kinematic;
        body.gravityScale = 0f;

        var surfaceCollider = root.AddComponent<BoxCollider2D>();
        surfaceCollider.size = new Vector2(0.82f, 0.44f);
        surfaceCollider.offset = new Vector2(0f, -0.16f);

        var deadlySurface = root.AddComponent<DeadlySurface>();
        var pipePlantEnemy = root.AddComponent<PipePlantEnemy>();

        var backPipe = CreateChildSprite(rootTransform, "BackPipe", LoadSprite("DeviceSprite_49"), new Vector3(0f, 0f, 0f), 1);
        var plantRoot = new GameObject("PlantRoot").transform;
        plantRoot.SetParent(rootTransform, false);
        plantRoot.localPosition = new Vector3(0f, -0.42f, 0f);

        var plantVisual = CreateChildSprite(plantRoot, "PlantVisual", LoadSprite("ChomperPlantSprite_0"), Vector3.zero, 2);
        plantVisual.transform.localScale = new Vector3(0.92f, 0.92f, 1f);
        var plantAnimator = plantVisual.gameObject.AddComponent<Animator>();
        plantAnimator.runtimeAnimatorController = controller;
        plantAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

        var frontPipe = CreateChildSprite(rootTransform, "FrontPipe", LoadSprite("DeviceSprite_46"), new Vector3(0f, 0.02f, 0f), 3);
        ConfigureFrontPipeObstacle(frontPipe);

        var killZoneObject = new GameObject("KillZone");
        killZoneObject.transform.SetParent(plantRoot, false);
        killZoneObject.transform.localPosition = new Vector3(0f, 0.18f, 0f);
        var killZoneCollider = killZoneObject.AddComponent<BoxCollider2D>();
        killZoneCollider.isTrigger = true;
        killZoneCollider.size = new Vector2(0.44f, 0.7f);
        killZoneCollider.enabled = false;

        var deadlySerialized = new SerializedObject(deadlySurface);
        deadlySerialized.FindProperty("killZone").objectReferenceValue = killZoneCollider;
        deadlySerialized.FindProperty("surfaceCollider").objectReferenceValue = surfaceCollider;
        deadlySerialized.FindProperty("visualRenderer").objectReferenceValue = frontPipe;
        deadlySerialized.ApplyModifiedPropertiesWithoutUndo();

        var plantSerialized = new SerializedObject(pipePlantEnemy);
        plantSerialized.FindProperty("hiddenDuration").floatValue = 1.25f;
        plantSerialized.FindProperty("emergeSpeed").floatValue = 1.6f;
        plantSerialized.FindProperty("emergeAnimationLoops").intValue = 3;
        plantSerialized.FindProperty("exposedDuration").floatValue = 1f;
        plantSerialized.FindProperty("retractSpeed").floatValue = 1.8f;
        plantSerialized.FindProperty("exposedHeight").floatValue = 0.92f;
        plantSerialized.FindProperty("startPhaseOffset").floatValue = 0f;
        plantSerialized.FindProperty("plantRoot").objectReferenceValue = plantRoot;
        plantSerialized.FindProperty("plantRenderer").objectReferenceValue = plantVisual;
        plantSerialized.FindProperty("plantAnimator").objectReferenceValue = plantAnimator;
        plantSerialized.FindProperty("killZone").objectReferenceValue = killZoneCollider;
        plantSerialized.ApplyModifiedPropertiesWithoutUndo();

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        Object.DestroyImmediate(root);
        return prefab;
    }

    private static void BuildOrRebuildScene(GameObject pipePlantPrefab)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC037_PipePlantEnemy";

        CreateMainCamera(-18f, 30f);
        PrefabUtility.InstantiatePrefab(LoadPrefab(TimeRewindManagerPrefabPath));

        var player = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(PlayerPrefabPath));
        player.name = "Player";
        player.transform.position = new Vector3(-14f, -1.45f, 0f);
        ConfigureCameraTarget(player);

        CreateGround("Ground_Main", new Vector3(6f, -3f, 0f), new Vector3(48f, 1f, 1f));
        CreateGround("Left_Boundary", new Vector3(-18f, -0.25f, 0f), new Vector3(1f, 8f, 1f));
        CreateGround("Right_Boundary", new Vector3(30f, -0.25f, 0f), new Vector3(1f, 8f, 1f));
        CreateGround("Stomp_Platform", new Vector3(-1.5f, 0.9f, 0f), new Vector3(2.6f, 0.5f, 1f));
        CreateGround("Enemy_Walk_Pad", new Vector3(15f, -1.2f, 0f), new Vector3(7f, 0.5f, 1f));

        CreatePipePlant(pipePlantPrefab, "PipePlant_Default", new Vector3(-6f, -2.05f, 0f), 0f, "DeviceSprite_46", "DeviceSprite_49");
        CreatePipePlant(pipePlantPrefab, "PipePlant_Offset", new Vector3(4f, -2.05f, 0f), 1.3f, "DeviceSprite_47", "DeviceSprite_50");
        CreatePipePlant(pipePlantPrefab, "PipePlant_EnemyLane", new Vector3(15f, -2.05f, 0f), 0.55f, "DeviceSprite_48", "DeviceSprite_51");
        CreatePipePlant(pipePlantPrefab, "PipePlant_Variant", new Vector3(24f, -2.05f, 0f), 1.9f, "DeviceSprite_52", "DeviceSprite_49");

        CreateEnemy("Enemy_Target", new Vector3(11.5f, -2.05f, 0f), 1.2f, EnemyPatrol.HorizontalDirection.Right, EnemyPatrol.PlatformEdgeBehavior.TurnBack);

        EditorSceneManager.SaveScene(scene, ScenePath);
    }

    private static GameObject CreatePipePlant(GameObject prefab, string name, Vector3 position, float startPhaseOffset, string frontSpriteName, string backSpriteName)
    {
        var pipePlant = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        pipePlant.name = name;
        pipePlant.transform.position = position;

        var pipePlantEnemy = pipePlant.GetComponent<PipePlantEnemy>();
        if (pipePlantEnemy != null)
        {
            var serialized = new SerializedObject(pipePlantEnemy);
            serialized.FindProperty("startPhaseOffset").floatValue = startPhaseOffset;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        var backRenderer = pipePlant.transform.Find("BackPipe")?.GetComponent<SpriteRenderer>();
        var frontRenderer = pipePlant.transform.Find("FrontPipe")?.GetComponent<SpriteRenderer>();
        if (backRenderer != null)
        {
            backRenderer.sprite = LoadSprite(backSpriteName);
        }

        if (frontRenderer != null)
        {
            frontRenderer.sprite = LoadSprite(frontSpriteName);
            SyncFrontPipeCollider(frontRenderer);
        }

        return pipePlant;
    }

    private static AnimationClip CreateOrUpdateStaticSpriteClip(string assetPath, Sprite sprite)
    {
        var clip = LoadOrCreateClip(assetPath);
        ResetClipCurves(clip);
        clip.frameRate = 12f;
        clip.wrapMode = WrapMode.Once;

        AnimationUtility.SetObjectReferenceCurve(clip, CreateSpriteBinding(), new[]
        {
            new ObjectReferenceKeyframe
            {
                time = 0f,
                value = sprite
            }
        });

        ApplyLoopTime(clip, false);
        EditorUtility.SetDirty(clip);
        return clip;
    }

    private static AnimationClip CreateOrUpdateSpriteSequenceClip(string assetPath, IReadOnlyList<Sprite> frames, bool loopTime = false)
    {
        var clip = LoadOrCreateClip(assetPath);
        ResetClipCurves(clip);
        clip.frameRate = 12f;
        clip.wrapMode = WrapMode.Once;

        var keyframes = new ObjectReferenceKeyframe[frames.Count];
        for (var i = 0; i < frames.Count; i++)
        {
            keyframes[i] = new ObjectReferenceKeyframe
            {
                time = i / clip.frameRate,
                value = frames[i]
            };
        }

        AnimationUtility.SetObjectReferenceCurve(clip, CreateSpriteBinding(), keyframes);
        ApplyLoopTime(clip, loopTime);
        EditorUtility.SetDirty(clip);
        return clip;
    }

    private static AnimationClip LoadOrCreateClip(string assetPath)
    {
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(assetPath);
        if (clip != null)
        {
            return clip;
        }

        clip = new AnimationClip();
        AssetDatabase.CreateAsset(clip, assetPath);
        return clip;
    }

    private static void ResetClipCurves(AnimationClip clip)
    {
        foreach (var binding in AnimationUtility.GetCurveBindings(clip))
        {
            AnimationUtility.SetEditorCurve(clip, binding, null);
        }

        foreach (var binding in AnimationUtility.GetObjectReferenceCurveBindings(clip))
        {
            AnimationUtility.SetObjectReferenceCurve(clip, binding, null);
        }
    }

    private static EditorCurveBinding CreateSpriteBinding()
    {
        return new EditorCurveBinding
        {
            path = string.Empty,
            type = typeof(SpriteRenderer),
            propertyName = "m_Sprite"
        };
    }

    private static void ApplyLoopTime(AnimationClip clip, bool loopTime)
    {
        var serializedClip = new SerializedObject(clip);
        serializedClip.FindProperty("m_AnimationClipSettings.m_LoopTime").boolValue = loopTime;
        serializedClip.ApplyModifiedPropertiesWithoutUndo();
    }

    private static RuntimeAnimatorController CreateOrUpdateAnimatorController(
        AnimationClip hiddenClip,
        AnimationClip emergeClip,
        AnimationClip exposedClip)
    {
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (controller == null)
        {
            controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
        }

        var stateMachine = controller.layers[0].stateMachine;
        ClearStateMachine(stateMachine);

        var hiddenState = stateMachine.AddState("Hidden");
        hiddenState.motion = hiddenClip;

        var emergeState = stateMachine.AddState("Emerge");
        emergeState.motion = emergeClip;

        var exposedState = stateMachine.AddState("Exposed");
        exposedState.motion = exposedClip;

        stateMachine.defaultState = hiddenState;

        EditorUtility.SetDirty(controller);
        return controller;
    }

    private static void ClearStateMachine(AnimatorStateMachine stateMachine)
    {
        foreach (var transition in stateMachine.anyStateTransitions.ToArray())
        {
            stateMachine.RemoveAnyStateTransition(transition);
        }

        foreach (var transition in stateMachine.entryTransitions.ToArray())
        {
            stateMachine.RemoveEntryTransition(transition);
        }

        foreach (var childStateMachine in stateMachine.stateMachines.ToArray())
        {
            stateMachine.RemoveStateMachine(childStateMachine.stateMachine);
        }

        foreach (var childState in stateMachine.states.ToArray())
        {
            stateMachine.RemoveState(childState.state);
        }
    }

    private static EnemyPatrol CreateEnemy(
        string name,
        Vector3 position,
        float moveSpeed,
        EnemyPatrol.HorizontalDirection facingDirection,
        EnemyPatrol.PlatformEdgeBehavior edgeBehavior)
    {
        var enemyObject = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(EnemyPrefabPath));
        enemyObject.name = name;
        enemyObject.transform.position = position;

        var enemy = enemyObject.GetComponent<EnemyPatrol>();
        if (enemy == null)
        {
            return null;
        }

        var serializedEnemy = new SerializedObject(enemy);
        serializedEnemy.FindProperty("moveSpeed").floatValue = moveSpeed;
        serializedEnemy.FindProperty("platformEdgeBehavior").enumValueIndex = (int)edgeBehavior;
        serializedEnemy.FindProperty("facingDirection").enumValueIndex =
            facingDirection == EnemyPatrol.HorizontalDirection.Left ? 0 : 1;
        serializedEnemy.ApplyModifiedPropertiesWithoutUndo();
        return enemy;
    }

    private static void CreateGround(string name, Vector3 position, Vector3 scale)
    {
        var ground = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(SolidObstaclePrefabPath));
        ground.name = name;
        ground.transform.position = position;
        ground.transform.localScale = scale;
    }

    private static SpriteRenderer CreateChildSprite(Transform parent, string name, Sprite sprite, Vector3 localPosition, int sortingOrder)
    {
        var child = new GameObject(name);
        child.transform.SetParent(parent, false);
        child.transform.localPosition = localPosition;
        var renderer = child.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.sortingOrder = sortingOrder;
        return renderer;
    }

    private static void ConfigureFrontPipeObstacle(SpriteRenderer frontPipe)
    {
        frontPipe.gameObject.AddComponent<SolidObstacleMarker>();
        var frontPipeCollider = frontPipe.gameObject.AddComponent<BoxCollider2D>();
        frontPipeCollider.isTrigger = false;
        SyncFrontPipeCollider(frontPipe);
    }

    private static void SyncFrontPipeCollider(SpriteRenderer frontPipe)
    {
        if (frontPipe == null || frontPipe.sprite == null)
        {
            return;
        }

        var frontPipeCollider = frontPipe.GetComponent<BoxCollider2D>();
        if (frontPipeCollider == null)
        {
            return;
        }

        var spriteBounds = frontPipe.sprite.bounds;
        frontPipeCollider.offset = spriteBounds.center;
        frontPipeCollider.size = spriteBounds.size;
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

    private static Sprite LoadSprite(string name)
    {
        var sprite = AssetDatabase.LoadAllAssetsAtPath(DeviceSpriteAssetPath)
            .OfType<Sprite>()
            .FirstOrDefault(item => item.name == name);
        if (sprite == null)
        {
            sprite = AssetDatabase.LoadAllAssetsAtPath(ChomperSpriteAssetPath)
                .OfType<Sprite>()
                .FirstOrDefault(item => item.name == name);
        }

        if (sprite == null)
        {
            throw new FileNotFoundException($"Missing sprite named '{name}'.");
        }

        return sprite;
    }

    private static List<Sprite> LoadPlantFrames()
    {
        return AssetDatabase.LoadAllAssetsAtPath(ChomperSpriteAssetPath)
            .OfType<Sprite>()
            .Where(sprite => sprite.name.StartsWith("ChomperPlantSprite_"))
            .OrderBy(sprite => sprite.name)
            .ToList();
    }

    private static void CreateMainCamera(float leftBoundaryX, float rightBoundaryX)
    {
        var cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        cameraObject.transform.position = new Vector3(6f, 0f, -10f);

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
}
