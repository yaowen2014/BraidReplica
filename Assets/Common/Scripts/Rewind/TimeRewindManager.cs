using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

[DefaultExecutionOrder(-1000)]
public sealed class TimeRewindManager : MonoBehaviour
{
    private readonly struct ColliderPair : System.IEquatable<ColliderPair>
    {
        public ColliderPair(Collider2D first, Collider2D second)
        {
            First = first;
            Second = second;
        }

        public Collider2D First { get; }
        public Collider2D Second { get; }

        public bool Equals(ColliderPair other)
        {
            return (First == other.First && Second == other.Second) ||
                   (First == other.Second && Second == other.First);
        }

        public override bool Equals(object obj) => obj is ColliderPair other && Equals(other);

        public override int GetHashCode()
        {
            var firstId = First != null ? First.GetInstanceID() : 0;
            var secondId = Second != null ? Second.GetInstanceID() : 0;
            return firstId <= secondId ? firstId * 397 ^ secondId : secondId * 397 ^ firstId;
        }
    }

    private const int DefaultTimeSpeed = -1;
    private const Key IncreaseTimeSpeedKey = Key.W;
    private const Key DecreaseTimeSpeedKey = Key.S;

    private static readonly int[] TimeSpeedSteps =
    {
        -8,
        -4,
        -2,
        -1,
        0,
        1,
        2,
        4,
        8
    };

    [SerializeField, Min(0f), Tooltip("Rewind history budget in MiB. History is reclaimed oldest-first once the retained channel payload exceeds it (0 = no limit).")]
    private float rewindMemoryBudgetMiB = 128f;
    [SerializeField, Min(0.5f), Tooltip("How long the in-game notice stays visible after history starts being reclaimed.")]
    private float memoryLimitNoticeSeconds = 6f;
    [SerializeField, TextArea, Tooltip("Player-facing notice shown once per level when rewind memory reaches the budget.")]
    private string memoryLimitNoticeMessage = "回溯内存已达上限，最旧的历史开始被丢弃。\n建议退出本关重新进入，即可恢复从关卡开头起的完整回溯。";
    [SerializeField] private Key rewindKey = Key.LeftShift;
    [SerializeField] private Key alternateRewindKey = Key.RightShift;
    [SerializeField, Min(0.01f)] private float overlayFadeInDuration = 0.2f;
    [SerializeField, Min(0.01f)] private float overlayFadeOutDuration = 0.2f;
    [SerializeField, Min(0.01f)] private float rewindVisualFadeInDuration = 0.16f;
    [SerializeField, Min(0.01f)] private float rewindVisualFadeOutDuration = 0.24f;
    [SerializeField, Min(0f)] private float playerRewindMovementEpsilon = 0.0001f;
    [SerializeField, Min(1)] private int keyframeIntervalFrames = 120;

    private readonly List<long> timelineFrameIds = new();
    private readonly RewindHistoryStore historyStore = new();
    private readonly RewindEntityRegistry entityRegistry = new();
    private readonly RewindStateWriter globalStateWriter = new();
    private readonly List<RewindEntity> globalEntityScratch = new();
    private readonly List<RewindEntitySnapshot> globalKeyframeScratch = new();
    private readonly List<RewindEntityDifference> globalDifferenceScratch = new();
    private readonly List<RewindChannelState> globalChannelScratch = new();
    private readonly List<RewindChannelState> globalChangedChannelScratch = new();
    private readonly List<RewindEntityLifecycleChange> globalLifecycleScratch = new();
    private readonly HashSet<long> globalSegmentEntityIds = new();
    private readonly HashSet<long> globalSegmentExistingEntityIds = new();
    private readonly HashSet<long> globalLiveEntityIds = new();
    private readonly HashSet<long> globalCurrentEntityIds = new();
    // A malformed historical recipe can be visited on every rewind physics
    // step. Report it once per entity instead of flooding the Console.
    private readonly HashSet<long> reportedUnmaterializableEntityIds = new();
    private readonly List<long> globalRelationTargetScratch = new();
    private readonly HashSet<ColliderPair> rewindPhysicsIgnorePairs = new();
    // Tracks enter-style contacts between restored world geometry and objects
    // that deliberately continue in normal time. This is intentionally kept
    // separate from Physics2D's contact cache because rewind bodies are not
    // simulated while their frame state is being restored.
    private readonly HashSet<ColliderPair> rewindToImmuneCollisionPairs = new();
    private readonly HashSet<ColliderPair> rewindToImmuneCollisionPairsScratch = new();
    private readonly List<Collider2D> rewindToImmuneSourceColliderScratch = new();
    private readonly Collider2D[] rewindToImmuneOverlapResults = new Collider2D[32];
    private readonly Dictionary<long, List<RewindChannelState>> globalSegmentBaselines = new();

    private CanvasGroup overlayCanvasGroup;
    private Image overlayImage;
    private Text overlayText;
    private CanvasGroup memoryNoticeGroup;
    private Text memoryNoticeText;
    private float memoryNoticeRemainingSeconds;
    private bool memoryLimitNoticeShown;
    private int reclaimedFrameCount;
    private long lastReclaimedPayloadBytes;
    private bool isRewinding;
    private bool isDeathFreezeActive;
    private bool isPlayerStationaryDuringRewind;
    private int currentTimeSpeed;
    private float rewindOverlayIntensity;
    private float rewindDistortionIntensity;
    private int currentTimelineFrameIndex = -1;
    private long nextTimelineFrameId;
    private long globalKeyframeFrameId = -1;
    private bool forceGlobalKeyframeOnNextCapture;
    private PlayerController player;

    public static TimeRewindManager Instance { get; private set; }

    public bool IsRewinding => isRewinding;
    public bool IsDeathFreezeActive => isDeathFreezeActive;
    public bool IsWorldSimulationPaused => isRewinding || isDeathFreezeActive;
    public bool IsNormalTimeFlowActive => !IsWorldSimulationPaused;
    public bool IsTimeControlActive => IsWorldSimulationPaused;
    public int CurrentTimeSpeed => currentTimeSpeed;
    public float RewindOverlayIntensity => rewindOverlayIntensity;
    public float RewindVisualIntensity => rewindDistortionIntensity;
    public bool IsPlayerStationaryDuringRewind => isRewinding && isPlayerStationaryDuringRewind;
    /// <summary>Rewind history budget in bytes (0 = unlimited; history is reclaimed oldest-first past it).</summary>
    public long RewindMemoryBudgetBytes => (long)(Mathf.Max(0f, rewindMemoryBudgetMiB) * 1024d * 1024d);
    /// <summary>Channel payload bytes currently retained by the rewind history.</summary>
    public long RetainedPayloadBytes => historyStore.GlobalTimeline.RetainedPayloadBytes;
    /// <summary>Frames dropped so far because the history exceeded the memory budget.</summary>
    public int ReclaimedFrameCount => reclaimedFrameCount;
    /// <summary>Retained payload bytes at the moment of the most recent reclaim.</summary>
    public long LastReclaimedPayloadBytes => lastReclaimedPayloadBytes;
    /// <summary>True once the in-game memory notice has been shown for this level.</summary>
    public bool MemoryLimitNoticeShown => memoryLimitNoticeShown;
    public int KeyframeIntervalFrames => Mathf.Max(1, keyframeIntervalFrames);
    public RewindHistoryStore HistoryStore => historyStore;
    public RewindEntityRegistry EntityRegistry => entityRegistry;
    public long CurrentTimelineFrameId => currentTimelineFrameIndex >= 0 && currentTimelineFrameIndex < timelineFrameIds.Count
        ? timelineFrameIds[currentTimelineFrameIndex]
        : -1;
    public long OldestTimelineFrameId => timelineFrameIds.Count > 0 ? timelineFrameIds[0] : -1;
    // Objects spawned after this physics capture become visible in this next frame.
    public long NextTimelineFrameId => nextTimelineFrameId;
    public bool IsRewindingFor(Component component) => isRewinding && !ShouldIgnoreDuringTimeControl(component);

    /// <summary>
    /// Copies the retained, actually captured timeline frame IDs in chronological
    /// order. The destination is caller-owned so diagnostics cannot mutate the
    /// manager's branch-authoritative frame list.
    /// </summary>
    public void CopyRetainedTimelineFrameIds(List<long> destination)
    {
        if (destination == null)
        {
            throw new ArgumentNullException(nameof(destination));
        }

        destination.Clear();
        destination.AddRange(timelineFrameIds);
    }

    /// <summary>Exposes detached global history data for read-only diagnostics.</summary>
    public bool TryInspectGlobalFrame(long frameId, out RewindFrameInspection inspection)
    {
        // The compact global timeline stores only keyframes and changed
        // channels. Its segment resolver can therefore form a baseline view
        // for an arbitrary numeric frame ID inside a segment. The manager's
        // frame list is the authoritative record of frames that were actually
        // captured and remains the source of truth after a branch truncation.
        if (!timelineFrameIds.Contains(frameId))
        {
            inspection = null;
            return false;
        }

        return historyStore.TryInspectGlobalFrame(frameId, out inspection);
    }

    /// <summary>
    /// Materializes one retained global frame without stepping through adjacent
    /// frames. Intended for diagnostics and deterministic validation tools.
    /// </summary>
    public bool TryRestoreGlobalFrame(long frameId)
    {
        var targetFrameIndex = timelineFrameIds.IndexOf(frameId);
        if (targetFrameIndex < 0 || !historyStore.GlobalTimeline.TryResolveFrame(frameId, out _))
        {
            return false;
        }

        SetRewinding(true);
        currentTimelineFrameIndex = targetFrameIndex;
        RestoreTimelineFrame(frameId);
        return true;
    }
    public bool ShouldAdvanceWorldSimulation(Component component)
    {
        if (isDeathFreezeActive)
        {
            return false;
        }

        return !isRewinding || ShouldIgnoreDuringTimeControl(component);
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        EnsureDeathFreezeController();
        EnsureOverlayUI();
        UpdateRewindVisualState(immediate: true);
        UpdateOverlayVisuals();
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
            RewindFullscreenVisualState.Reset();
        }
    }

    private void Start()
    {
        RegisterSceneEntities();
    }

    /// <summary>
    /// Registers a logical GameObject identity for the centralized rewind model.
    /// </summary>
    public long RegisterEntity(RewindEntity entity)
    {
        return entityRegistry.Register(entity);
    }

    public bool UnregisterEntity(RewindEntity entity)
    {
        return entityRegistry.Unregister(entity);
    }

    public void RegisterEntityFactory(string factoryKey, IRewindEntityFactory factory)
    {
        entityRegistry.RegisterFactory(factoryKey, factory);
    }

    private void Update()
    {
        EnsureOverlayUI();

        var keyboard = Keyboard.current;
        var shouldRewind = keyboard != null &&
            ((keyboard[rewindKey]?.isPressed ?? false) || (keyboard[alternateRewindKey]?.isPressed ?? false));

        SetRewinding(shouldRewind);
        if (isRewinding && keyboard != null)
        {
            HandleTimeSpeedInput(keyboard);
        }

        UpdateRewindVisualState();
        UpdateOverlayVisuals();
        UpdateMemoryNotice();
    }

    private void OnValidate()
    {
        rewindMemoryBudgetMiB = Mathf.Max(0f, rewindMemoryBudgetMiB);
        memoryLimitNoticeSeconds = Mathf.Max(0.5f, memoryLimitNoticeSeconds);
        if (rewindMemoryBudgetMiB <= 0f)
        {
            Debug.LogWarning(
                $"[TimeRewind] {name}: rewindMemoryBudgetMiB = 0，回溯历史没有上限，会一直增长直到内存耗尽。",
                this);
        }
    }

    public void SetRewinding(bool shouldRewind)
    {
        if (shouldRewind == isRewinding)
        {
            return;
        }

        if (shouldRewind)
        {
            EnsurePlayerReference();
            player?.RefreshRewindImmunitySupportSurface();
        }

        isRewinding = shouldRewind;
        currentTimeSpeed = isRewinding ? DefaultTimeSpeed : 0;
        // Wait for the first rewind simulation step to confirm that the player did not move.
        // This prevents a one-frame distortion flash when rewind begins by restoring a new position.
        isPlayerStationaryDuringRewind = false;

        if (isRewinding)
        {
            SetGlobalRigidbodyTimeControlState(true);
            NotifyGlobalTimeControlListeners(started: true);
        }
        else
        {
            ClearRewindPhysicsIgnorePairs();
            SetGlobalRigidbodyTimeControlState(false);
            NotifyGlobalTimeControlListeners(started: false);
            rewindToImmuneCollisionPairs.Clear();
        }

        UpdateOverlayVisuals();
    }

    public void SetDeathFreezeActive(bool shouldFreeze)
    {
        if (shouldFreeze == isDeathFreezeActive)
        {
            return;
        }

        isDeathFreezeActive = shouldFreeze;
        if (isDeathFreezeActive && !isRewinding)
        {
            currentTimeSpeed = 0;
        }

        UpdateOverlayVisuals();
    }

    private void FixedUpdate()
    {
        if (isRewinding)
        {
            ApplyTimeControlStep();
            return;
        }

        if (isDeathFreezeActive)
        {
            return;
        }

        if (currentTimelineFrameIndex < timelineFrameIds.Count - 1)
        {
            timelineFrameIds.RemoveRange(
                currentTimelineFrameIndex + 1,
                timelineFrameIds.Count - currentTimelineFrameIndex - 1);
            historyStore.DiscardAfter(timelineFrameIds[currentTimelineFrameIndex]);
            // A new branch starts with a fresh global baseline. This avoids
            // retaining in-memory baseline bookkeeping for entities that only
            // existed in discarded future lifecycle records.
            forceGlobalKeyframeOnNextCapture = true;
            globalSegmentEntityIds.Clear();
            globalSegmentExistingEntityIds.Clear();
            globalSegmentBaselines.Clear();
        }

        var frameId = nextTimelineFrameId++;
        RewindTimelineFrameContext.BeginCapture(frameId);
        historyStore.BeginCaptureFrame(frameId);

        CaptureGlobalStateFrame(frameId);

        timelineFrameIds.Add(frameId);
        TrimHistoryToMemoryBudget();

        currentTimelineFrameIndex = timelineFrameIds.Count - 1;
    }

    /// <summary>
    /// Reclaims the oldest keyframe segments while the retained payload exceeds the memory budget
    /// (batch down to 90% of the budget so the move cost is amortised), then keeps the frame list
    /// and the history store in sync. At least <see cref="KeyframeIntervalFrames"/> × 2 frames are
    /// always retained so rewind keeps working.
    /// </summary>
    private void TrimHistoryToMemoryBudget()
    {
        var budgetBytes = RewindMemoryBudgetBytes;
        if (budgetBytes <= 0L)
        {
            return;
        }

        var timeline = historyStore.GlobalTimeline;
        if (timeline.RetainedPayloadBytes <= budgetBytes)
        {
            return;
        }

        var minimumRetainedFrames = Mathf.Max(2, KeyframeIntervalFrames * 2);
        if (timelineFrameIds.Count <= minimumRetainedFrames)
        {
            return;
        }

        var targetBytes = (long)(budgetBytes * 0.9d);
        var newOldestFrameId = timeline.TrimToBytes(targetBytes);
        if (newOldestFrameId < 0L)
        {
            return;
        }

        var removeCount = timelineFrameIds.IndexOf(newOldestFrameId);
        if (removeCount < 0)
        {
            // The retained list and the segment list disagree (should not happen): find the first
            // retained frame id that the timeline still knows about instead of guessing.
            for (var index = 0; index < timelineFrameIds.Count; index++)
            {
                if (timelineFrameIds[index] >= newOldestFrameId)
                {
                    removeCount = index;
                    break;
                }
            }
        }

        removeCount = Mathf.Min(removeCount, timelineFrameIds.Count - minimumRetainedFrames);
        if (removeCount <= 0)
        {
            return;
        }

        var oldestAfterTrim = timelineFrameIds[removeCount];
        timelineFrameIds.RemoveRange(0, removeCount);
        historyStore.PruneBefore(oldestAfterTrim);
        globalKeyframeFrameId = timeline.NewestKeyframeFrameId;
        reclaimedFrameCount += removeCount;
        lastReclaimedPayloadBytes = timeline.RetainedPayloadBytes;
        ShowMemoryLimitNoticeOnce();
    }

    private void RegisterSceneEntities()
    {
        var entities = FindObjectsByType<RewindEntity>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (var i = 0; i < entities.Length; i++)
        {
            var entity = entities[i];
            if (entity != null && !entityRegistry.TryGetEntity(entity.EntityId, out _))
            {
                entityRegistry.Register(entity);
            }
        }
    }

    private void ApplyTimeControlStep()
    {
        var playerMovedDuringStep = false;
        var checkedPlayerPosition = TryGetPlayerPosition(out _);

        if (currentTimeSpeed == 0)
        {
            ProcessRewindToImmuneCollisions();
            UpdatePlayerRewindMotionState(checkedPlayerPosition, playerMovedDuringStep);
            return;
        }

        var steps = Mathf.Abs(currentTimeSpeed);
        var direction = currentTimeSpeed < 0 ? -1 : 1;
        for (var stepIndex = 0; stepIndex < steps; stepIndex++)
        {
            if (direction < 0)
            {
                if (currentTimelineFrameIndex <= 0)
                {
                    currentTimeSpeed = 0;
                    break;
                }

                currentTimelineFrameIndex--;
                RestoreTimelineFrameAndCheckPlayerMovement(
                    timelineFrameIds[currentTimelineFrameIndex],
                    ref checkedPlayerPosition,
                    ref playerMovedDuringStep);
                continue;
            }

            if (currentTimelineFrameIndex >= timelineFrameIds.Count - 1)
            {
                currentTimeSpeed = 0;
                break;
            }

            currentTimelineFrameIndex++;
            RestoreTimelineFrameAndCheckPlayerMovement(
                timelineFrameIds[currentTimelineFrameIndex],
                ref checkedPlayerPosition,
                ref playerMovedDuringStep);
        }

        UpdatePlayerRewindMotionState(checkedPlayerPosition, playerMovedDuringStep);
    }

    private void RestoreTimelineFrameAndCheckPlayerMovement(
        long frameId,
        ref bool checkedPlayerPosition,
        ref bool playerMovedDuringStep)
    {
        var hasPlayerPositionBeforeRestore = TryGetPlayerPosition(out var playerPositionBeforeRestore);
        RestoreTimelineFrame(frameId);
        var hasPlayerPositionAfterRestore = TryGetPlayerPosition(out var playerPositionAfterRestore);

        checkedPlayerPosition |= hasPlayerPositionBeforeRestore && hasPlayerPositionAfterRestore;
        if (hasPlayerPositionBeforeRestore && hasPlayerPositionAfterRestore)
        {
            var movementThresholdSquared = playerRewindMovementEpsilon * playerRewindMovementEpsilon;
            playerMovedDuringStep |= (playerPositionAfterRestore - playerPositionBeforeRestore).sqrMagnitude > movementThresholdSquared;
        }
    }

    private void UpdatePlayerRewindMotionState(bool checkedPlayerPosition, bool playerMovedDuringStep)
    {
        // No player position is available until a scene has spawned its player. In that case,
        // do not enable the visual effect because the stationary condition cannot be verified.
        isPlayerStationaryDuringRewind = checkedPlayerPosition && !playerMovedDuringStep;
    }

    private bool TryGetPlayerPosition(out Vector3 position)
    {
        if (player == null)
        {
            player = FindFirstObjectByType<PlayerController>();
        }

        if (player == null || !player.gameObject.activeInHierarchy)
        {
            position = default;
            return false;
        }

        position = player.transform.position;
        return true;
    }

    private void HandleTimeSpeedInput(Keyboard keyboard)
    {
        // #251：回溯倍速同样接受方向键，W/↑ 加速、S/↓ 减速（映射见 KeyBindings）。
        if (KeyBindings.WasPressedThisFrame(keyboard, IncreaseTimeSpeedKey))
        {
            SetTimeSpeed(GetAdjacentTimeSpeed(currentTimeSpeed, 1));
        }

        if (KeyBindings.WasPressedThisFrame(keyboard, DecreaseTimeSpeedKey))
        {
            SetTimeSpeed(GetAdjacentTimeSpeed(currentTimeSpeed, -1));
        }
    }

    private void SetTimeSpeed(int requestedSpeed)
    {
        if (requestedSpeed > 0 && !HasFutureFrames())
        {
            requestedSpeed = 0;
        }

        currentTimeSpeed = requestedSpeed;
    }

    private static int GetAdjacentTimeSpeed(int currentSpeed, int direction)
    {
        for (var i = 0; i < TimeSpeedSteps.Length; i++)
        {
            if (TimeSpeedSteps[i] != currentSpeed)
            {
                continue;
            }

            var nextIndex = Mathf.Clamp(i + Mathf.Clamp(direction, -1, 1), 0, TimeSpeedSteps.Length - 1);
            return TimeSpeedSteps[nextIndex];
        }

        return DefaultTimeSpeed;
    }

    private bool HasFutureFrames()
    {
        return currentTimelineFrameIndex >= 0 && currentTimelineFrameIndex < timelineFrameIds.Count - 1;
    }

    private void RestoreTimelineFrame(long frameId)
    {
        var restoreStartedAt = Time.realtimeSinceStartupAsDouble;
        RewindTimelineFrameContext.BeginRestore(frameId);
        RestoreGlobalEntityLifecycle(frameId);
        RestoreGlobalFrameworkChannels(frameId);
        ResolveGlobalEntityReferences();
        RebuildGlobalPhysicsIgnoreRelations();
        SynchronizeGlobalDerivedState();
        ProcessRewindToImmuneCollisions();
        historyStore.RecordRestoreDuration((Time.realtimeSinceStartupAsDouble - restoreStartedAt) * 1000d);
    }

    /// <summary>
    /// Captures opt-in RewindEntity state into a shared global frame record.
    /// Difference records deliberately contain absolute values for that exact
    /// frame; a restore therefore never replays an arbitrary delta chain.
    /// </summary>
    private void CaptureGlobalStateFrame(long frameId)
    {
        entityRegistry.CopyLiveEntities(globalEntityScratch);
        // An empty live set can still contain meaningful destruction events
        // for entities that existed in this keyframe segment. Do not skip the
        // difference capture in that case, or the final destroyed object could
        // never be reconstructed by rewind.
        if (globalEntityScratch.Count == 0 && historyStore.GlobalTimeline.SegmentCount == 0)
        {
            return;
        }

        var timeline = historyStore.GlobalTimeline;
        var isKeyframe = forceGlobalKeyframeOnNextCapture || timeline.SegmentCount == 0 ||
            frameId - globalKeyframeFrameId >= KeyframeIntervalFrames;
        if (isKeyframe)
        {
            globalKeyframeScratch.Clear();
            globalSegmentEntityIds.Clear();
            globalSegmentBaselines.Clear();
            globalSegmentExistingEntityIds.Clear();
            for (var i = 0; i < globalEntityScratch.Count; i++)
            {
                var entity = globalEntityScratch[i];
                if (ShouldAlwaysIgnore(entity) || !TryCaptureEntityChannels(entity, globalChannelScratch))
                {
                    continue;
                }

                globalKeyframeScratch.Add(new RewindEntitySnapshot(
                    entity.EntityId,
                    isExist: entity.gameObject.activeSelf,
                    entity,
                    GetCaptureRebuildRecipe(entity),
                    globalChannelScratch));
                globalSegmentEntityIds.Add(entity.EntityId);
                globalSegmentBaselines.Add(entity.EntityId, CloneChannels(globalChannelScratch));
                if (entity.gameObject.activeSelf)
                {
                    globalSegmentExistingEntityIds.Add(entity.EntityId);
                }
            }

            if (globalKeyframeScratch.Count == 0)
            {
                return;
            }

            timeline.CaptureKeyframe(frameId, globalKeyframeScratch);
            globalKeyframeFrameId = frameId;
            forceGlobalKeyframeOnNextCapture = false;
            return;
        }

        globalDifferenceScratch.Clear();
        globalLifecycleScratch.Clear();
        globalLiveEntityIds.Clear();
        globalCurrentEntityIds.Clear();
        for (var i = 0; i < globalEntityScratch.Count; i++)
        {
            var entity = globalEntityScratch[i];
            if (ShouldAlwaysIgnore(entity))
            {
                continue;
            }

            globalLiveEntityIds.Add(entity.EntityId);
            if (!entity.gameObject.activeSelf || !TryCaptureEntityChannels(entity, globalChannelScratch))
            {
                continue;
            }

            globalCurrentEntityIds.Add(entity.EntityId);
            if (!globalSegmentEntityIds.Contains(entity.EntityId))
            {
                // The keyframe stores a deliberately absent baseline for a
                // runtime-created entity. Its creation frame then turns the
                // entity on and supplies the creation-complete channel values.
                timeline.AddCreatedEntityBaseline(new RewindEntitySnapshot(
                    entity.EntityId,
                    isExist: true,
                    entity,
                    GetCaptureRebuildRecipe(entity),
                    globalChannelScratch));
                globalSegmentEntityIds.Add(entity.EntityId);
                globalSegmentBaselines.Add(entity.EntityId, CloneChannels(globalChannelScratch));
                globalLifecycleScratch.Add(new RewindEntityLifecycleChange(
                    frameId, entity.EntityId, RewindEntityLifecycleKind.Created));
                globalSegmentExistingEntityIds.Add(entity.EntityId);
            }
            else if (!globalSegmentExistingEntityIds.Contains(entity.EntityId))
            {
                globalLifecycleScratch.Add(new RewindEntityLifecycleChange(
                    frameId, entity.EntityId, RewindEntityLifecycleKind.Created));
                globalSegmentExistingEntityIds.Add(entity.EntityId);
            }

            var baselineChannels = globalSegmentBaselines[entity.EntityId];
            CollectChannelsDifferentFromBaseline(globalChannelScratch, baselineChannels, globalChangedChannelScratch);
            if (globalChangedChannelScratch.Count > 0)
            {
                // The stored values are absolute relative to the keyframe:
                // target restoration only merges this frame with its baseline.
                globalDifferenceScratch.Add(new RewindEntityDifference(entity.EntityId, globalChangedChannelScratch));
            }
        }

        foreach (var entityId in globalSegmentEntityIds)
        {
            if (!globalSegmentExistingEntityIds.Contains(entityId) || globalCurrentEntityIds.Contains(entityId))
            {
                continue;
            }

            globalLifecycleScratch.Add(new RewindEntityLifecycleChange(
                frameId,
                entityId,
                globalLiveEntityIds.Contains(entityId)
                    ? RewindEntityLifecycleKind.Deactivated
                    : RewindEntityLifecycleKind.Destroyed));
            globalSegmentExistingEntityIds.Remove(entityId);
        }

        if (globalDifferenceScratch.Count > 0 || globalLifecycleScratch.Count > 0)
        {
            timeline.CaptureDifference(frameId, globalDifferenceScratch, globalLifecycleScratch);
        }
    }

    private bool TryCaptureEntityChannels(RewindEntity entity, List<RewindChannelState> destination)
    {
        destination.Clear();
        if (entity == null || !entity.IsBound)
        {
            return false;
        }

        var components = entity.GetComponents<MonoBehaviour>();
        for (var i = 0; i < components.Length; i++)
        {
            if (components[i] is not IRewindEntityStateChannel channel)
            {
                continue;
            }

            globalStateWriter.Reset();
            channel.WriteFullState(globalStateWriter);
            var payload = new byte[globalStateWriter.Length];
            System.Buffer.BlockCopy(globalStateWriter.Buffer, 0, payload, 0, payload.Length);
            destination.Add(new RewindChannelState(channel.ChannelId, channel.Version, payload));
        }

        return destination.Count > 0;
    }

    private static RebuildRecipe GetCaptureRebuildRecipe(RewindEntity entity)
    {
        var recipe = entity.RebuildRecipe;
        // Scene-bound entities are resolved by an explicit key, never by the
        // transient GameObjectRef retained in a history segment. Existing
        // recipes take precedence so a scene object can still explicitly opt
        // into a factory-owned reconstruction path.
        if (entity.IsSceneBound && string.IsNullOrWhiteSpace(recipe.AssetOrSceneBindingKey) &&
            !string.IsNullOrWhiteSpace(entity.SceneBindingKey))
        {
            return new RebuildRecipe(
                recipe.FactoryKey,
                entity.SceneBindingKey,
                recipe.GeneratorEntityId,
                recipe.ParentEntityId,
                recipe.SpawnSequence,
                recipe.InitializationKey);
        }

        return recipe;
    }

    private static List<RewindChannelState> CloneChannels(IReadOnlyList<RewindChannelState> source)
    {
        var clone = new List<RewindChannelState>(source.Count);
        for (var i = 0; i < source.Count; i++)
        {
            clone.Add(source[i].Clone());
        }

        return clone;
    }

    private static void CollectChannelsDifferentFromBaseline(
        IReadOnlyList<RewindChannelState> current,
        IReadOnlyList<RewindChannelState> baseline,
        List<RewindChannelState> destination)
    {
        destination.Clear();
        for (var currentIndex = 0; currentIndex < current.Count; currentIndex++)
        {
            var currentChannel = current[currentIndex];
            RewindChannelState baselineChannel = null;
            for (var baselineIndex = 0; baselineIndex < baseline.Count; baselineIndex++)
            {
                if (baseline[baselineIndex].ChannelId == currentChannel.ChannelId)
                {
                    baselineChannel = baseline[baselineIndex];
                    break;
                }
            }

            if (baselineChannel == null || baselineChannel.Version != currentChannel.Version ||
                !PayloadsEqual(baselineChannel.Payload, currentChannel.Payload))
            {
                destination.Add(currentChannel);
            }
        }
    }

    private static bool PayloadsEqual(byte[] first, byte[] second)
    {
        if (ReferenceEquals(first, second))
        {
            return true;
        }

        if (first == null || second == null || first.Length != second.Length)
        {
            return false;
        }

        for (var i = 0; i < first.Length; i++)
        {
            if (first[i] != second[i])
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Ensures the target frame's logical entity set exists before any channel
    /// payload is applied. Historical disappearance is represented by an
    /// inactive instance during rewind; normal gameplay may still destroy its
    /// instance, in which case the registered factory materializes a new one.
    /// </summary>
    private void RestoreGlobalEntityLifecycle(long frameId)
    {
        if (!historyStore.GlobalTimeline.TryResolveFrame(frameId, out var resolvedFrame))
        {
            return;
        }

        // First materialize every required object. Parent links can then be
        // resolved even when both parent and child were reconstructed.
        for (var i = 0; i < resolvedFrame.Entities.Count; i++)
        {
            var state = resolvedFrame.Entities[i];
            if (state.IsExist)
            {
                EnsureEntityMaterialized(state);
            }
        }

        for (var i = 0; i < resolvedFrame.Entities.Count; i++)
        {
            var state = resolvedFrame.Entities[i];
            if (state.IsExist)
            {
                ActivateResolvedEntity(state);
            }
            else if (entityRegistry.TryGetEntity(state.EntityId, out var entity) && entity.gameObject.activeSelf)
            {
                ReleaseResolvedEntity(state, entity);
            }
        }
    }

    /// <summary>
    /// Returns a historically absent runtime entity to the factory that owns
    /// its allocation. Factories may implement this as a simple deactivation
    /// or return the instance to an object pool. Scene-bound entities have no
    /// factory ownership and are only deactivated.
    /// </summary>
    private void ReleaseResolvedEntity(RewindResolvedEntityState state, RewindEntity entity)
    {
        if (entity == null)
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(state.RebuildRecipe.FactoryKey) &&
            entityRegistry.TryGetFactory(state.RebuildRecipe.FactoryKey, out var factory))
        {
            factory.Release(entity);
            return;
        }

        entity.gameObject.SetActive(false);
    }

    private bool EnsureEntityMaterialized(RewindResolvedEntityState state)
    {
        if (entityRegistry.TryGetEntity(state.EntityId, out _))
        {
            return true;
        }

        RewindEntity entity = null;
        if (entityRegistry.TryGetFactory(state.RebuildRecipe.FactoryKey, out var factory))
        {
            entity = factory.Create(state.RebuildRecipe);
        }

        if (entity == null)
        {
            entityRegistry.TryGetSceneBoundEntity(state.RebuildRecipe.AssetOrSceneBindingKey, out entity);
        }

        if (entity == null)
        {
            if (reportedUnmaterializableEntityIds.Add(state.EntityId))
            {
                var channelIds = state.Channels != null
                    ? string.Join(", ", state.Channels.Select(channel => channel.ChannelId))
                    : "<none>";
                Debug.LogError(
                    $"Time rewind could not materialize EntityId {state.EntityId}. " +
                    $"Register a factory for '{state.RebuildRecipe.FactoryKey}' or an explicit scene binding for " +
                    $"'{state.RebuildRecipe.AssetOrSceneBindingKey}'. Captured channels: [{channelIds}].",
                    this);
            }
            return false;
        }

        // A factory is expected to return an inert object. Deactivate a
        // nonconforming result immediately; its snapshot is applied only after
        // all target-frame entities have been materialized.
        if (entity.gameObject.activeSelf)
        {
            entity.gameObject.SetActive(false);
        }

        entityRegistry.RegisterAtId(entity, state.EntityId);
        return true;
    }

    private void ActivateResolvedEntity(RewindResolvedEntityState state)
    {
        if (!entityRegistry.TryGetEntity(state.EntityId, out var entity))
        {
            return;
        }

        if (state.RebuildRecipe.ParentEntityId > 0 &&
            entityRegistry.TryGetEntity(state.RebuildRecipe.ParentEntityId, out var parent))
        {
            entity.transform.SetParent(parent.transform, worldPositionStays: false);
        }

        if (!entity.gameObject.activeSelf)
        {
            // OnEnable is synchronous. It can observe prefab defaults, so
            // rewind-participating OnEnable code must not commit gameplay
            // mutations; framework channels are applied immediately after this
            // lifecycle pass, followed by normal idempotent derived sync.
            entity.gameObject.SetActive(true);
        }
    }

    private void RestoreGlobalFrameworkChannels(long frameId)
    {
        if (!historyStore.GlobalTimeline.TryResolveFrame(frameId, out var resolvedFrame))
        {
            return;
        }

        for (var entityIndex = 0; entityIndex < resolvedFrame.Entities.Count; entityIndex++)
        {
            var restoredEntity = resolvedFrame.Entities[entityIndex];
            if (!restoredEntity.IsExist || !entityRegistry.TryGetEntity(restoredEntity.EntityId, out var entity))
            {
                // Missing-object recreation is intentionally deferred to the
                // factory/lifecycle phase; applying a component payload before
                // its GameObject is materialized would be unsafe.
                continue;
            }

            // Rewind-immune objects keep their live state. A conditional immunity
            // (the player standing on a RewindImmunitySupportSurface) is captured
            // normally but must not have recorded channel values written back onto
            // it while the immunity is active.
            if (ShouldIgnoreDuringTimeControl(entity))
            {
                continue;
            }

            var components = entity.GetComponents<MonoBehaviour>();
            for (var channelIndex = 0; channelIndex < restoredEntity.Channels.Count; channelIndex++)
            {
                var recordedChannel = restoredEntity.Channels[channelIndex];
                for (var componentIndex = 0; componentIndex < components.Length; componentIndex++)
                {
                    if (components[componentIndex] is not IRewindEntityStateChannel channel ||
                        channel.ChannelId != recordedChannel.ChannelId || channel.Version != recordedChannel.Version)
                    {
                        continue;
                    }

                    var reader = new RewindStateReader(new System.ArraySegment<byte>(recordedChannel.Payload));
                    channel.ApplyFullState(ref reader);
                    break;
                }
            }
        }

        RefreshPlayerConditionalRewindImmunity();
    }

    /// <summary>
    /// 条件免疫（玩家站在 <see cref="RewindImmunitySupportSurface"/> 顶部）是实时条件，必须在每一帧
    /// 还原之后按还原出的位置重新判定：否则玩家一旦离开表面，回溯期间该标志就再也不会刷新，
    /// 回溯会一路跨过"当时站在免疫表面上"的历史帧把玩家写回更早的位置（#247）。
    /// 时间控制期间 Rigidbody2D 不参与模拟，而框架通道可能直接还原 Transform，因此判定前同步一次。
    /// </summary>
    private void RefreshPlayerConditionalRewindImmunity()
    {
        if (!isRewinding)
        {
            return;
        }

        EnsurePlayerReference();
        if (player == null)
        {
            return;
        }

        Physics2D.SyncTransforms();
        player.RefreshRewindImmunitySupportSurface();
    }

    private void ResolveGlobalEntityReferences()
    {
        entityRegistry.CopyLiveEntities(globalEntityScratch);
        for (var entityIndex = 0; entityIndex < globalEntityScratch.Count; entityIndex++)
        {
            var entity = globalEntityScratch[entityIndex];
            if (entity == null || !entity.gameObject.activeSelf)
            {
                continue;
            }

            var components = entity.GetComponents<MonoBehaviour>();
            for (var componentIndex = 0; componentIndex < components.Length; componentIndex++)
            {
                if (components[componentIndex] is IRewindEntityReferenceResolver resolver)
                {
                    resolver.ResolveRewindEntityReferences(entityRegistry);
                }
            }
        }
    }

    private void RebuildGlobalPhysicsIgnoreRelations()
    {
        ClearRewindPhysicsIgnorePairs();
        entityRegistry.CopyLiveEntities(globalEntityScratch);
        for (var entityIndex = 0; entityIndex < globalEntityScratch.Count; entityIndex++)
        {
            var sourceEntity = globalEntityScratch[entityIndex];
            if (sourceEntity == null || !sourceEntity.gameObject.activeSelf)
            {
                continue;
            }

            var components = sourceEntity.GetComponents<MonoBehaviour>();
            for (var componentIndex = 0; componentIndex < components.Length; componentIndex++)
            {
                if (components[componentIndex] is not IRewindPhysicsIgnoreRelationProvider provider)
                {
                    continue;
                }

                var colliderFilter = components[componentIndex] as IRewindPhysicsIgnoreColliderFilter;

                globalRelationTargetScratch.Clear();
                provider.CollectIgnoredEntityIds(globalRelationTargetScratch);
                for (var targetIndex = 0; targetIndex < globalRelationTargetScratch.Count; targetIndex++)
                {
                    if (entityRegistry.TryGetEntity(globalRelationTargetScratch[targetIndex], out var targetEntity) &&
                        targetEntity.gameObject.activeSelf)
                    {
                        ApplyIgnoreBetweenEntityRoots(sourceEntity, targetEntity, colliderFilter);
                    }
                }
            }
        }
    }

    private void SynchronizeGlobalDerivedState()
    {
        entityRegistry.CopyLiveEntities(globalEntityScratch);
        for (var entityIndex = 0; entityIndex < globalEntityScratch.Count; entityIndex++)
        {
            var entity = globalEntityScratch[entityIndex];
            if (entity == null || !entity.gameObject.activeSelf)
            {
                continue;
            }

            var components = entity.GetComponents<MonoBehaviour>();
            for (var componentIndex = 0; componentIndex < components.Length; componentIndex++)
            {
                if (components[componentIndex] is IRewindPostRestore synchronizer)
                {
                    synchronizer.SynchronizeRewindDerivedState();
                }
            }
        }
    }

    /// <summary>
    /// Replays enter-style gameplay interactions from a restored world shape
    /// to an IgnoreTimeRewind target. The restored entity is never mutated:
    /// source components may only apply their effect to the immune target.
    /// </summary>
    private void ProcessRewindToImmuneCollisions()
    {
        if (!isRewinding)
        {
            rewindToImmuneCollisionPairs.Clear();
            return;
        }

        rewindToImmuneCollisionPairsScratch.Clear();
        // Framework channels may have restored Transform values directly.
        // Synchronize once before querying so overlap results always describe
        // the target rewind frame, including in editor-driven restores.
        Physics2D.SyncTransforms();
        entityRegistry.CopyLiveEntities(globalEntityScratch);
        var filter = new ContactFilter2D();
        filter.NoFilter();
        filter.useTriggers = true;

        for (var entityIndex = 0; entityIndex < globalEntityScratch.Count; entityIndex++)
        {
            var sourceEntity = globalEntityScratch[entityIndex];
            if (sourceEntity == null || !sourceEntity.gameObject.activeInHierarchy ||
                ShouldAlwaysIgnore(sourceEntity) || !IsRewindingFor(sourceEntity))
            {
                continue;
            }

            var components = sourceEntity.GetComponents<MonoBehaviour>();
            for (var componentIndex = 0; componentIndex < components.Length; componentIndex++)
            {
                if (components[componentIndex] is not IRewindToImmuneCollisionSource source)
                {
                    continue;
                }

                rewindToImmuneSourceColliderScratch.Clear();
                source.CollectRewindToImmuneCollisionColliders(rewindToImmuneSourceColliderScratch);
                for (var sourceColliderIndex = 0; sourceColliderIndex < rewindToImmuneSourceColliderScratch.Count; sourceColliderIndex++)
                {
                    var sourceCollider = rewindToImmuneSourceColliderScratch[sourceColliderIndex];
                    if (sourceCollider == null || !sourceCollider.enabled || !sourceCollider.gameObject.activeInHierarchy)
                    {
                        continue;
                    }

                    var overlapCount = sourceCollider.Overlap(filter, rewindToImmuneOverlapResults);
                    for (var overlapIndex = 0; overlapIndex < overlapCount; overlapIndex++)
                    {
                        var targetCollider = rewindToImmuneOverlapResults[overlapIndex];
                        if (!IsValidRewindToImmuneCollision(sourceEntity, sourceCollider, targetCollider))
                        {
                            continue;
                        }

                        var pair = new ColliderPair(sourceCollider, targetCollider);
                        if (!rewindToImmuneCollisionPairsScratch.Add(pair) ||
                            rewindToImmuneCollisionPairs.Contains(pair))
                        {
                            continue;
                        }

                        source.ApplyRewindToImmuneCollision(targetCollider);
                    }
                }
            }
        }

        rewindToImmuneCollisionPairs.Clear();
        rewindToImmuneCollisionPairs.UnionWith(rewindToImmuneCollisionPairsScratch);
    }

    private static bool IsValidRewindToImmuneCollision(
        RewindEntity sourceEntity,
        Collider2D sourceCollider,
        Collider2D targetCollider)
    {
        if (targetCollider == null || !targetCollider.enabled || !targetCollider.gameObject.activeInHierarchy ||
            targetCollider == sourceCollider || targetCollider.transform.IsChildOf(sourceEntity.transform))
        {
            return false;
        }

        if (targetCollider.GetComponentInParent<IgnoreTimeRewind>() == null ||
            !AllowsLayerContact(sourceCollider, targetCollider) ||
            Physics2D.GetIgnoreCollision(sourceCollider, targetCollider))
        {
            return false;
        }

        return true;
    }

    /// <summary>
    /// Mirrors the Physics2D contact filter for a single collider pair. The
    /// Layer Collision Matrix is only the baseline: a collider's, or its
    /// attached body's, includeLayers/excludeLayers add or remove pairs on top
    /// of it. CannonProjectile relies on exactly that — Enemy vs Enemy is off
    /// in the matrix, and the projectile's includeLayers = Enemy is what lets
    /// it hit enemies in normal play.
    /// </summary>
    private static bool AllowsLayerContact(Collider2D sourceCollider, Collider2D targetCollider)
    {
        var includeOverride = IncludesLayer(sourceCollider, targetCollider.gameObject.layer) ||
                              IncludesLayer(targetCollider, sourceCollider.gameObject.layer);
        var excludeOverride = ExcludesLayer(sourceCollider, targetCollider.gameObject.layer) ||
                              ExcludesLayer(targetCollider, sourceCollider.gameObject.layer);

        if (excludeOverride)
        {
            // Equal layerOverridePriority resolves in favour of the exclusion.
            return false;
        }

        if (includeOverride)
        {
            return true;
        }

        return !Physics2D.GetIgnoreLayerCollision(
            sourceCollider.gameObject.layer,
            targetCollider.gameObject.layer);
    }

    private static bool IncludesLayer(Collider2D collider, int layer)
    {
        var bit = 1 << layer;
        if ((collider.includeLayers.value & bit) != 0)
        {
            return true;
        }

        var body = collider.attachedRigidbody;
        return body != null && (body.includeLayers.value & bit) != 0;
    }

    private static bool ExcludesLayer(Collider2D collider, int layer)
    {
        var bit = 1 << layer;
        if ((collider.excludeLayers.value & bit) != 0)
        {
            return true;
        }

        var body = collider.attachedRigidbody;
        return body != null && (body.excludeLayers.value & bit) != 0;
    }

    private void ClearRewindPhysicsIgnorePairs()
    {
        foreach (var pair in rewindPhysicsIgnorePairs)
        {
            if (pair.First != null && pair.Second != null)
            {
                Physics2D.IgnoreCollision(pair.First, pair.Second, false);
            }
        }

        rewindPhysicsIgnorePairs.Clear();
    }

    private void ApplyIgnoreBetweenEntityRoots(
        RewindEntity sourceEntity,
        RewindEntity targetEntity,
        IRewindPhysicsIgnoreColliderFilter colliderFilter)
    {
        if (sourceEntity == targetEntity)
        {
            return;
        }

        var sourceColliders = sourceEntity.GetComponentsInChildren<Collider2D>(true);
        var targetColliders = targetEntity.GetComponentsInChildren<Collider2D>(true);
        for (var sourceIndex = 0; sourceIndex < sourceColliders.Length; sourceIndex++)
        {
            var sourceCollider = sourceColliders[sourceIndex];
            if (sourceCollider == null)
            {
                continue;
            }

            for (var targetIndex = 0; targetIndex < targetColliders.Length; targetIndex++)
            {
                var targetCollider = targetColliders[targetIndex];
                if (targetCollider == null || targetCollider == sourceCollider)
                {
                    continue;
                }

                if (colliderFilter != null &&
                    !colliderFilter.ShouldIgnoreRewindPhysicsCollision(sourceCollider, targetCollider))
                {
                    continue;
                }

                var pair = new ColliderPair(sourceCollider, targetCollider);
                if (rewindPhysicsIgnorePairs.Add(pair))
                {
                    Physics2D.IgnoreCollision(sourceCollider, targetCollider, true);
                }
            }
        }
    }

    private void EnsureOverlayUI()
    {
        if (overlayCanvasGroup != null && overlayImage != null && overlayText != null &&
            memoryNoticeGroup != null && memoryNoticeText != null)
        {
            return;
        }

        var canvasObject = transform.Find("TimeRewindOverlayCanvas");
        if (canvasObject == null)
        {
            canvasObject = new GameObject("TimeRewindOverlayCanvas", typeof(RectTransform)).transform;
            canvasObject.SetParent(transform, false);
        }

        var canvas = canvasObject.GetComponent<Canvas>();
        if (canvas == null)
        {
            canvas = canvasObject.gameObject.AddComponent<Canvas>();
        }

        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = short.MaxValue;

        overlayCanvasGroup = canvasObject.GetComponent<CanvasGroup>();
        if (overlayCanvasGroup == null)
        {
            overlayCanvasGroup = canvasObject.gameObject.AddComponent<CanvasGroup>();
        }

        overlayCanvasGroup.blocksRaycasts = false;
        overlayCanvasGroup.interactable = false;

        var overlayTransform = canvasObject.Find("Overlay");
        if (overlayTransform == null)
        {
            overlayTransform = new GameObject("Overlay", typeof(RectTransform)).transform;
            overlayTransform.SetParent(canvasObject, false);
        }
        var overlayRect = overlayTransform.GetComponent<RectTransform>();
        StretchToFullScreen(overlayRect);

        overlayImage = overlayTransform.GetComponent<Image>();
        if (overlayImage == null)
        {
            overlayImage = overlayTransform.gameObject.AddComponent<Image>();
        }

        overlayImage.color = new Color(0.35f, 0.35f, 0.35f, 0.06f);
        overlayImage.raycastTarget = false;

        var labelTransform = overlayTransform.Find("SpeedLabel");
        if (labelTransform == null)
        {
            labelTransform = new GameObject("SpeedLabel", typeof(RectTransform)).transform;
            labelTransform.SetParent(overlayTransform, false);
        }
        var labelRect = labelTransform.GetComponent<RectTransform>();
        labelRect.anchorMin = new Vector2(0.5f, 0.5f);
        labelRect.anchorMax = new Vector2(0.5f, 0.5f);
        labelRect.pivot = new Vector2(0.5f, 0.5f);
        labelRect.anchoredPosition = Vector2.zero;
        labelRect.sizeDelta = new Vector2(320f, 80f);

        overlayText = labelTransform.GetComponent<Text>();
        if (overlayText == null)
        {
            overlayText = labelTransform.gameObject.AddComponent<Text>();
        }

        overlayText.font = LoadBuiltinFont();
        overlayText.fontSize = 42;
        overlayText.alignment = TextAnchor.MiddleCenter;
        overlayText.color = Color.white;
        overlayText.raycastTarget = false;
        overlayText.horizontalOverflow = HorizontalWrapMode.Overflow;
        overlayText.verticalOverflow = VerticalWrapMode.Overflow;

        // Memory notice: its own CanvasGroup so it is visible independently of the rewind overlay
        // (that one only fades in while the player holds the rewind key).
        var noticeTransform = canvasObject.Find("MemoryLimitNotice");
        if (noticeTransform == null)
        {
            noticeTransform = new GameObject("MemoryLimitNotice", typeof(RectTransform)).transform;
            noticeTransform.SetParent(canvasObject, false);
        }

        var noticeRect = noticeTransform.GetComponent<RectTransform>();
        noticeRect.anchorMin = new Vector2(0.5f, 1f);
        noticeRect.anchorMax = new Vector2(0.5f, 1f);
        noticeRect.pivot = new Vector2(0.5f, 1f);
        noticeRect.anchoredPosition = new Vector2(0f, -72f);
        noticeRect.sizeDelta = new Vector2(820f, 108f);

        var noticeBackground = noticeTransform.GetComponent<Image>();
        if (noticeBackground == null)
        {
            noticeBackground = noticeTransform.gameObject.AddComponent<Image>();
        }

        noticeBackground.color = new Color(0.05f, 0.05f, 0.08f, 0.82f);
        noticeBackground.raycastTarget = false;

        memoryNoticeGroup = noticeTransform.GetComponent<CanvasGroup>();
        if (memoryNoticeGroup == null)
        {
            memoryNoticeGroup = noticeTransform.gameObject.AddComponent<CanvasGroup>();
        }

        memoryNoticeGroup.alpha = 0f;
        memoryNoticeGroup.blocksRaycasts = false;
        memoryNoticeGroup.interactable = false;

        var noticeLabelTransform = noticeTransform.Find("Label");
        if (noticeLabelTransform == null)
        {
            noticeLabelTransform = new GameObject("Label", typeof(RectTransform)).transform;
            noticeLabelTransform.SetParent(noticeTransform, false);
        }

        StretchToFullScreen(noticeLabelTransform.GetComponent<RectTransform>());
        memoryNoticeText = noticeLabelTransform.GetComponent<Text>();
        if (memoryNoticeText == null)
        {
            memoryNoticeText = noticeLabelTransform.gameObject.AddComponent<Text>();
        }

        memoryNoticeText.font = LoadBuiltinFont();
        memoryNoticeText.fontSize = 20;
        memoryNoticeText.alignment = TextAnchor.MiddleCenter;
        memoryNoticeText.color = new Color(1f, 0.86f, 0.6f, 1f);
        memoryNoticeText.raycastTarget = false;
        memoryNoticeText.horizontalOverflow = HorizontalWrapMode.Wrap;
        memoryNoticeText.verticalOverflow = VerticalWrapMode.Overflow;
        memoryNoticeText.text = memoryLimitNoticeMessage;
    }

    /// <summary>Shows the player-facing memory notice once per level, plus one development warning.</summary>
    private void ShowMemoryLimitNoticeOnce()
    {
        if (memoryLimitNoticeShown)
        {
            return;
        }

        memoryLimitNoticeShown = true;
        memoryNoticeRemainingSeconds = Mathf.Max(0.5f, memoryLimitNoticeSeconds);
        if (memoryNoticeText != null)
        {
            memoryNoticeText.text = memoryLimitNoticeMessage;
        }

        if (memoryNoticeGroup != null)
        {
            memoryNoticeGroup.alpha = 1f;
        }

        Debug.LogWarning(
            $"[TimeRewind] 回溯历史达到内存预算 {rewindMemoryBudgetMiB:F1} MiB：" +
            $"已回收最旧 {reclaimedFrameCount} 帧，当前保留 {lastReclaimedPayloadBytes / (1024f * 1024f):F1} MiB。" +
            "建议退出并重进关卡以恢复完整历史。", this);
    }

    /// <summary>Fades the memory notice out; independent of the rewind overlay's own alpha.</summary>
    private void UpdateMemoryNotice()
    {
        if (memoryNoticeRemainingSeconds <= 0f || memoryNoticeGroup == null)
        {
            return;
        }

        memoryNoticeRemainingSeconds -= Time.unscaledDeltaTime;
        var fadeSeconds = Mathf.Max(0.25f, memoryLimitNoticeSeconds * 0.25f);
        memoryNoticeGroup.alpha = Mathf.Clamp01(memoryNoticeRemainingSeconds / fadeSeconds);
    }

    private void UpdateOverlayVisuals()
    {
        if (overlayCanvasGroup == null || overlayText == null)
        {
            return;
        }

        var targetAlpha = isRewinding ? 1f : 0f;
        var fadeDuration = isRewinding ? overlayFadeInDuration : overlayFadeOutDuration;
        var fadeStep = fadeDuration > 0.0001f ? Time.unscaledDeltaTime / fadeDuration : 1f;
        overlayCanvasGroup.alpha = Mathf.MoveTowards(overlayCanvasGroup.alpha, targetAlpha, fadeStep);
        overlayText.text = $"x {currentTimeSpeed}";
    }

    private void UpdateRewindVisualState(bool immediate = false)
    {
        var shouldShowOverlay = isRewinding;
        var shouldShowDistortion = isRewinding && isPlayerStationaryDuringRewind;
        var overlayFadeDuration = shouldShowOverlay ? rewindVisualFadeInDuration : rewindVisualFadeOutDuration;
        var distortionFadeDuration = shouldShowDistortion ? rewindVisualFadeInDuration : rewindVisualFadeOutDuration;
        var overlayFadeStep = immediate || overlayFadeDuration <= 0.0001f
            ? 1f
            : Time.unscaledDeltaTime / overlayFadeDuration;
        var distortionFadeStep = immediate || distortionFadeDuration <= 0.0001f
            ? 1f
            : Time.unscaledDeltaTime / distortionFadeDuration;

        rewindOverlayIntensity = Mathf.MoveTowards(rewindOverlayIntensity, shouldShowOverlay ? 1f : 0f, overlayFadeStep);
        rewindDistortionIntensity = Mathf.MoveTowards(rewindDistortionIntensity, shouldShowDistortion ? 1f : 0f, distortionFadeStep);
        RewindFullscreenVisualState.Set(
            rewindOverlayIntensity,
            rewindDistortionIntensity,
            Mathf.Abs(currentTimeSpeed),
            Time.unscaledTime);
    }

    private static Font LoadBuiltinFont()
    {
        return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
    }

    private void EnsureDeathFreezeController()
    {
        if (GetComponent<PlayerDeathWorldFreezeController>() == null)
        {
            gameObject.AddComponent<PlayerDeathWorldFreezeController>();
        }
    }

    private static void StretchToFullScreen(RectTransform rectTransform)
    {
        rectTransform.anchorMin = Vector2.zero;
        rectTransform.anchorMax = Vector2.one;
        rectTransform.pivot = new Vector2(0.5f, 0.5f);
        rectTransform.offsetMin = Vector2.zero;
        rectTransform.offsetMax = Vector2.zero;
        rectTransform.anchoredPosition = Vector2.zero;
    }

    /// <summary>
    /// Freeze centralized rigidbody channels at the rewind boundary so physics
    /// cannot advance before the first restored frame is applied.
    /// </summary>
    private void SetGlobalRigidbodyTimeControlState(bool shouldBeActive)
    {
        entityRegistry.CopyLiveEntities(globalEntityScratch);
        for (var entityIndex = 0; entityIndex < globalEntityScratch.Count; entityIndex++)
        {
            var entity = globalEntityScratch[entityIndex];
            if (entity == null || ShouldAlwaysIgnore(entity))
            {
                continue;
            }

            var channels = entity.GetComponents<RewindRigidbody2DStateChannel>();
            for (var channelIndex = 0; channelIndex < channels.Length; channelIndex++)
            {
                if (channels[channelIndex] != null)
                {
                    channels[channelIndex].SetTimeControlActive(shouldBeActive);
                }
            }
        }
    }

    private void NotifyGlobalTimeControlListeners(bool started)
    {
        entityRegistry.CopyLiveEntities(globalEntityScratch);
        for (var entityIndex = 0; entityIndex < globalEntityScratch.Count; entityIndex++)
        {
            var entity = globalEntityScratch[entityIndex];
            if (entity == null || !entity.gameObject.activeSelf || ShouldAlwaysIgnore(entity))
            {
                continue;
            }

            var components = entity.GetComponents<MonoBehaviour>();
            for (var componentIndex = 0; componentIndex < components.Length; componentIndex++)
            {
                if (components[componentIndex] is not IRewindTimeControlListener listener)
                {
                    continue;
                }

                if (started)
                {
                    listener.OnRewindTimeControlStarted();
                }
                else
                {
                    listener.OnRewindTimeControlEnded();
                }
            }
        }
    }

    private bool ShouldIgnoreDuringTimeControl(Component component)
    {
        if (ShouldAlwaysIgnore(component))
        {
            return true;
        }

        EnsurePlayerReference();
        return player != null && component != null && component.gameObject == player.gameObject &&
               player.IsStandingOnRewindImmunitySupportSurface;
    }

    private static bool ShouldAlwaysIgnore(Component component)
    {
        return component != null && component.GetComponent<IgnoreTimeRewind>() != null;
    }

    private void EnsurePlayerReference()
    {
        if (player == null)
        {
            player = FindFirstObjectByType<PlayerController>();
        }
    }
}
