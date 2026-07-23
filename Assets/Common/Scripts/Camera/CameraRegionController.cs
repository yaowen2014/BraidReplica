using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

[DisallowMultipleComponent]
[RequireComponent(typeof(Camera))]
public sealed class CameraRegionController : MonoBehaviour
{
    private const float MovementEpsilon = 0.001f;

    [SerializeField] private Transform target;
    [SerializeField] private bool autoResolveTarget = true;
    [SerializeField] private bool autoFindRegions = true;
    [SerializeField] private List<CameraRegion2D> regions = new();
    [FormerlySerializedAs("panToRegionLeftSpeed")]
    [SerializeField, Min(0.01f)] private float panTransitionSpeed = 10f;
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
    private Vector2 transitionTarget;
    private Vector2 transitionClampMin;
    private Vector2 transitionClampMax;
    private Vector2 smoothDampVelocity;
    private Vector2 transitionDirection;
    private bool smoothFollowAfterTransition;

    public CameraRegionControllerState CurrentState => currentState;
    public CameraRegion2D CurrentRegion => currentRegion;
    public Vector2 CurrentTransitionTarget => transitionTarget;
    public float CurrentTransitionTargetX => transitionTarget.x;
    public float CurrentTransitionTargetY => transitionTarget.y;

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
        if (!TryResolveRuntimeReferences() || (targetPlayer != null && targetPlayer.IsDead))
        {
            return;
        }

        var targetPosition = target.position;
        var playerDelta = hasPreviousTargetPosition
            ? (Vector2)(targetPosition - previousTargetPosition)
            : Vector2.zero;
        var resolvedRegion = ResolveCurrentRegion(targetPosition, playerDelta);

        if (resolvedRegion != currentRegion)
        {
            HandleRegionChange(resolvedRegion, playerDelta);
        }
        else if (currentRegion == null)
        {
            RecordTargetPosition(targetPosition);
            return;
        }

        var nextPosition = ComputeNextCameraPosition(targetPosition, playerDelta);
        transform.position = new Vector3(nextPosition.x, nextPosition.y, fixedZ);
        RecordTargetPosition(targetPosition);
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

    private void RecordTargetPosition(Vector3 targetPosition)
    {
        previousTargetPosition = targetPosition;
        hasPreviousTargetPosition = true;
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

    private CameraRegion2D ResolveCurrentRegion(Vector3 targetPosition, Vector2 playerDelta)
    {
        CameraRegion2D best = null;

        for (var i = 0; i < regions.Count; i++)
        {
            var region = regions[i];
            if (!IsUsable(region) || !region.Contains(targetPosition) || IsWaitingForEntryActivation(region, targetPosition, playerDelta))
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

        if (IsUsable(currentRegion))
        {
            return currentRegion;
        }

        return ResolveNearestRegion(targetPosition);
    }

    private bool IsWaitingForEntryActivation(CameraRegion2D region, Vector3 playerPosition, Vector2 playerDelta)
    {
        if (region == currentRegion)
        {
            return false;
        }

        if (playerDelta.x > MovementEpsilon
            && region.EnterFromLeftActivationOffset > 0f
            && playerPosition.x < region.LeftBound + region.EnterFromLeftActivationOffset)
        {
            return true;
        }

        if (!region.UseVerticalBounds)
        {
            return false;
        }

        if (playerDelta.y > MovementEpsilon
            && region.EnterFromBottomActivationOffset > 0f
            && playerPosition.y < region.BottomBound + region.EnterFromBottomActivationOffset)
        {
            return true;
        }

        return playerDelta.y < -MovementEpsilon
               && region.EnterFromTopActivationOffset > 0f
               && playerPosition.y > region.TopBound - region.EnterFromTopActivationOffset;
    }

    private static bool IsBetterContainedRegion(CameraRegion2D candidate, CameraRegion2D currentBest)
    {
        const float epsilon = 0.001f;
        var leftComparison = CompareFloat(candidate.LeftBound, currentBest.LeftBound, epsilon);
        if (leftComparison != 0)
        {
            return leftComparison > 0;
        }

        var rightComparison = CompareFloat(candidate.RightBound, currentBest.RightBound, epsilon);
        if (rightComparison != 0)
        {
            return rightComparison > 0;
        }

        if (candidate.UseVerticalBounds
            && currentBest.UseVerticalBounds
            && RangesOverlap(candidate.BottomBound, candidate.TopBound, currentBest.BottomBound, currentBest.TopBound))
        {
            var bottomComparison = CompareFloat(candidate.BottomBound, currentBest.BottomBound, epsilon);
            if (bottomComparison != 0)
            {
                return bottomComparison < 0;
            }
        }

        if (candidate.Priority != currentBest.Priority)
        {
            return candidate.Priority > currentBest.Priority;
        }

        var centerXComparison = CompareFloat(candidate.GetCenterX(), currentBest.GetCenterX(), epsilon);
        if (centerXComparison != 0)
        {
            return centerXComparison > 0;
        }

        var centerYComparison = CompareFloat(candidate.GetCenterY(), currentBest.GetCenterY(), epsilon);
        if (centerYComparison != 0)
        {
            return centerYComparison < 0;
        }

        return string.CompareOrdinal(candidate.RegionId, currentBest.RegionId) < 0;
    }

    private static int CompareFloat(float left, float right, float epsilon)
    {
        if (left > right + epsilon)
        {
            return 1;
        }

        return left < right - epsilon ? -1 : 0;
    }

    private static bool RangesOverlap(float minA, float maxA, float minB, float maxB)
    {
        return minA <= maxB && minB <= maxA;
    }

    private CameraRegion2D ResolveNearestRegion(Vector3 targetPosition)
    {
        CameraRegion2D nearest = null;
        var nearestDistance = float.PositiveInfinity;

        for (var i = 0; i < regions.Count; i++)
        {
            var region = regions[i];
            if (!IsUsable(region))
            {
                continue;
            }

            var distance = DistanceToRegionSquared(region, targetPosition);
            if (distance < nearestDistance - MovementEpsilon
                || (Mathf.Abs(distance - nearestDistance) <= MovementEpsilon && (nearest == null || IsBetterContainedRegion(region, nearest))))
            {
                nearest = region;
                nearestDistance = distance;
            }
        }

        return nearest;
    }

    private static bool IsUsable(CameraRegion2D region)
    {
        return region != null && region.isActiveAndEnabled && region.gameObject.activeInHierarchy;
    }

    private static float DistanceToRegionSquared(CameraRegion2D region, Vector3 targetPosition)
    {
        var closestX = Mathf.Clamp(targetPosition.x, region.LeftBound, region.RightBound);
        var closestY = region.UseVerticalBounds
            ? Mathf.Clamp(targetPosition.y, region.BottomBound, region.TopBound)
            : targetPosition.y;
        return ((Vector2)targetPosition - new Vector2(closestX, closestY)).sqrMagnitude;
    }

    private void HandleRegionChange(CameraRegion2D nextRegion, Vector2 playerDelta)
    {
        previousRegion = currentRegion;
        currentRegion = nextRegion;
        smoothDampVelocity = Vector2.zero;
        smoothFollowAfterTransition = false;

        if (currentRegion == null)
        {
            return;
        }

        if (previousRegion == null)
        {
            currentState = DeriveFollowState(ComputeClampedFollowPosition(currentRegion, target.position), currentRegion);
            return;
        }

        transitionDirection = DetermineTransitionDirection(previousRegion, currentRegion, playerDelta);
        if (TryStartConfiguredTransition())
        {
            return;
        }

        currentState = DeriveFollowState(ComputeClampedFollowPosition(currentRegion, target.position), currentRegion);
    }

    private static Vector2 DetermineTransitionDirection(CameraRegion2D fromRegion, CameraRegion2D toRegion, Vector2 playerDelta)
    {
        var direction = new Vector2(toRegion.GetCenterX() - fromRegion.GetCenterX(), toRegion.GetCenterY() - fromRegion.GetCenterY());
        if (Mathf.Abs(direction.x) <= MovementEpsilon)
        {
            direction.x = playerDelta.x;
        }

        if (Mathf.Abs(direction.y) <= MovementEpsilon)
        {
            direction.y = playerDelta.y;
        }

        return direction;
    }

    private bool TryStartConfiguredTransition()
    {
        var movingRight = transitionDirection.x > MovementEpsilon;
        var movingLeft = transitionDirection.x < -MovementEpsilon;
        var movingUp = transitionDirection.y > MovementEpsilon;
        var movingDown = transitionDirection.y < -MovementEpsilon;

        var hasConfiguredRule = (movingRight && currentRegion.EnterFromLeftRule == CameraRegionTransitionRule.AlignRegionLeft)
                                || (movingLeft && ((previousRegion != null && previousRegion.ExitToLeftRule == CameraRegionTransitionRule.RecenterPlayer)
                                                   || currentRegion.EnterFromRightRule == CameraRegionTransitionRule.RecenterPlayer))
                                || (movingUp && ((previousRegion != null && previousRegion.ExitToTopRule == CameraRegionTransitionRule.RecenterPlayer)
                                                 || currentRegion.EnterFromBottomRule == CameraRegionTransitionRule.AlignRegionBottom))
                                || (movingDown && ((previousRegion != null && previousRegion.ExitToBottomRule == CameraRegionTransitionRule.RecenterPlayer)
                                                   || currentRegion.EnterFromTopRule == CameraRegionTransitionRule.AlignRegionTop));
        if (!hasConfiguredRule)
        {
            return false;
        }

        BeginPanToRegion();
        return true;
    }

    private void BeginPanToRegion()
    {
        currentState = CameraRegionControllerState.PanToRegion;
        ComputePanTransitionClampRange(currentRegion);
        transitionTarget = ComputeClampedFollowPosition(currentRegion, target.position);
        smoothDampVelocity = Vector2.zero;
    }

    private Vector2 ComputeNextCameraPosition(Vector3 targetPosition, Vector2 playerDelta)
    {
        if (currentRegion == null)
        {
            return new Vector2(transform.position.x, transform.position.y);
        }

        return currentState == CameraRegionControllerState.PanToRegion
            ? UpdatePanToRegion(targetPosition, playerDelta)
            : UpdateBoundedFollow(targetPosition);
    }

    private Vector2 UpdatePanToRegion(Vector3 playerPosition, Vector2 playerDelta)
    {
        transitionTarget = ComputeClampedFollowPosition(currentRegion, playerPosition);
        var nextPosition = Vector2.MoveTowards(
            new Vector2(transform.position.x, transform.position.y),
            transitionTarget,
            panTransitionSpeed * Time.deltaTime);
        nextPosition = ClampCameraToTransitionRange(nextPosition);

        if (playerDelta.sqrMagnitude <= MovementEpsilon * MovementEpsilon
            && Vector2.Distance(nextPosition, transitionTarget) <= recenterCompleteThreshold)
        {
            return CompletePanToRegion(nextPosition);
        }

        return nextPosition;
    }

    private Vector2 CompletePanToRegion(Vector2 currentPosition)
    {
        smoothDampVelocity = Vector2.zero;
        smoothFollowAfterTransition = true;
        currentState = DeriveFollowState(ComputeClampedFollowPosition(currentRegion, target.position), currentRegion);
        return ClampCameraToRegion(currentPosition, currentRegion);
    }

    private Vector2 UpdateBoundedFollow(Vector3 playerPosition)
    {
        var followPosition = ComputeClampedFollowPosition(currentRegion, playerPosition);
        currentState = DeriveFollowState(followPosition, currentRegion);

        if (!smoothFollowAfterTransition)
        {
            return followPosition;
        }

        var nextPosition = Vector2.SmoothDamp(
            new Vector2(transform.position.x, transform.position.y),
            followPosition,
            ref smoothDampVelocity,
            Mathf.Max(0.01f, currentRegion.TransitionDuration),
            Mathf.Infinity,
            Time.deltaTime);
        nextPosition = ClampCameraToRegion(nextPosition, currentRegion);
        if (Vector2.Distance(nextPosition, followPosition) <= recenterCompleteThreshold)
        {
            smoothFollowAfterTransition = false;
            smoothDampVelocity = Vector2.zero;
        }

        return nextPosition;
    }

    private CameraRegionControllerState DeriveFollowState(Vector2 cameraPosition, CameraRegion2D region)
    {
        GetCameraCenterRange(region, out var min, out var max);
        var isBoundedX = Mathf.Abs(cameraPosition.x - min.x) <= MovementEpsilon
                         || Mathf.Abs(cameraPosition.x - max.x) <= MovementEpsilon;
        var isBoundedY = region.UseVerticalBounds
                         && (Mathf.Abs(cameraPosition.y - min.y) <= MovementEpsilon
                             || Mathf.Abs(cameraPosition.y - max.y) <= MovementEpsilon);
        return isBoundedX || isBoundedY
            ? CameraRegionControllerState.BoundedFollow
            : CameraRegionControllerState.CenterFollow;
    }

    private Vector2 ComputeClampedFollowPosition(CameraRegion2D region, Vector3 playerPosition)
    {
        GetCameraCenterRange(region, out var min, out var max);
        return new Vector2(
            Mathf.Clamp(playerPosition.x, min.x, max.x),
            Mathf.Clamp(playerPosition.y, min.y, max.y));
    }

    private void ComputePanTransitionClampRange(CameraRegion2D region)
    {
        GetCameraCenterRange(region, out var currentMin, out var currentMax);
        if (previousRegion == null)
        {
            transitionClampMin = currentMin;
            transitionClampMax = currentMax;
            return;
        }

        GetCameraCenterRange(previousRegion, out var previousMin, out var previousMax);
        transitionClampMin = Vector2.Min(previousMin, currentMin);
        transitionClampMax = Vector2.Max(previousMax, currentMax);
    }

    private Vector2 ClampCameraToTransitionRange(Vector2 cameraPosition)
    {
        return new Vector2(
            Mathf.Clamp(cameraPosition.x, transitionClampMin.x, transitionClampMax.x),
            Mathf.Clamp(cameraPosition.y, transitionClampMin.y, transitionClampMax.y));
    }

    private Vector2 ClampCameraToRegion(Vector2 cameraPosition, CameraRegion2D region)
    {
        GetCameraCenterRange(region, out var min, out var max);
        return new Vector2(
            Mathf.Clamp(cameraPosition.x, min.x, max.x),
            Mathf.Clamp(cameraPosition.y, min.y, max.y));
    }

    private void GetCameraCenterRange(CameraRegion2D region, out Vector2 min, out Vector2 max)
    {
        var minX = region.LeftBound + GetHalfViewWidth();
        var maxX = region.RightBound - GetHalfViewWidth();
        if (minX > maxX)
        {
            minX = maxX = region.GetCenterX();
        }

        var minY = fixedY;
        var maxY = fixedY;
        if (region.UseVerticalBounds)
        {
            minY = region.BottomBound + GetHalfViewHeight();
            maxY = region.TopBound - GetHalfViewHeight();
            if (minY > maxY)
            {
                minY = maxY = region.GetCenterY();
            }
        }

        min = new Vector2(minX, minY);
        max = new Vector2(maxX, maxY);
    }

    private float GetHalfViewWidth()
    {
        return cachedCamera == null || !cachedCamera.orthographic
            ? 0f
            : cachedCamera.orthographicSize * cachedCamera.aspect;
    }

    private float GetHalfViewHeight()
    {
        return cachedCamera == null || !cachedCamera.orthographic ? 0f : cachedCamera.orthographicSize;
    }

    private void OnValidate()
    {
        panTransitionSpeed = Mathf.Max(0.01f, panTransitionSpeed);
        recenterCompleteThreshold = Mathf.Max(0.001f, recenterCompleteThreshold);
    }
}
