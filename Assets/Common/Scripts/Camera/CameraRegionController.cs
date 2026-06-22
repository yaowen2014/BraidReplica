using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Camera))]
public sealed class CameraRegionController : MonoBehaviour
{
    private enum HorizontalTransitionDirection
    {
        Unknown = 0,
        Left = -1,
        Right = 1
    }

    [SerializeField] private Transform target;
    [SerializeField] private bool autoResolveTarget = true;
    [SerializeField] private bool autoFindRegions = true;
    [SerializeField] private List<CameraRegion2D> regions = new();
    [SerializeField] private float lockReleasePadding = 0.1f;
    [SerializeField] private float recenterCompleteThreshold = 0.05f;

    private Camera cachedCamera;
    private PlayerController targetPlayer;
    private float fixedY;
    private float fixedZ;
    private Vector3 previousTargetPosition;
    private bool hasPreviousTargetPosition;
    private CameraRegion2D currentRegion;
    private CameraRegion2D previousRegion;
    private CameraRegionControllerState currentState;
    private float transitionStartX;
    private float transitionTargetX;
    private float transitionElapsed;
    private float transitionClampMinX;
    private float transitionClampMaxX;
    private float smoothDampVelocity;
    private HorizontalTransitionDirection transitionDirection;

    public CameraRegionControllerState CurrentState => currentState;
    public CameraRegion2D CurrentRegion => currentRegion;

    private void Awake()
    {
        cachedCamera = GetComponent<Camera>();
        fixedY = transform.position.y;
        fixedZ = transform.position.z;
        RefreshRegions();
    }

    private void OnEnable()
    {
        RefreshRegions();
    }

    private void LateUpdate()
    {
        if (!TryResolveRuntimeReferences())
        {
            return;
        }

        if (targetPlayer != null && targetPlayer.IsDead)
        {
            return;
        }

        var targetPosition = target.position;
        var playerDeltaX = hasPreviousTargetPosition ? targetPosition.x - previousTargetPosition.x : 0f;
        var resolvedRegion = ResolveCurrentRegion(targetPosition);

        if (resolvedRegion != currentRegion)
        {
            HandleRegionChange(resolvedRegion, playerDeltaX);
        }
        else if (currentRegion == null)
        {
            previousTargetPosition = targetPosition;
            hasPreviousTargetPosition = true;
            return;
        }

        var nextX = ComputeNextCameraX(targetPosition.x);
        transform.position = new Vector3(nextX, fixedY, fixedZ);

        previousTargetPosition = targetPosition;
        hasPreviousTargetPosition = true;
    }

    public void RefreshRegions()
    {
        if (!autoFindRegions)
        {
            regions.RemoveAll(region => region == null);
            return;
        }

        regions.Clear();
        regions.AddRange(FindObjectsByType<CameraRegion2D>(FindObjectsSortMode.None));
    }

    private bool TryResolveRuntimeReferences()
    {
        if (cachedCamera == null)
        {
            cachedCamera = GetComponent<Camera>();
        }

        if (target == null && autoResolveTarget)
        {
            var player = GameObject.Find("Player");
            if (player != null)
            {
                target = player.transform;
            }
        }

        if (target == null || cachedCamera == null)
        {
            return false;
        }

        if (targetPlayer == null || targetPlayer.transform != target)
        {
            targetPlayer = target.GetComponent<PlayerController>();
        }

        return true;
    }

    private CameraRegion2D ResolveCurrentRegion(Vector3 targetPosition)
    {
        CameraRegion2D best = null;

        for (var i = 0; i < regions.Count; i++)
        {
            var region = regions[i];
            if (region == null || !region.isActiveAndEnabled || !region.gameObject.activeInHierarchy)
            {
                continue;
            }

            if (!region.Contains(targetPosition))
            {
                continue;
            }

            if (best == null || IsBetterContainedRegion(region, best))
            {
                best = region;
            }
        }

        if (best != null)
        {
            return best;
        }

        if (currentRegion != null && currentRegion.isActiveAndEnabled && currentRegion.gameObject.activeInHierarchy)
        {
            return currentRegion;
        }

        return ResolveNearestRegion(targetPosition.x);
    }

    private static bool IsBetterContainedRegion(CameraRegion2D candidate, CameraRegion2D currentBest)
    {
        const float epsilon = 0.001f;
        if (candidate.LeftBound > currentBest.LeftBound + epsilon)
        {
            return true;
        }

        if (candidate.LeftBound < currentBest.LeftBound - epsilon)
        {
            return false;
        }

        if (candidate.RightBound > currentBest.RightBound + epsilon)
        {
            return true;
        }

        if (candidate.RightBound < currentBest.RightBound - epsilon)
        {
            return false;
        }

        if (candidate.Priority != currentBest.Priority)
        {
            return candidate.Priority > currentBest.Priority;
        }

        return candidate.GetCenterX() > currentBest.GetCenterX();
    }

    private CameraRegion2D ResolveNearestRegion(float targetX)
    {
        CameraRegion2D nearest = null;
        var nearestDistance = float.PositiveInfinity;
        var nearestPriority = int.MinValue;

        for (var i = 0; i < regions.Count; i++)
        {
            var region = regions[i];
            if (region == null || !region.isActiveAndEnabled || !region.gameObject.activeInHierarchy)
            {
                continue;
            }

            var distance = 0f;
            if (targetX < region.LeftBound)
            {
                distance = region.LeftBound - targetX;
            }
            else if (targetX > region.RightBound)
            {
                distance = targetX - region.RightBound;
            }

            if (distance < nearestDistance || (Mathf.Approximately(distance, nearestDistance) && region.Priority > nearestPriority))
            {
                nearest = region;
                nearestDistance = distance;
                nearestPriority = region.Priority;
            }
        }

        return nearest;
    }

    private void HandleRegionChange(CameraRegion2D nextRegion, float playerDeltaX)
    {
        previousRegion = currentRegion;
        currentRegion = nextRegion;
        smoothDampVelocity = 0f;

        if (currentRegion == null)
        {
            return;
        }

        if (previousRegion == null)
        {
            currentState = DeriveFollowState(ComputeClampedFollowX(currentRegion, target.position.x), currentRegion);
            return;
        }

        transitionDirection = DetermineTransitionDirection(previousRegion, currentRegion, playerDeltaX);
        var didStartTransition = TryStartConfiguredTransition();

        if (!didStartTransition)
        {
            currentState = DeriveFollowState(ComputeClampedFollowX(currentRegion, target.position.x), currentRegion);
        }
    }

    private HorizontalTransitionDirection DetermineTransitionDirection(
        CameraRegion2D fromRegion,
        CameraRegion2D toRegion,
        float playerDeltaX)
    {
        if (toRegion.LeftBound >= fromRegion.RightBound)
        {
            return HorizontalTransitionDirection.Right;
        }

        if (toRegion.RightBound <= fromRegion.LeftBound)
        {
            return HorizontalTransitionDirection.Left;
        }

        if (playerDeltaX > 0.001f)
        {
            return HorizontalTransitionDirection.Right;
        }

        if (playerDeltaX < -0.001f)
        {
            return HorizontalTransitionDirection.Left;
        }

        return toRegion.GetCenterX() >= fromRegion.GetCenterX()
            ? HorizontalTransitionDirection.Right
            : HorizontalTransitionDirection.Left;
    }

    private bool TryStartConfiguredTransition()
    {
        switch (transitionDirection)
        {
            case HorizontalTransitionDirection.Right:
                if (currentRegion.EnterFromLeftRule == CameraRegionTransitionRule.AlignRegionLeft)
                {
                    BeginPanToRegionLeft(currentRegion, target.position.x);
                    return true;
                }

                return false;

            case HorizontalTransitionDirection.Left:
                if (previousRegion != null && previousRegion.ExitToLeftRule == CameraRegionTransitionRule.RecenterPlayer)
                {
                    BeginRecenterToPlayer();
                    return true;
                }

                if (currentRegion.EnterFromRightRule == CameraRegionTransitionRule.RecenterPlayer)
                {
                    BeginRecenterToPlayer();
                    return true;
                }

                return false;

            default:
                return false;
        }
    }

    private void BeginPanToRegionLeft(CameraRegion2D region, float playerEnterX)
    {
        currentState = CameraRegionControllerState.PanToRegionLeft;
        transitionStartX = transform.position.x;
        ComputePanTransitionClampRange(region);
        transitionTargetX = ClampCameraToTransitionRange(ComputeRegionEntryCameraX(region, playerEnterX));
        transitionElapsed = 0f;
        smoothDampVelocity = 0f;
    }

    private void BeginRecenterToPlayer()
    {
        currentState = CameraRegionControllerState.RecenterToPlayer;
        transitionStartX = transform.position.x;
        transitionTargetX = ComputeClampedFollowX(currentRegion, target.position.x);
        transitionElapsed = 0f;
        smoothDampVelocity = 0f;
    }

    private float ComputeNextCameraX(float playerX)
    {
        if (currentRegion == null)
        {
            return transform.position.x;
        }

        switch (currentState)
        {
            case CameraRegionControllerState.PanToRegionLeft:
                return UpdatePanToRegionLeft();

            case CameraRegionControllerState.LeftEdgeLocked:
                return UpdateLeftEdgeLocked(playerX);

            case CameraRegionControllerState.RecenterToPlayer:
                return UpdateRecenterToPlayer(playerX);

            default:
                return UpdateBoundedFollow(playerX);
        }
    }

    private float UpdatePanToRegionLeft()
    {
        transitionElapsed += Time.deltaTime;
        var duration = Mathf.Max(0.01f, currentRegion.TransitionDuration);

        if (currentRegion.TransitionEaseType == CameraRegionEaseType.SmoothDamp)
        {
            var nextX = Mathf.SmoothDamp(
                transform.position.x,
                transitionTargetX,
                ref smoothDampVelocity,
                duration,
                Mathf.Infinity,
                Time.deltaTime);

            if (Mathf.Abs(nextX - transitionTargetX) <= recenterCompleteThreshold)
            {
                return CompletePanToRegionLeft();
            }

            return ClampCameraToTransitionRange(nextX);
        }

        var t = Mathf.Clamp01(transitionElapsed / duration);
        var eased = ApplyEase(t, currentRegion.TransitionEaseType);
        var next = Mathf.Lerp(transitionStartX, transitionTargetX, eased);
        if (t >= 1f)
        {
            return CompletePanToRegionLeft();
        }

        return ClampCameraToTransitionRange(next);
    }

    private float CompletePanToRegionLeft()
    {
        transitionElapsed = 0f;
        transitionStartX = transitionTargetX;
        smoothDampVelocity = 0f;

        if (currentRegion.LockModeAfterTransition == CameraRegionLockMode.LeftEdgeLocked)
        {
            currentState = CameraRegionControllerState.LeftEdgeLocked;
            return ClampCameraToTransitionRange(transitionTargetX);
        }

        currentState = DeriveFollowState(ComputeClampedFollowX(currentRegion, target.position.x), currentRegion);
        return ClampCameraToRegion(transitionTargetX, currentRegion);
    }

    private float UpdateLeftEdgeLocked(float playerX)
    {
        var lockedX = ClampCameraToTransitionRange(transitionTargetX);
        var unclampedFollowX = ComputeClampedFollowX(currentRegion, playerX);
        if (unclampedFollowX > GetMinCenterX(currentRegion) + lockReleasePadding)
        {
            currentState = DeriveFollowState(unclampedFollowX, currentRegion);
            return unclampedFollowX;
        }

        return lockedX;
    }

    private float UpdateRecenterToPlayer(float playerX)
    {
        transitionElapsed += Time.deltaTime;
        var desiredX = ComputeClampedFollowX(currentRegion, playerX);
        transitionTargetX = desiredX;
        var duration = Mathf.Max(0.01f, currentRegion.TransitionDuration);
        float nextX;

        if (currentRegion.TransitionEaseType == CameraRegionEaseType.SmoothDamp)
        {
            nextX = Mathf.SmoothDamp(
                transform.position.x,
                desiredX,
                ref smoothDampVelocity,
                duration,
                Mathf.Infinity,
                Time.deltaTime);
        }
        else
        {
            var distanceFromStart = Mathf.Abs(desiredX - transitionStartX);
            var speed = distanceFromStart <= 0.001f ? 1000f : distanceFromStart / duration;
            nextX = Mathf.MoveTowards(transform.position.x, desiredX, speed * Time.deltaTime);
        }

        nextX = ClampCameraToRegion(nextX, currentRegion);
        if (Mathf.Abs(nextX - desiredX) <= recenterCompleteThreshold)
        {
            currentState = DeriveFollowState(desiredX, currentRegion);
            transitionElapsed = 0f;
            transitionStartX = nextX;
            smoothDampVelocity = 0f;
            return desiredX;
        }

        return nextX;
    }

    private float UpdateBoundedFollow(float playerX)
    {
        var followX = ComputeClampedFollowX(currentRegion, playerX);
        currentState = DeriveFollowState(followX, currentRegion);
        return followX;
    }

    private CameraRegionControllerState DeriveFollowState(float cameraX, CameraRegion2D region)
    {
        var minCenterX = GetMinCenterX(region);
        var maxCenterX = GetMaxCenterX(region);
        if (Mathf.Abs(cameraX - minCenterX) <= 0.001f || Mathf.Abs(cameraX - maxCenterX) <= 0.001f)
        {
            return CameraRegionControllerState.BoundedFollow;
        }

        return CameraRegionControllerState.CenterFollow;
    }

    private float ComputeClampedFollowX(CameraRegion2D region, float playerX)
    {
        var minCenterX = GetMinCenterX(region);
        var maxCenterX = GetMaxCenterX(region);
        if (minCenterX > maxCenterX)
        {
            return region.GetCenterX();
        }

        return Mathf.Clamp(playerX, minCenterX, maxCenterX);
    }

    private float ComputeRegionEntryCameraX(CameraRegion2D region, float playerEnterX)
    {
        var desiredLeftEdgeX = playerEnterX - region.EnterFromLeftPlayerOffset;
        return desiredLeftEdgeX + GetHalfViewWidth();
    }

    private void ComputePanTransitionClampRange(CameraRegion2D region)
    {
        var currentMin = GetMinCenterX(region);
        var currentMax = GetMaxCenterX(region);

        if (previousRegion == null)
        {
            transitionClampMinX = currentMin;
            transitionClampMaxX = currentMax;
            return;
        }

        var previousMin = GetMinCenterX(previousRegion);
        var previousMax = GetMaxCenterX(previousRegion);
        transitionClampMinX = Mathf.Min(previousMin, currentMin);
        transitionClampMaxX = Mathf.Max(previousMax, currentMax);
    }

    private float ClampCameraToTransitionRange(float cameraX)
    {
        if (transitionClampMinX > transitionClampMaxX)
        {
            return ClampCameraToRegion(cameraX, currentRegion);
        }

        return Mathf.Clamp(cameraX, transitionClampMinX, transitionClampMaxX);
    }

    private float ClampCameraToRegion(float cameraX, CameraRegion2D region)
    {
        var minCenterX = GetMinCenterX(region);
        var maxCenterX = GetMaxCenterX(region);
        if (minCenterX > maxCenterX)
        {
            return region.GetCenterX();
        }

        return Mathf.Clamp(cameraX, minCenterX, maxCenterX);
    }

    private float GetMinCenterX(CameraRegion2D region)
    {
        return region.LeftBound + GetHalfViewWidth();
    }

    private float GetMaxCenterX(CameraRegion2D region)
    {
        return region.RightBound - GetHalfViewWidth();
    }

    private float GetHalfViewWidth()
    {
        if (cachedCamera == null || !cachedCamera.orthographic)
        {
            return 0f;
        }

        return cachedCamera.orthographicSize * cachedCamera.aspect;
    }

    private static float ApplyEase(float t, CameraRegionEaseType easeType)
    {
        switch (easeType)
        {
            case CameraRegionEaseType.EaseOut:
                return 1f - Mathf.Pow(1f - t, 3f);

            case CameraRegionEaseType.EaseInOut:
                return t < 0.5f
                    ? 4f * t * t * t
                    : 1f - Mathf.Pow(-2f * t + 2f, 3f) * 0.5f;

            case CameraRegionEaseType.Linear:
            case CameraRegionEaseType.SmoothDamp:
            default:
                return t;
        }
    }

    private void OnValidate()
    {
        if (lockReleasePadding < 0f)
        {
            lockReleasePadding = 0f;
        }

        if (recenterCompleteThreshold < 0.001f)
        {
            recenterCompleteThreshold = 0.001f;
        }
    }
}
