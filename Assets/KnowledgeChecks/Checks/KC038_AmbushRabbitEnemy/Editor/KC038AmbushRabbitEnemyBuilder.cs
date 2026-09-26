using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class KC038AmbushRabbitEnemyBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC038_AmbushRabbitEnemy";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string ScenePath = SceneDirectory + "/KC038_AmbushRabbitEnemy.unity";
    private const string PrefabDirectory = "Assets/Common/Prefabs/Characters";
    private const string PrefabPath = PrefabDirectory + "/AmbushRabbitEnemy.prefab";
    private const string GeneratedRoot = "Assets/Generated/AmbushRabbit";
    private const string ClipDirectory = GeneratedRoot + "/Clips";
    private const string ControllerPath = GeneratedRoot + "/AmbushRabbit.controller";
    private const string SpriteAssetPath = "Assets/Images/Character/AmbushRabbit/AmbushRabbitSprite.png";
    private const string ActionSfxDirectory = "Assets/Audios/Characters/AmbushRabbit";

    private const string HideClipPath = ClipDirectory + "/AmbushRabbit_Hide.anim";
    private const string ActivateClipPath = ClipDirectory + "/AmbushRabbit_Activate.anim";
    private const string IdleClipPath = ClipDirectory + "/AmbushRabbit_Idle.anim";
    private const string HorizontalJumpClipPath = ClipDirectory + "/AmbushRabbit_HorizontalJump.anim";
    private const string AttackWindupClipPath = ClipDirectory + "/AmbushRabbit_AttackWindup.anim";
    private const string AttackJumpClipPath = ClipDirectory + "/AmbushRabbit_AttackJump.anim";
    private const string AttackRecoveryClipPath = ClipDirectory + "/AmbushRabbit_AttackRecovery.anim";
    private const string DeadClipPath = ClipDirectory + "/AmbushRabbit_Dead.anim";

    private const string PlayerPrefabPath = "Assets/Common/Prefabs/Characters/Player.prefab";
    private const string SolidObstaclePrefabPath = "Assets/Common/Prefabs/Environment/SolidObstacle.prefab";
    private const string VariableWidthOneWayPlatformPrefabPath = "Assets/Common/Prefabs/Environment/OneWayPlatform.prefab";
    private const string VariableHeightLadderPrefabPath = "Assets/Common/Prefabs/Environment/Ladder.prefab";
    private const string TimeRewindManagerPrefabPath = "Assets/Common/Prefabs/Systems/TimeRewindManager.prefab";

    private static readonly string[] ActivateFrameNames =
    {
        "AmbushRabbitSprite_0",
        "AmbushRabbitSprite_1",
        "AmbushRabbitSprite_2",
        "AmbushRabbitSprite_3",
        "AmbushRabbitSprite_5",
        "AmbushRabbitSprite_7",
        "AmbushRabbitSprite_9",
        "AmbushRabbitSprite_11"
    };

    private static readonly string[] IdleFrameNames =
    {
        "AmbushRabbitSprite_18",
        "AmbushRabbitSprite_19",
        "AmbushRabbitSprite_20",
        "AmbushRabbitSprite_21",
        "AmbushRabbitSprite_22",
        "AmbushRabbitSprite_23",
        "AmbushRabbitSprite_24"
    };

    private static readonly string[] HorizontalJumpFrameNames =
    {
        "AmbushRabbitSprite_32",
        "AmbushRabbitSprite_33",
        "AmbushRabbitSprite_34",
        "AmbushRabbitSprite_35",
        "AmbushRabbitSprite_36",
        "AmbushRabbitSprite_37",
        "AmbushRabbitSprite_39"
    };

    private static readonly string[] AttackWindupFrameNames =
    {
        "AmbushRabbitSprite_40",
        "AmbushRabbitSprite_41"
    };

    private static readonly string[] AttackJumpFrameNames =
    {
        "AmbushRabbitSprite_42",
        "AmbushRabbitSprite_43",
        "AmbushRabbitSprite_44"
    };

    private static readonly string[] AttackRecoveryFrameNames =
    {
        "AmbushRabbitSprite_45",
        "AmbushRabbitSprite_46",
        "AmbushRabbitSprite_47"
    };

    [MenuItem("Tools/KC038/Build Or Rebuild Ambush Rabbit Enemy Validation Scene")]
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
        DeleteAssetIfExists(ClipDirectory + "/AmbushRabbit_SmallHorizontalJump.anim");
        var hideSprite = LoadSprite(ActivateFrameNames[0]);
        var deadSprite = LoadSprite(AttackRecoveryFrameNames[^1]);

        var hiddenClip = CreateOrUpdateStaticSpriteClip(HideClipPath, hideSprite);
        var activateClip = CreateOrUpdateSpriteSequenceClip(ActivateClipPath, LoadSprites(ActivateFrameNames), false);
        var idleClip = CreateOrUpdateSpriteSequenceClip(IdleClipPath, LoadSprites(IdleFrameNames), true);
        var horizontalJumpClip = CreateOrUpdateSpriteSequenceClip(HorizontalJumpClipPath, LoadSprites(HorizontalJumpFrameNames), false);
        var attackWindupClip = CreateOrUpdateSpriteSequenceClip(AttackWindupClipPath, LoadSprites(AttackWindupFrameNames), false);
        var attackJumpClip = CreateOrUpdateSpriteSequenceClip(AttackJumpClipPath, LoadSprites(AttackJumpFrameNames), false);
        var attackRecoveryClip = CreateOrUpdateSpriteSequenceClip(AttackRecoveryClipPath, LoadSprites(AttackRecoveryFrameNames), false);
        var deadClip = CreateOrUpdateStaticSpriteClip(DeadClipPath, deadSprite);

        return CreateOrUpdateAnimatorController(
            hiddenClip,
            activateClip,
            idleClip,
            horizontalJumpClip,
            attackWindupClip,
            attackJumpClip,
            attackRecoveryClip,
            deadClip);
    }

    private static GameObject BuildOrRebuildPrefab(RuntimeAnimatorController controller)
    {
        var enemyLayer = LayerMask.NameToLayer("Enemy");
        if (enemyLayer < 0)
        {
            throw new System.InvalidOperationException("The Enemy layer is required to build AmbushRabbitEnemy.");
        }

        var root = new GameObject("AmbushRabbitEnemy");
        root.layer = enemyLayer;
        var rootTransform = root.transform;

        var body = root.AddComponent<Rigidbody2D>();
        body.bodyType = RigidbodyType2D.Dynamic;
        body.gravityScale = 3f;
        body.constraints = RigidbodyConstraints2D.FreezeRotation;

        var bodyCollider = root.AddComponent<CircleCollider2D>();
        bodyCollider.radius = 0.28f;
        bodyCollider.offset = new Vector2(0f, -0.02f);
        bodyCollider.isTrigger = false;

        var animator = root.AddComponent<Animator>();
        animator.runtimeAnimatorController = controller;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

        var ambushRabbitEnemy = root.AddComponent<AmbushRabbitEnemy>();
        var animationDriver = root.AddComponent<AmbushRabbitAnimationDriver>();

        var audioSource = root.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.loop = false;
        SpatialSfxAudio.Apply(audioSource);

        var visual = new GameObject("Visual");
        visual.layer = root.layer;
        visual.transform.SetParent(rootTransform, false);
        visual.transform.localPosition = new Vector3(0f, 0f, 0f);
        var visualRenderer = visual.AddComponent<SpriteRenderer>();
        visualRenderer.sprite = LoadSprite(ActivateFrameNames[0]);
        visualRenderer.sortingOrder = 2;

        var detectionZone = new GameObject("DetectionZone");
        detectionZone.layer = root.layer;
        detectionZone.transform.SetParent(rootTransform, false);
        detectionZone.transform.localPosition = Vector3.zero;
        var detectionCollider = detectionZone.AddComponent<CircleCollider2D>();
        detectionCollider.isTrigger = true;
        detectionCollider.radius = 2.4f;

        var rabbitSerialized = new SerializedObject(ambushRabbitEnemy);
        rabbitSerialized.FindProperty("detectionRadius").floatValue = 2.4f;
        rabbitSerialized.FindProperty("activateAnimationDuration").floatValue = 0.65f;
        rabbitSerialized.FindProperty("verticalDistanceThreshold").floatValue = 1.5f;
        rabbitSerialized.FindProperty("horizontalAlignThreshold").floatValue = 0.55f;
        rabbitSerialized.FindProperty("attackVerticalThreshold").floatValue = 1.25f;
        rabbitSerialized.FindProperty("attackHorizontalThreshold").floatValue = 1.35f;
        rabbitSerialized.FindProperty("horizontalJumpVelocityX").floatValue = 4.4f;
        rabbitSerialized.FindProperty("horizontalJumpVelocityY").floatValue = 3.3f;
        rabbitSerialized.FindProperty("smallJumpVelocityX").floatValue = 2.2f;
        rabbitSerialized.FindProperty("smallJumpVelocityY").floatValue = 2.6f;
        rabbitSerialized.FindProperty("attackJumpVelocityX").floatValue = 5.1f;
        rabbitSerialized.FindProperty("attackJumpVelocityY").floatValue = 4.6f;
        rabbitSerialized.FindProperty("attackPreDelay").floatValue = 0.35f;
        rabbitSerialized.FindProperty("attackRecoveryTime").floatValue = 0.45f;
        rabbitSerialized.FindProperty("attackCooldown").floatValue = 0.55f;
        rabbitSerialized.FindProperty("groundCheckDistance").floatValue = 0.12f;
        rabbitSerialized.FindProperty("groundedContactBottomTolerance").floatValue = 0.05f;
        rabbitSerialized.FindProperty("groundedJumpExitGraceTime").floatValue = 0.05f;
        rabbitSerialized.FindProperty("groundedDecisionLockDuration").floatValue = 0.1f;
        rabbitSerialized.FindProperty("enableGroundingDebugLogs").boolValue = false;
        rabbitSerialized.FindProperty("deathLaunchHorizontalSpeed").floatValue = 2f;
        rabbitSerialized.FindProperty("deathLaunchVerticalSpeed").floatValue = 4.5f;
        rabbitSerialized.FindProperty("activeGravityScale").floatValue = 3f;
        rabbitSerialized.FindProperty("activeConstraints").intValue = (int)RigidbodyConstraints2D.FreezeRotation;
        rabbitSerialized.FindProperty("body").objectReferenceValue = body;
        rabbitSerialized.FindProperty("bodyCollider").objectReferenceValue = bodyCollider;
        rabbitSerialized.FindProperty("spriteRenderer").objectReferenceValue = visualRenderer;
        rabbitSerialized.FindProperty("detectionZone").objectReferenceValue = detectionCollider;
        rabbitSerialized.FindProperty("audioSource").objectReferenceValue = audioSource;
        AssignActionClips(rabbitSerialized.FindProperty("attackClips"), "mimic_attack");
        AssignActionClips(rabbitSerialized.FindProperty("deathClips"), "mimic_dying");
        // #252: the leap clips belong to the attack lunge, so the field is named attackJumpClips.
        AssignActionClips(rabbitSerialized.FindProperty("attackJumpClips"), "mimic_leap");
        AssignActionClips(rabbitSerialized.FindProperty("smallHopClips"), "mimic_small_hop");
        rabbitSerialized.ApplyModifiedPropertiesWithoutUndo();

        var driverSerialized = new SerializedObject(animationDriver);
        driverSerialized.FindProperty("ambushRabbitEnemy").objectReferenceValue = ambushRabbitEnemy;
        driverSerialized.FindProperty("animator").objectReferenceValue = animator;
        driverSerialized.ApplyModifiedPropertiesWithoutUndo();

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        Object.DestroyImmediate(root);
        NormalizePrefabColliderSetup();
        return prefab;
    }

    private static void NormalizePrefabColliderSetup()
    {
        var prefabRoot = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            var bodyCollider = prefabRoot.GetComponent<CircleCollider2D>();
            if (bodyCollider != null)
            {
                bodyCollider.isTrigger = false;
                bodyCollider.offset = new Vector2(0f, -0.02f);
                bodyCollider.radius = 0.28f;
                EditorUtility.SetDirty(bodyCollider);
            }

            var detectionTransform = prefabRoot.transform.Find("DetectionZone");
            var detectionCollider = detectionTransform != null ? detectionTransform.GetComponent<CircleCollider2D>() : null;
            if (detectionCollider != null)
            {
                detectionCollider.isTrigger = true;
                detectionCollider.offset = Vector2.zero;
                detectionCollider.radius = 2.4f;
                EditorUtility.SetDirty(detectionCollider);
            }

            PrefabUtility.SaveAsPrefabAsset(prefabRoot, PrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(prefabRoot);
        }
    }

    private static void BuildOrRebuildScene(GameObject rabbitPrefab)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC038_AmbushRabbitEnemy";

        CreateMainCamera(-22f, 36f);
        Camera.main.transform.position = new Vector3(-13f, -0.06f, -10f);
        PrefabUtility.InstantiatePrefab(LoadPrefab(TimeRewindManagerPrefabPath));

        var player = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(PlayerPrefabPath));
        player.name = "Player";
        player.transform.position = new Vector3(-19.21f, -2.03f, 0f);
        ConfigureCameraTarget(player);

        CreateGround("Ground_Left", new Vector3(-7f, -3f, 0f), new Vector3(30f, 1f, 1f));
        CreateGround("Left_Boundary", new Vector3(-22f, -0.2f, 0f), new Vector3(1f, 8f, 1f));
        CreateGround("Right_Boundary", new Vector3(7.62f, 0.15f, 0f), new Vector3(1f, 8f, 1f));

        CreateRabbit(
            rabbitPrefab,
            "Rabbit_Activate",
            new Vector3(-11.81f, -2.16f, 0f),
            activeGravityScale: 1f,
            smallJumpVelocityX: 0.6f,
            smallJumpVelocityY: 0.6f,
            horizontalJumpVelocityX: 2f,
            horizontalJumpVelocityY: 0.6f);
        CreateVariableWidthOneWayPlatform("VariableWidthOneWayPlatform", new Vector3(-15.11757f, 0.18340325f, 0f), 30);
        CreateVariableHeightLadder("VariableHeightLadder", new Vector3(-16.98f, -2.65f, 0f), 12);

        EditorSceneManager.SaveScene(scene, ScenePath);
    }

    private static AnimationClip CreateOrUpdateStaticSpriteClip(string assetPath, Sprite sprite)
    {
        var clip = LoadOrCreateClip(assetPath);
        ResetClipCurves(clip);
        clip.frameRate = 12f;
        clip.wrapMode = WrapMode.Once;

        AnimationUtility.SetObjectReferenceCurve(clip, CreateSpriteBinding("Visual"), new[]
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

    private static AnimationClip CreateOrUpdateSpriteSequenceClip(string assetPath, IReadOnlyList<Sprite> frames, bool loopTime)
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

        AnimationUtility.SetObjectReferenceCurve(clip, CreateSpriteBinding("Visual"), keyframes);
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

    private static EditorCurveBinding CreateSpriteBinding(string path)
    {
        return new EditorCurveBinding
        {
            path = path,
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
        AnimationClip activateClip,
        AnimationClip idleClip,
        AnimationClip horizontalJumpClip,
        AnimationClip attackWindupClip,
        AnimationClip attackJumpClip,
        AnimationClip attackRecoveryClip,
        AnimationClip deadClip)
    {
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (controller == null)
        {
            controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
        }

        var stateMachine = controller.layers[0].stateMachine;
        ClearParameters(controller);
        ClearStateMachine(stateMachine);

        var hiddenState = stateMachine.AddState("Hidden");
        hiddenState.motion = hiddenClip;

        var activateState = stateMachine.AddState("Activate");
        activateState.motion = activateClip;

        var idleState = stateMachine.AddState("Idle");
        idleState.motion = idleClip;

        var horizontalJumpState = stateMachine.AddState("HorizontalJump");
        horizontalJumpState.motion = horizontalJumpClip;

        var attackWindupState = stateMachine.AddState("AttackWindup");
        attackWindupState.motion = attackWindupClip;

        var attackJumpState = stateMachine.AddState("AttackJump");
        attackJumpState.motion = attackJumpClip;

        var attackRecoveryState = stateMachine.AddState("AttackRecovery");
        attackRecoveryState.motion = attackRecoveryClip;

        var deadState = stateMachine.AddState("Dead");
        deadState.motion = deadClip;

        stateMachine.defaultState = hiddenState;
        EditorUtility.SetDirty(controller);
        return controller;
    }

    private static void ClearParameters(AnimatorController controller)
    {
        foreach (var parameter in controller.parameters.ToArray())
        {
            controller.RemoveParameter(parameter);
        }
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
            Object.DestroyImmediate(childStateMachine.stateMachine, true);
        }

        foreach (var childState in stateMachine.states.ToArray())
        {
            stateMachine.RemoveState(childState.state);
            Object.DestroyImmediate(childState.state, true);
        }
    }

    private static void DeleteAssetIfExists(string path)
    {
        if (AssetDatabase.LoadAssetAtPath<Object>(path) != null)
        {
            AssetDatabase.DeleteAsset(path);
        }
    }

    private static GameObject CreateRabbit(
        GameObject prefab,
        string name,
        Vector3 position,
        float activeGravityScale,
        float smallJumpVelocityX,
        float smallJumpVelocityY,
        float horizontalJumpVelocityX,
        float horizontalJumpVelocityY)
    {
        var rabbit = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        rabbit.name = name;
        rabbit.transform.position = position;
        var enemy = rabbit.GetComponent<AmbushRabbitEnemy>();
        var serializedEnemy = new SerializedObject(enemy);
        serializedEnemy.FindProperty("activeGravityScale").floatValue = activeGravityScale;
        serializedEnemy.FindProperty("smallJumpVelocityX").floatValue = smallJumpVelocityX;
        serializedEnemy.FindProperty("smallJumpVelocityY").floatValue = smallJumpVelocityY;
        serializedEnemy.FindProperty("horizontalJumpVelocityX").floatValue = horizontalJumpVelocityX;
        serializedEnemy.FindProperty("horizontalJumpVelocityY").floatValue = horizontalJumpVelocityY;
        serializedEnemy.ApplyModifiedPropertiesWithoutUndo();
        return rabbit;
    }

    private static void CreateGround(string name, Vector3 position, Vector3 scale)
    {
        var ground = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(SolidObstaclePrefabPath));
        ground.name = name;
        ground.transform.position = position;
        ground.transform.localScale = scale;
    }

    private static void CreateVariableWidthOneWayPlatform(string name, Vector3 position, int width)
    {
        var platform = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(VariableWidthOneWayPlatformPrefabPath));
        platform.name = name;
        platform.transform.position = position;

        var variablePlatform = platform.GetComponent<VariableWidthOneWayPlatform>();
        var serializedPlatform = new SerializedObject(variablePlatform);
        serializedPlatform.FindProperty("width").intValue = width;
        serializedPlatform.ApplyModifiedPropertiesWithoutUndo();
        variablePlatform.Rebuild();
    }

    private static void CreateVariableHeightLadder(string name, Vector3 position, int height)
    {
        var ladder = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(VariableHeightLadderPrefabPath));
        ladder.name = name;
        ladder.transform.position = position;

        var variableLadder = ladder.GetComponent<VariableHeightLadder>();
        var serializedLadder = new SerializedObject(variableLadder);
        serializedLadder.FindProperty("height").intValue = height;
        serializedLadder.ApplyModifiedPropertiesWithoutUndo();
        variableLadder.Rebuild();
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
        var sprite = AssetDatabase.LoadAllAssetsAtPath(SpriteAssetPath)
            .OfType<Sprite>()
            .FirstOrDefault(item => item.name == name);
        if (sprite == null)
        {
            throw new FileNotFoundException($"Missing sprite named '{name}'.");
        }

        return sprite;
    }

    private static List<Sprite> LoadSprites(IEnumerable<string> names)
    {
        return names.Select(LoadSprite).ToList();
    }

    private static void CreateMainCamera(float leftBoundaryX, float rightBoundaryX)
    {
        var cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        cameraObject.transform.position = new Vector3(7f, 0f, -10f);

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

    /// <summary>
    /// Assigns every action clip under <see cref="ActionSfxDirectory"/> whose file name starts with
    /// <paramref name="fileNamePrefix"/> (sorted by name), so the rebuilt prefab always carries the
    /// current ambush rabbit action audio.
    /// </summary>
    private static void AssignActionClips(SerializedProperty property, string fileNamePrefix)
    {
        if (property == null)
        {
            throw new System.InvalidOperationException(
                $"AmbushRabbitEnemy has no serialized property for prefix '{fileNamePrefix}'.");
        }

        var clipPaths = AssetDatabase.FindAssets("t:AudioClip", new[] { ActionSfxDirectory })
            .Select(AssetDatabase.GUIDToAssetPath)
            .Where(path => System.IO.Path.GetFileName(path)
                .StartsWith(fileNamePrefix, System.StringComparison.OrdinalIgnoreCase))
            .OrderBy(path => path, System.StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (clipPaths.Length == 0)
        {
            throw new System.InvalidOperationException(
                $"No ambush rabbit action clip starting with '{fileNamePrefix}' was found under {ActionSfxDirectory}.");
        }

        property.arraySize = clipPaths.Length;
        for (var i = 0; i < clipPaths.Length; i++)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(clipPaths[i]);
            if (clip == null)
            {
                throw new System.InvalidOperationException($"Failed to load ambush rabbit action clip at {clipPaths[i]}.");
            }

            property.GetArrayElementAtIndex(i).objectReferenceValue = clip;
        }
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
