using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

[DefaultExecutionOrder(-1000)]
[DisallowMultipleComponent]
[RequireComponent(typeof(Camera))]
public sealed class CameraRegionController : MonoBehaviour
{
    private const float ComparisonEpsilon = 0.001f;

    [SerializeField] private Transform target;
    [SerializeField] private bool autoResolveTarget = true;
    [SerializeField] private bool autoFindRegions = true;
    [SerializeField] private List<CameraRegion2D> regions = new();
    [FormerlySerializedAs("panToRegionLeftSpeed")]
    [SerializeField, Min(0.01f)] private float panTransitionSpeed = 10f;
    [SerializeField, Min(0.001f)] private float recenterCompleteThreshold = 0.05f;

    private Camera cachedCamera;
    private PlayerController targetPlayer;
    private float fixedZ;
    private float unboundedFollowY;
    private CameraRegion2D currentRegion;
    private CameraRegion2D previousRegion;
    private CameraRegionControllerState currentState;
    private Vector2 transitionTarget;
    private Vector2 transitionClampMin;
    private Vector2 transitionClampMax;
    private Vector2 smoothDampVelocity;
    private bool hasTransitionClamp;
    private bool smoothFollowAfterTransition;
    private bool hasCompletedInitialPositioning;

    public CameraRegionControllerState CurrentState => currentState;
    public CameraRegion2D CurrentRegion => currentRegion;
    public Vector2 CurrentTransitionTarget => transitionTarget;
    public float CurrentTransitionTargetX => transitionTarget.x;
    public float CurrentTransitionTargetY => transitionTarget.y;

    private void Awake()
    {
        cachedCamera = GetComponent<Camera>();
        fixedZ = transform.position.z;
        unboundedFollowY = transform.position.y;
        currentState = CameraRegionControllerState.CenterFollow;

        RefreshRegions();
    }

    private void OnEnable()
    {
        hasCompletedInitialPositioning = false;
    }

    private void LateUpdate()
    {
        if (!TryResolveRuntimeReferences() || (targetPlayer != null && targetPlayer.IsDead))
        {
            return;
        }

        var targetPosition = target.position;
        var resolvedRegion = ResolveCurrentRegion(targetPosition);
        if (!hasCompletedInitialPositioning)
        {
            // Establish the scene-entry camera baseline without treating it as gameplay motion.
            ApplyInitialPosition(resolvedRegion, targetPosition);
            return;
        }

        if (resolvedRegion != currentRegion)
        {
            HandleRegionChange(resolvedRegion);
        }

        var nextPosition = ComputeNextCameraPosition(targetPosition);
        transform.position = new Vector3(nextPosition.x, nextPosition.y, fixedZ);
    }

    private void ApplyInitialPosition(CameraRegion2D resolvedRegion, Vector3 targetPosition)
    {
        previousRegion = null;
        currentRegion = resolvedRegion;
        transitionTarget = Vector2.zero;
        transitionClampMin = Vector2.zero;
        transitionClampMax = Vector2.zero;
        smoothDampVelocity = Vector2.zero;
        hasTransitionClamp = false;
        smoothFollowAfterTransition = false;

        var initialPosition = ComputeDesiredCameraPosition(targetPosition);
        currentState = currentRegion == null
            ? CameraRegionControllerState.CenterFollow
            : DeriveFollowState(initialPosition, currentRegion);
        transform.position = new Vector3(initialPosition.x, initialPosition.y, fixedZ);
        hasCompletedInitialPositioning = true;
    }

    public void RefreshRegions()
    {
        if (!autoFindRegions)
        {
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
            if (!IsUsable(region)
                || !region.Contains(targetPosition)
                || !region.IsActivationSatisfied(targetPosition))
            {
                continue;
            }

            if (best == null || IsBetterCandidate(region, best))
            {
                best = region;
            }
        }

        return best;
    }

    private static bool IsBetterCandidate(CameraRegion2D candidate, CameraRegion2D currentBest)
    {
        var leftComparison = CompareFloat(candidate.LeftBound, currentBest.LeftBound);
        if (leftComparison != 0)
        {
            return leftComparison > 0;
        }

        var topComparison = CompareFloat(candidate.TopBound, currentBest.TopBound);
        if (topComparison != 0)
        {
            return topComparison < 0;
        }

        return string.CompareOrdinal(candidate.RegionId, currentBest.RegionId) < 0;
    }

    private static int CompareFloat(float left, float right)
    {
        if (left > right + ComparisonEpsilon)
        {
            return 1;
        }

        return left < right - ComparisonEpsilon ? -1 : 0;
    }

    private static bool IsUsable(CameraRegion2D region)
    {
        return region != null && region.isActiveAndEnabled && region.gameObject.activeInHierarchy;
    }

    private void HandleRegionChange(CameraRegion2D nextRegion)
    {
        previousRegion = currentRegion;
        currentRegion = nextRegion;
        smoothDampVelocity = Vector2.zero;
        smoothFollowAfterTransition = false;

        if (currentRegion == null)
        {
            unboundedFollowY = transform.position.y;
        }

        BeginPanToResolvedTarget();
    }

    private void BeginPanToResolvedTarget()
    {
        currentState = CameraRegionControllerState.PanToTarget;
        ComputePanTransitionClampRange();
        transitionTarget = ComputeDesiredCameraPosition(target.position);
        smoothDampVelocity = Vector2.zero;
    }

    private Vector2 ComputeNextCameraPosition(Vector3 targetPosition)
    {
        return currentState == CameraRegionControllerState.PanToTarget
            ? UpdatePanToTarget(targetPosition)
            : UpdateFollow(targetPosition);
    }

    private Vector2 UpdatePanToTarget(Vector3 targetPosition)
    {
        transitionTarget = ComputeDesiredCameraPosition(targetPosition);
        var nextPosition = Vector2.MoveTowards(
            new Vector2(transform.position.x, transform.position.y),
            transitionTarget,
            panTransitionSpeed * Time.deltaTime);
        if (hasTransitionClamp)
        {
            nextPosition = ClampCameraToTransitionRange(nextPosition);
        }

        return Vector2.Distance(nextPosition, transitionTarget) <= recenterCompleteThreshold
            ? CompletePan(nextPosition)
            : nextPosition;
    }

    private Vector2 CompletePan(Vector2 currentPosition)
    {
        smoothDampVelocity = Vector2.zero;
        if (currentRegion == null)
        {
            currentState = CameraRegionControllerState.CenterFollow;
            return currentPosition;
        }

        smoothFollowAfterTransition = true;
        currentState = DeriveFollowState(ComputeClampedFollowPosition(currentRegion, target.position), currentRegion);
        return ClampCameraToRegion(currentPosition, currentRegion);
    }

    private Vector2 UpdateFollow(Vector3 targetPosition)
    {
        if (currentRegion == null)
        {
            currentState = CameraRegionControllerState.CenterFollow;
            return new Vector2(targetPosition.x, unboundedFollowY);
        }

        var followPosition = ComputeClampedFollowPosition(currentRegion, targetPosition);
        currentState = DeriveFollowState(followPosition, currentRegion);
        if (!smoothFollowAfterTransition)
        {
            return followPosition;
        }

        var nextPosition = Vector2.SmoothDamp(
            new Vector2(transform.position.x, transform.position.y),
            followPosition,
            ref smoothDampVelocity,
            currentRegion.TransitionDuration,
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

    private Vector2 ComputeDesiredCameraPosition(Vector3 targetPosition)
    {
        return currentRegion == null
            ? new Vector2(targetPosition.x, unboundedFollowY)
            : ComputeClampedFollowPosition(currentRegion, targetPosition);
    }

    private CameraRegionControllerState DeriveFollowState(Vector2 cameraPosition, CameraRegion2D region)
    {
        GetCameraCenterRange(region, out var min, out var max);
        var isBoundedX = Mathf.Abs(cameraPosition.x - min.x) <= ComparisonEpsilon
                         || Mathf.Abs(cameraPosition.x - max.x) <= ComparisonEpsilon;
        var isBoundedY = Mathf.Abs(cameraPosition.y - min.y) <= ComparisonEpsilon
                         || Mathf.Abs(cameraPosition.y - max.y) <= ComparisonEpsilon;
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

    private void ComputePanTransitionClampRange()
    {
        hasTransitionClamp = previousRegion != null && currentRegion != null;
        if (!hasTransitionClamp)
        {
            return;
        }

        GetCameraCenterRange(previousRegion, out var previousMin, out var previousMax);
        GetCameraCenterRange(currentRegion, out var currentMin, out var currentMax);
        // A new transition may interrupt an earlier one while the camera is still outside both regions.
        var currentCameraPosition = new Vector2(transform.position.x, transform.position.y);
        transitionClampMin = Vector2.Min(Vector2.Min(previousMin, currentMin), currentCameraPosition);
        transitionClampMax = Vector2.Max(Vector2.Max(previousMax, currentMax), currentCameraPosition);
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

        var minY = region.BottomBound + GetHalfViewHeight();
        var maxY = region.TopBound - GetHalfViewHeight();
        if (minY > maxY)
        {
            minY = maxY = region.GetCenterY();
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
