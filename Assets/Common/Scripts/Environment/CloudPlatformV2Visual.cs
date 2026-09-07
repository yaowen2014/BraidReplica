using System;
using UnityEngine;
using UnityEngine.Serialization;

[DisallowMultipleComponent]
public sealed class CloudPlatformV2Visual : MonoBehaviour, IRewindable
{
    private const float PrewarmStepSeconds = 1f / 60f;

    public enum Facing
    {
        Right,
        Left
    }

    [Serializable]
    public sealed class EmitterConfig
    {
        public string displayName = "云气发射器";
        public Color gizmoColor = Color.cyan;
        public Sprite[] sprites = Array.Empty<Sprite>();
        public Vector2 spawnRegionCenter;
        public Vector2 spawnRegionSize = new Vector2(0.5f, 0.25f);
        [Min(0.01f)] public float spawnIntervalMin = 0.12f;
        [Min(0.01f)] public float spawnIntervalMax = 0.26f;
        [FormerlySerializedAs("localLeftSpeedMin")]
        [InspectorName("相对平台反向速度最小值")]
        [Tooltip("平台向右时云团相对平台向左；平台向左时云团相对平台向右。平台静止时沿本地左侧漂移。")]
        [Min(0.01f)] public float relativeOpposingSpeedMin = 0.25f;
        [FormerlySerializedAs("localLeftSpeedMax")]
        [InspectorName("相对平台反向速度最大值")]
        [Tooltip("平台向右时云团相对平台向左；平台向左时云团相对平台向右。平台静止时沿本地左侧漂移。")]
        [Min(0.01f)] public float relativeOpposingSpeedMax = 0.48f;
        [Min(0.01f)] public float lifetimeMin = 0.8f;
        [Min(0.01f)] public float lifetimeMax = 1.25f;
        public Vector2 scaleRange = new Vector2(0.65f, 1f);
        [Range(0f, 1f)] public float maxAlpha = 0.82f;
        [Min(1)] public int maxAliveCount = 5;
        public int sortingOrderOffset = -1;
    }

    private struct PieceState
    {
        public bool Active;
        public int SpriteIndex;
        public Vector2 LocalPosition;
        public float RelativeOpposingSpeed;
        public float Age;
        public float Lifetime;
        public float Scale;
    }

    private sealed class Piece
    {
        public SpriteRenderer Renderer;
        public PieceState State;
    }

    private struct EmitterSnapshot
    {
        public float NextSpawnIn;
        public uint RandomState;
        public PieceState[] Pieces;
    }

    private struct Snapshot
    {
        public EmitterSnapshot Middle;
        public EmitterSnapshot Bottom;
        public EmitterSnapshot Ambient;
    }

    private sealed class EmitterRuntime
    {
        public readonly string RuntimeName;
        public readonly EmitterConfig Config;
        public Piece[] Pieces = Array.Empty<Piece>();
        public float NextSpawnIn;
        public uint RandomState;

        public EmitterRuntime(string runtimeName, EmitterConfig config, uint seed)
        {
            RuntimeName = runtimeName;
            Config = config;
            RandomState = seed;
        }
    }

    [Header("平台引用")]
    [SerializeField] private CloudPlatform platform;
    [SerializeField] private SpriteRenderer[] fixedCloudRenderers = Array.Empty<SpriteRenderer>();

    [Header("云气朝向")]
    [Tooltip("右向是 Emitter 参数的编辑基准。左向时，所有 Emitter 生成位置和动态云气都会以 prefab 根节点的本地 x = 0 为轴水平镜像。")]
    [SerializeField] private Facing facing = Facing.Right;

    [Header("三组相对平台反向云气")]
    [SerializeField] private EmitterConfig middleEmitter = new EmitterConfig
    {
        displayName = "中部云团（Sprite 3~5）",
        gizmoColor = new Color(1f, 0.68f, 0.16f, 0.9f)
    };
    [SerializeField] private EmitterConfig bottomEmitter = new EmitterConfig
    {
        displayName = "底部云团（Sprite 22~25）",
        gizmoColor = new Color(0.22f, 0.9f, 1f, 0.9f)
    };
    [SerializeField] private EmitterConfig ambientEmitter = new EmitterConfig
    {
        displayName = "环绕云气（Sprite 6~21）",
        gizmoColor = new Color(0.62f, 1f, 0.42f, 0.9f)
    };
    [SerializeField] private int deterministicSeed = 19261;

    [Header("启动预热")]
    [Tooltip("启动时在同一帧内快速模拟 Emitter 已运行的秒数。设为 0 时保持从空白开始。")]
    [SerializeField, Min(0f)] private float startupPrewarmSeconds = 1f;

    private EmitterRuntime middleRuntime;
    private EmitterRuntime bottomRuntime;
    private EmitterRuntime ambientRuntime;
    private RewindBuffer<Snapshot> buffer;
    private bool registeredWithManager;
    private bool startupPrewarmApplied;

    public EmitterConfig MiddleEmitter => middleEmitter;
    public EmitterConfig BottomEmitter => bottomEmitter;
    public EmitterConfig AmbientEmitter => ambientEmitter;
    public Facing CurrentFacing => facing;

    private void Awake()
    {
        EnsureReferences();
        EnsureRuntimes();
        ApplyVisualState();
    }

    private void OnEnable()
    {
        EnsureReferences();
        EnsureRuntimes();
        TryRegisterWithRewindManager();
        ApplyVisualState();
    }

    private void Start()
    {
        ApplyStartupPrewarm();
    }

    private void OnDisable()
    {
        if (registeredWithManager && TimeRewindManager.Instance != null)
        {
            TimeRewindManager.Instance.Unregister(this);
        }

        registeredWithManager = false;
    }

    private void OnValidate()
    {
        NormalizeConfig(middleEmitter);
        NormalizeConfig(bottomEmitter);
        NormalizeConfig(ambientEmitter);
        startupPrewarmSeconds = Mathf.Max(0f, startupPrewarmSeconds);
    }

    private void Update()
    {
        EnsureReferences();
        EnsureRuntimes();
        TryRegisterWithRewindManager();

        if (!Application.isPlaying)
        {
            ApplyVisualState();
            return;
        }

        var manager = TimeRewindManager.Instance;
        if (manager != null && !manager.ShouldAdvanceWorldSimulation(this))
        {
            ApplyVisualState();
            return;
        }

        var deltaTime = Time.deltaTime;
        AdvanceEmitter(middleRuntime, deltaTime);
        AdvanceEmitter(bottomRuntime, deltaTime);
        AdvanceEmitter(ambientRuntime, deltaTime);
        ApplyVisualState();
    }

    public void Configure(
        CloudPlatform owner,
        SpriteRenderer[] fixedRenderers,
        EmitterConfig middle,
        EmitterConfig bottom,
        EmitterConfig ambient)
    {
        platform = owner;
        fixedCloudRenderers = fixedRenderers ?? Array.Empty<SpriteRenderer>();
        middleEmitter = middle ?? new EmitterConfig();
        bottomEmitter = bottom ?? new EmitterConfig();
        ambientEmitter = ambient ?? new EmitterConfig();
        middleRuntime = null;
        bottomRuntime = null;
        ambientRuntime = null;
        if (Application.isPlaying)
        {
            EnsureRuntimes();
            ApplyVisualState();
        }
    }

    /// <summary>
    /// Repairs only missing scene-object references without replacing artist-authored Inspector values.
    /// Editor builders should use this for an existing prefab instead of <see cref="Configure"/>.
    /// </summary>
    public void RepairMissingReferences(CloudPlatform owner, SpriteRenderer[] fixedRenderers)
    {
        if (platform == null)
        {
            platform = owner;
        }

        if (fixedCloudRenderers == null || fixedCloudRenderers.Length == 0)
        {
            fixedCloudRenderers = fixedRenderers ?? Array.Empty<SpriteRenderer>();
            return;
        }

        if (fixedRenderers == null)
        {
            return;
        }

        SpriteRenderer[] repairedReferences = null;
        var repairCount = Mathf.Min(fixedCloudRenderers.Length, fixedRenderers.Length);
        for (var index = 0; index < repairCount; index++)
        {
            if (fixedCloudRenderers[index] != null || fixedRenderers[index] == null)
            {
                continue;
            }

            repairedReferences ??= (SpriteRenderer[])fixedCloudRenderers.Clone();
            repairedReferences[index] = fixedRenderers[index];
        }

        if (repairedReferences != null)
        {
            fixedCloudRenderers = repairedReferences;
        }
    }

    public Rect GetSpawnRegion(int emitterIndex)
    {
        var config = GetConfig(emitterIndex);
        var center = ToFacingLocalPosition(config.spawnRegionCenter);
        return new Rect(center - config.spawnRegionSize * 0.5f, config.spawnRegionSize);
    }

    public void SetSpawnRegion(int emitterIndex, Rect region)
    {
        var config = GetConfig(emitterIndex);
        config.spawnRegionSize = new Vector2(Mathf.Max(0.01f, region.width), Mathf.Max(0.01f, region.height));
        config.spawnRegionCenter = FromFacingLocalPosition(region.center);
    }

    public void SetFacing(Facing value)
    {
        facing = value;
        ApplyVisualState();
    }

    public EmitterConfig GetEmitterConfig(int emitterIndex) => GetConfig(emitterIndex);

    public void CaptureSnapshot()
    {
        TryRegisterWithRewindManager();
        if (buffer == null)
        {
            return;
        }

        buffer.Push(new Snapshot
        {
            Middle = CaptureEmitter(middleRuntime),
            Bottom = CaptureEmitter(bottomRuntime),
            Ambient = CaptureEmitter(ambientRuntime)
        });
    }

    public void StepBackward()
    {
        if (buffer != null && buffer.TryStepBackward(out var snapshot))
        {
            ApplySnapshot(snapshot);
        }
    }

    public void StepForward()
    {
        if (buffer != null && buffer.TryStepForward(out var snapshot))
        {
            ApplySnapshot(snapshot);
        }
    }

    public void OnRewindStart()
    {
        ApplyVisualState();
    }

    public void OnRewindEnd()
    {
        ApplyVisualState();
    }

    private void EnsureReferences()
    {
        if (platform == null)
        {
            platform = GetComponent<CloudPlatform>();
        }
    }

    private void EnsureRuntimes()
    {
        if (middleRuntime == null)
        {
            middleRuntime = CreateRuntime("MiddleEmitterPieces", middleEmitter, 0xA341316Cu);
        }

        if (bottomRuntime == null)
        {
            bottomRuntime = CreateRuntime("BottomEmitterPieces", bottomEmitter, 0xC8013EA4u);
        }

        if (ambientRuntime == null)
        {
            ambientRuntime = CreateRuntime("AmbientEmitterPieces", ambientEmitter, 0xAD90777Du);
        }
    }

    private EmitterRuntime CreateRuntime(string runtimeName, EmitterConfig config, uint salt)
    {
        NormalizeConfig(config);
        var runtime = new EmitterRuntime(runtimeName, config, (uint)deterministicSeed ^ salt);
        runtime.Pieces = new Piece[config.maxAliveCount];
        for (var i = 0; i < runtime.Pieces.Length; i++)
        {
            var pieceObject = new GameObject($"{runtimeName}_{i + 1:00}");
            pieceObject.transform.SetParent(transform, false);
            var renderer = pieceObject.AddComponent<SpriteRenderer>();
            renderer.sortingOrder = config.sortingOrderOffset;
            renderer.enabled = false;
            runtime.Pieces[i] = new Piece { Renderer = renderer };
        }

        runtime.NextSpawnIn = 0f;
        return runtime;
    }

    private void TryRegisterWithRewindManager()
    {
        var manager = TimeRewindManager.Instance;
        if (manager == null)
        {
            return;
        }

        if (!registeredWithManager)
        {
            manager.Register(this);
            registeredWithManager = true;
        }

        if (buffer == null)
        {
            buffer = new RewindBuffer<Snapshot>(manager.BufferCapacity);
        }
    }

    private void AdvanceEmitter(EmitterRuntime runtime, float deltaTime)
    {
        if (runtime == null)
        {
            return;
        }

        runtime.NextSpawnIn -= deltaTime;
        if (runtime.NextSpawnIn <= 0f)
        {
            SpawnPiece(runtime);
            runtime.NextSpawnIn += NextRange(runtime, runtime.Config.spawnIntervalMin, runtime.Config.spawnIntervalMax);
        }

        for (var i = 0; i < runtime.Pieces.Length; i++)
        {
            var piece = runtime.Pieces[i];
            var state = piece.State;
            if (!state.Active)
            {
                continue;
            }

            state.Age += deltaTime;
            if (state.Age >= state.Lifetime)
            {
                state.Active = false;
            }
            else
            {
                // PieceState is stored in the right-facing authoring space. Convert the intended
                // local drift into that space so the rendered cloud always moves opposite the
                // platform in the actual, facing-adjusted local coordinates.
                state.LocalPosition += FromFacingLocalDirection(GetRelativeDriftDirection()) * state.RelativeOpposingSpeed * deltaTime;
            }

            piece.State = state;
        }
    }

    private void ApplyStartupPrewarm()
    {
        if (startupPrewarmApplied || !Application.isPlaying)
        {
            return;
        }

        startupPrewarmApplied = true;
        EnsureReferences();
        EnsureRuntimes();

        var remainingSeconds = startupPrewarmSeconds;
        while (remainingSeconds > 0f)
        {
            var stepSeconds = Mathf.Min(PrewarmStepSeconds, remainingSeconds);
            AdvanceEmitter(middleRuntime, stepSeconds);
            AdvanceEmitter(bottomRuntime, stepSeconds);
            AdvanceEmitter(ambientRuntime, stepSeconds);
            remainingSeconds -= stepSeconds;
        }

        ApplyVisualState();
    }

    private void SpawnPiece(EmitterRuntime runtime)
    {
        if (runtime.Config.sprites == null || runtime.Config.sprites.Length == 0)
        {
            return;
        }

        Piece selected = null;
        for (var i = 0; i < runtime.Pieces.Length; i++)
        {
            if (!runtime.Pieces[i].State.Active)
            {
                selected = runtime.Pieces[i];
                break;
            }
        }

        if (selected == null)
        {
            return;
        }

        var config = runtime.Config;
        var position = config.spawnRegionCenter + new Vector2(
            NextRange(runtime, -config.spawnRegionSize.x * 0.5f, config.spawnRegionSize.x * 0.5f),
            NextRange(runtime, -config.spawnRegionSize.y * 0.5f, config.spawnRegionSize.y * 0.5f));

        selected.State = new PieceState
        {
            Active = true,
            SpriteIndex = Mathf.Clamp(Mathf.FloorToInt(Next01(runtime) * config.sprites.Length), 0, config.sprites.Length - 1),
            LocalPosition = position,
            RelativeOpposingSpeed = NextRange(runtime, config.relativeOpposingSpeedMin, config.relativeOpposingSpeedMax),
            Age = 0f,
            Lifetime = NextRange(runtime, config.lifetimeMin, config.lifetimeMax),
            Scale = NextRange(runtime, config.scaleRange.x, config.scaleRange.y)
        };
    }

    private void ApplyVisualState()
    {
        var visible = platform == null || platform.IsActiveInTimeline;
        var alphaMultiplier = platform == null ? 1f : platform.CurrentVisualAlpha;
        ApplyFixedRenderers(visible, alphaMultiplier);
        ApplyEmitter(middleRuntime, visible, alphaMultiplier);
        ApplyEmitter(bottomRuntime, visible, alphaMultiplier);
        ApplyEmitter(ambientRuntime, visible, alphaMultiplier);
    }

    private Vector2 GetRelativeDriftDirection()
    {
        if (platform == null)
        {
            return Vector2.left;
        }

        // Convert the platform's world movement into this Prefab's local space. This keeps the
        // rule correct for rotated instances as well as the usual horizontal layout.
        var localHorizontalVelocity = transform.InverseTransformDirection(platform.CurrentVelocity).x;
        if (Mathf.Abs(localHorizontalVelocity) < 0.001f)
        {
            // Preserve the original stationary-platform cloud motion.
            return Vector2.left;
        }

        return localHorizontalVelocity > 0f ? Vector2.left : Vector2.right;
    }

    private Vector2 ToFacingLocalPosition(Vector2 rightFacingPosition)
    {
        return facing == Facing.Left
            ? new Vector2(-rightFacingPosition.x, rightFacingPosition.y)
            : rightFacingPosition;
    }

    private Vector2 FromFacingLocalPosition(Vector2 facingPosition)
    {
        return ToFacingLocalPosition(facingPosition);
    }

    private Vector2 FromFacingLocalDirection(Vector2 facingDirection)
    {
        return facing == Facing.Left
            ? new Vector2(-facingDirection.x, facingDirection.y)
            : facingDirection;
    }

    private void ApplyFixedRenderers(bool visible, float alphaMultiplier)
    {
        for (var i = 0; i < fixedCloudRenderers.Length; i++)
        {
            var renderer = fixedCloudRenderers[i];
            if (renderer == null)
            {
                continue;
            }

            var color = renderer.color;
            color.a = visible ? alphaMultiplier : 0f;
            renderer.color = color;
            renderer.enabled = visible;
        }
    }

    private void ApplyEmitter(EmitterRuntime runtime, bool visible, float alphaMultiplier)
    {
        if (runtime == null)
        {
            return;
        }

        var config = runtime.Config;
        for (var i = 0; i < runtime.Pieces.Length; i++)
        {
            var piece = runtime.Pieces[i];
            var state = piece.State;
            if (piece.Renderer == null || !state.Active || !visible || config.sprites == null || config.sprites.Length == 0)
            {
                if (piece.Renderer != null)
                {
                    piece.Renderer.enabled = false;
                }
                continue;
            }

            piece.Renderer.sprite = config.sprites[Mathf.Clamp(state.SpriteIndex, 0, config.sprites.Length - 1)];
            piece.Renderer.transform.localPosition = ToFacingLocalPosition(state.LocalPosition);
            piece.Renderer.transform.localScale = Vector3.one * state.Scale;
            piece.Renderer.sortingOrder = config.sortingOrderOffset;
            var normalizedAge = Mathf.Clamp01(state.Age / Mathf.Max(0.01f, state.Lifetime));
            var edgeFade = Mathf.Min(Mathf.Clamp01(normalizedAge / 0.16f), Mathf.Clamp01((1f - normalizedAge) / 0.28f));
            var color = Color.white;
            color.a = config.maxAlpha * edgeFade * alphaMultiplier;
            piece.Renderer.color = color;
            piece.Renderer.enabled = color.a > 0.001f;
        }
    }

    private static EmitterSnapshot CaptureEmitter(EmitterRuntime runtime)
    {
        if (runtime == null)
        {
            return default;
        }

        var pieces = new PieceState[runtime.Pieces.Length];
        for (var i = 0; i < runtime.Pieces.Length; i++)
        {
            pieces[i] = runtime.Pieces[i].State;
        }

        return new EmitterSnapshot
        {
            NextSpawnIn = runtime.NextSpawnIn,
            RandomState = runtime.RandomState,
            Pieces = pieces
        };
    }

    private void ApplySnapshot(in Snapshot snapshot)
    {
        ApplyEmitterSnapshot(middleRuntime, snapshot.Middle);
        ApplyEmitterSnapshot(bottomRuntime, snapshot.Bottom);
        ApplyEmitterSnapshot(ambientRuntime, snapshot.Ambient);
        ApplyVisualState();
    }

    private static void ApplyEmitterSnapshot(EmitterRuntime runtime, EmitterSnapshot snapshot)
    {
        if (runtime == null)
        {
            return;
        }

        runtime.NextSpawnIn = snapshot.NextSpawnIn;
        runtime.RandomState = snapshot.RandomState;
        for (var i = 0; i < runtime.Pieces.Length; i++)
        {
            runtime.Pieces[i].State = snapshot.Pieces != null && i < snapshot.Pieces.Length
                ? snapshot.Pieces[i]
                : default;
        }
    }

    private EmitterConfig GetConfig(int emitterIndex)
    {
        return emitterIndex switch
        {
            0 => middleEmitter,
            1 => bottomEmitter,
            2 => ambientEmitter,
            _ => throw new ArgumentOutOfRangeException(nameof(emitterIndex))
        };
    }

    private static float Next01(EmitterRuntime runtime)
    {
        var value = runtime.RandomState;
        value ^= value << 13;
        value ^= value >> 17;
        value ^= value << 5;
        runtime.RandomState = value == 0 ? 0x6D2B79F5u : value;
        return (runtime.RandomState & 0x00FFFFFFu) / 16777216f;
    }

    private static float NextRange(EmitterRuntime runtime, float min, float max)
    {
        if (max < min)
        {
            (min, max) = (max, min);
        }

        return Mathf.Lerp(min, max, Next01(runtime));
    }

    private static void NormalizeConfig(EmitterConfig config)
    {
        if (config == null)
        {
            return;
        }

        config.spawnRegionSize = new Vector2(Mathf.Max(0.01f, config.spawnRegionSize.x), Mathf.Max(0.01f, config.spawnRegionSize.y));
        config.spawnIntervalMin = Mathf.Max(0.01f, config.spawnIntervalMin);
        config.spawnIntervalMax = Mathf.Max(0.01f, config.spawnIntervalMax);
        config.relativeOpposingSpeedMin = Mathf.Max(0.01f, config.relativeOpposingSpeedMin);
        config.relativeOpposingSpeedMax = Mathf.Max(0.01f, config.relativeOpposingSpeedMax);
        config.lifetimeMin = Mathf.Max(0.01f, config.lifetimeMin);
        config.lifetimeMax = Mathf.Max(0.01f, config.lifetimeMax);
        config.scaleRange = new Vector2(Mathf.Max(0.01f, config.scaleRange.x), Mathf.Max(0.01f, config.scaleRange.y));
        config.maxAliveCount = Mathf.Max(1, config.maxAliveCount);
    }
}
