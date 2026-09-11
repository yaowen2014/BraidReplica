using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

[DefaultExecutionOrder(-1000)]
public sealed class TimeRewindManager : MonoBehaviour
{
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

    [SerializeField, Min(1f)] private float rewindDurationSeconds = 10f;
    [SerializeField] private Key rewindKey = Key.LeftShift;
    [SerializeField] private Key alternateRewindKey = Key.RightShift;
    [SerializeField, Min(0.01f)] private float overlayFadeInDuration = 0.2f;
    [SerializeField, Min(0.01f)] private float overlayFadeOutDuration = 0.2f;
    [SerializeField, Min(0.01f)] private float rewindVisualFadeInDuration = 0.16f;
    [SerializeField, Min(0.01f)] private float rewindVisualFadeOutDuration = 0.24f;
    [SerializeField, Min(0f)] private float playerRewindMovementEpsilon = 0.0001f;

    private readonly List<IRewindable> rewindables = new();
    private readonly HashSet<IRewindable> timeControlledRewindables = new();
    private readonly List<IRewindable> rewindablesToStartTimeControl = new();
    private readonly List<IRewindable> rewindablesToEndTimeControl = new();
    private readonly List<long> timelineFrameIds = new();
    private readonly RewindHistoryStore historyStore = new();

    private CanvasGroup overlayCanvasGroup;
    private Image overlayImage;
    private Text overlayText;
    private bool isRewinding;
    private bool isDeathFreezeActive;
    private bool isPlayerStationaryDuringRewind;
    private int currentTimeSpeed;
    private float rewindOverlayIntensity;
    private float rewindDistortionIntensity;
    private int currentTimelineFrameIndex = -1;
    private long nextTimelineFrameId;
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
    public int BufferCapacity => Mathf.Max(1, Mathf.CeilToInt(rewindDurationSeconds / Time.fixedDeltaTime));
    public RewindHistoryStore HistoryStore => historyStore;
    public long CurrentTimelineFrameId => currentTimelineFrameIndex >= 0 && currentTimelineFrameIndex < timelineFrameIds.Count
        ? timelineFrameIds[currentTimelineFrameIndex]
        : -1;
    public long OldestTimelineFrameId => timelineFrameIds.Count > 0 ? timelineFrameIds[0] : -1;
    // Objects spawned after this physics capture become visible in this next frame.
    public long NextTimelineFrameId => nextTimelineFrameId;
    public bool IsRewindingFor(Component component) => isRewinding && !ShouldIgnoreDuringTimeControl(component);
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

    public void Register(IRewindable rewindable)
    {
        if (rewindable == null || rewindables.Contains(rewindable))
        {
            return;
        }

        rewindables.Add(rewindable);
        historyStore.Register(rewindable, nextTimelineFrameId);
        if (isRewinding)
        {
            UpdateRewindableTimeControlState(rewindable);
        }
    }

    public void Unregister(IRewindable rewindable)
    {
        rewindables.Remove(rewindable);
        timeControlledRewindables.Remove(rewindable);
        historyStore.Unregister(rewindable, nextTimelineFrameId);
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
            SynchronizeRewindableTimeControlStates();
        }
        else
        {
            EndTimeControlForRewindables();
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
        }

        var frameId = nextTimelineFrameId++;
        RewindTimelineFrameContext.BeginCapture(frameId);
        historyStore.BeginCaptureFrame(frameId);

        for (var i = 0; i < rewindables.Count; i++)
        {
            if (ShouldAlwaysIgnore(rewindables[i]))
            {
                continue;
            }

            rewindables[i].CaptureSnapshot();
        }

        timelineFrameIds.Add(frameId);
        while (timelineFrameIds.Count > BufferCapacity)
        {
            timelineFrameIds.RemoveAt(0);
            historyStore.PruneBefore(timelineFrameIds[0]);
        }

        currentTimelineFrameIndex = timelineFrameIds.Count - 1;
    }

    private void ApplyTimeControlStep()
    {
        SynchronizeRewindableTimeControlStates();

        var playerMovedDuringStep = false;
        var checkedPlayerPosition = TryGetPlayerPosition(out _);

        if (currentTimeSpeed == 0)
        {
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
                    stepBackward: true,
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
                stepBackward: false,
                ref checkedPlayerPosition,
                ref playerMovedDuringStep);
        }

        UpdatePlayerRewindMotionState(checkedPlayerPosition, playerMovedDuringStep);
    }

    private void RestoreTimelineFrameAndCheckPlayerMovement(
        long frameId,
        bool stepBackward,
        ref bool checkedPlayerPosition,
        ref bool playerMovedDuringStep)
    {
        var hasPlayerPositionBeforeRestore = TryGetPlayerPosition(out var playerPositionBeforeRestore);
        RestoreTimelineFrame(frameId, stepBackward);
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
        if (keyboard[IncreaseTimeSpeedKey]?.wasPressedThisFrame ?? false)
        {
            SetTimeSpeed(GetAdjacentTimeSpeed(currentTimeSpeed, 1));
        }

        if (keyboard[DecreaseTimeSpeedKey]?.wasPressedThisFrame ?? false)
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

    private void RestoreTimelineFrame(long frameId, bool stepBackward)
    {
        var restoreStartedAt = Time.realtimeSinceStartupAsDouble;
        RewindTimelineFrameContext.BeginRestore(frameId);
        RestoreTimelineFramePhase(stepBackward, structuralOnly: true);
        RestoreTimelineFramePhase(stepBackward, structuralOnly: false);
        historyStore.RecordRestoreDuration((Time.realtimeSinceStartupAsDouble - restoreStartedAt) * 1000d);
    }

    private void RestoreTimelineFramePhase(bool stepBackward, bool structuralOnly)
    {
        for (var i = 0; i < rewindables.Count; i++)
        {
            var rewindable = rewindables[i];
            if (!timeControlledRewindables.Contains(rewindable))
            {
                continue;
            }

            var isStructural = rewindable is IRewindRestorePriority priority && priority.RestorePriority < 0;
            if (isStructural != structuralOnly)
            {
                continue;
            }

            if (stepBackward)
            {
                rewindable.StepBackward();
            }
            else
            {
                rewindable.StepForward();
            }
        }
    }

    private void EnsureOverlayUI()
    {
        if (overlayCanvasGroup != null && overlayImage != null && overlayText != null)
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

    private void SynchronizeRewindableTimeControlStates()
    {
        rewindablesToStartTimeControl.Clear();
        rewindablesToEndTimeControl.Clear();

        for (var i = 0; i < rewindables.Count; i++)
        {
            var rewindable = rewindables[i];
            if (rewindable == null)
            {
                continue;
            }

            var shouldBeTimeControlled = !ShouldIgnoreDuringTimeControl(rewindable);
            var isTimeControlled = timeControlledRewindables.Contains(rewindable);
            if (shouldBeTimeControlled == isTimeControlled)
            {
                continue;
            }

            (shouldBeTimeControlled ? rewindablesToStartTimeControl : rewindablesToEndTimeControl).Add(rewindable);
        }

        for (var i = 0; i < rewindablesToEndTimeControl.Count; i++)
        {
            var rewindable = rewindablesToEndTimeControl[i];
            timeControlledRewindables.Remove(rewindable);
            rewindable.OnRewindEnd();
        }

        for (var i = 0; i < rewindablesToStartTimeControl.Count; i++)
        {
            var rewindable = rewindablesToStartTimeControl[i];
            timeControlledRewindables.Add(rewindable);
            rewindable.OnRewindStart();
        }
    }

    private void UpdateRewindableTimeControlState(IRewindable rewindable)
    {
        if (rewindable == null)
        {
            return;
        }

        if (ShouldIgnoreDuringTimeControl(rewindable))
        {
            return;
        }

        timeControlledRewindables.Add(rewindable);
        rewindable.OnRewindStart();
    }

    private void EndTimeControlForRewindables()
    {
        for (var i = 0; i < rewindables.Count; i++)
        {
            var rewindable = rewindables[i];
            if (rewindable != null && timeControlledRewindables.Remove(rewindable))
            {
                rewindable.OnRewindEnd();
            }
        }

        timeControlledRewindables.Clear();
    }

    private bool ShouldIgnoreDuringTimeControl(IRewindable rewindable)
    {
        return rewindable is Component component && ShouldIgnoreDuringTimeControl(component);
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

    private static bool ShouldAlwaysIgnore(IRewindable rewindable)
    {
        return rewindable is Component component && ShouldAlwaysIgnore(component);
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
