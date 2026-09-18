using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(BoxCollider2D))]
public sealed class ClimbableZone : MonoBehaviour
{
    private const float AutoAttachAreaCoverageThreshold = 0.35f;
    private const float AutoAttachHorizontalCoverageThreshold = 0.75f;
    private const float AttachSnapRangeTolerance = 0.0001f;
    private const float BoundaryDetachTolerance = 0.01f;
    private const float BottomEntryTolerance = 0.01f;
    private const float CenterAutoAttachCompletionTolerance = 0.01f;
    private const float PartialAlignmentImprovementTolerance = 0.0001f;

    public enum ClimbMovementMode
    {
        VerticalOnly,
        HorizontalAndVertical
    }

    public enum ClimbAttachMode
    {
        WhileInside,
        OnVerticalInput
    }

    public enum HorizontalAlignmentMode
    {
        ClampInsideZone,
        CenterOfZone
    }

    [SerializeField] private ClimbMovementMode movementMode = ClimbMovementMode.VerticalOnly;
    [SerializeField] private ClimbAttachMode attachMode = ClimbAttachMode.OnVerticalInput;
    [SerializeField] private HorizontalAlignmentMode horizontalAlignmentMode = HorizontalAlignmentMode.ClampInsideZone;
    [SerializeField, Min(0f)] private float attachSnapRangeX = 0.25f;
    [SerializeField, Min(0f)] private float speedMultiplier = 1f;
    [SerializeField, Min(0f)] private float detachHorizontalSpeed = 3f;

    private BoxCollider2D triggerCollider;

    public float DetachHorizontalSpeed => detachHorizontalSpeed;

    public HorizontalAlignmentMode HorizontalAlignment => horizontalAlignmentMode;

    /// <summary>
    /// Generated climbables must declare their horizontal alignment contract instead of
    /// relying on the serialized default, so they match the hand-authored prefabs.
    /// </summary>
    public void SetHorizontalAlignment(HorizontalAlignmentMode mode)
    {
        horizontalAlignmentMode = mode;
    }

    private void Awake()
    {
        EnsureTriggerCollider();
    }

    private void OnValidate()
    {
        speedMultiplier = Mathf.Max(0f, speedMultiplier);
        EnsureTriggerCollider();
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        var player = other.GetComponent<PlayerController>();
        if (player != null)
        {
            LogClimbDebug(player, $"OnTriggerEnter playerBounds={other.bounds} zoneBounds={triggerCollider.bounds}");
        }
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        var player = other.GetComponent<PlayerController>();
        if (player != null)
        {
            LogClimbDebug(player, $"OnTriggerExit playerBounds={other.bounds} zoneBounds={triggerCollider.bounds}");
        }
    }

    public bool ShouldAutoAttach(float horizontalInput, float verticalInput)
    {
        var result = attachMode switch
        {
            ClimbAttachMode.WhileInside => true,
            ClimbAttachMode.OnVerticalInput => Mathf.Abs(verticalInput) > 0.01f,
            _ => false
        };

        LogClimbDebug(
            $"ShouldAutoAttach attachMode={attachMode} h={horizontalInput:F2} v={verticalInput:F2} result={result}");
        return result;
    }

    public bool ShouldDetachFromHorizontalInput(float horizontalInput)
    {
        var result = movementMode == ClimbMovementMode.VerticalOnly && Mathf.Abs(horizontalInput) > 0.01f;
        LogClimbDebug(
            $"ShouldDetachFromHorizontalInput movementMode={movementMode} h={horizontalInput:F2} result={result}");
        return result;
    }

    public Vector2 GetClimbVelocity(
        float horizontalInput,
        float verticalInput,
        float horizontalBaseSpeed,
        float verticalBaseSpeed)
    {
        var multiplier = Mathf.Max(0f, speedMultiplier);
        var xVelocity = movementMode == ClimbMovementMode.HorizontalAndVertical
            ? horizontalInput * Mathf.Max(0f, horizontalBaseSpeed) * multiplier
            : 0f;
        return new Vector2(
            xVelocity,
            verticalInput * Mathf.Max(0f, verticalBaseSpeed) * multiplier);
    }

    public float GetBottomY()
    {
        EnsureTriggerCollider();
        return triggerCollider != null ? triggerCollider.bounds.min.y : float.NegativeInfinity;
    }

    public float GetTopY()
    {
        EnsureTriggerCollider();
        return triggerCollider != null ? triggerCollider.bounds.max.y : float.PositiveInfinity;
    }

    public bool Overlaps(Bounds playerBounds)
    {
        EnsureTriggerCollider();
        return triggerCollider != null && playerBounds.Intersects(triggerCollider.bounds);
    }

    public bool MeetsAutoAttachCoverage(Bounds playerBounds)
    {
        var areaCoverage = GetAutoAttachCoverage(playerBounds);
        var horizontalCoverage = GetHorizontalOverlapCoverage(playerBounds);
        var result = areaCoverage >= AutoAttachAreaCoverageThreshold &&
                     horizontalCoverage >= AutoAttachHorizontalCoverageThreshold;

        LogClimbDebug(
            $"MeetsAutoAttachCoverage area={areaCoverage:F2} horizontal={horizontalCoverage:F2} result={result}");
        return result;
    }

    public float GetAutoAttachCoverage(Bounds playerBounds)
    {
        EnsureTriggerCollider();
        if (triggerCollider == null)
        {
            return 0f;
        }

        var overlapWidth = Mathf.Min(playerBounds.max.x, triggerCollider.bounds.max.x) -
                           Mathf.Max(playerBounds.min.x, triggerCollider.bounds.min.x);
        var overlapHeight = Mathf.Min(playerBounds.max.y, triggerCollider.bounds.max.y) -
                            Mathf.Max(playerBounds.min.y, triggerCollider.bounds.min.y);
        if (overlapWidth <= 0f || overlapHeight <= 0f)
        {
            return 0f;
        }

        var playerArea = playerBounds.size.x * playerBounds.size.y;
        if (playerArea <= 0f)
        {
            return 0f;
        }

        var overlapArea = overlapWidth * overlapHeight;
        return overlapArea / playerArea;
    }

    public float GetHorizontalOverlapCoverage(Bounds playerBounds)
    {
        EnsureTriggerCollider();
        if (triggerCollider == null)
        {
            return 0f;
        }

        var overlapWidth = Mathf.Min(playerBounds.max.x, triggerCollider.bounds.max.x) -
                           Mathf.Max(playerBounds.min.x, triggerCollider.bounds.min.x);
        if (overlapWidth <= 0f || playerBounds.size.x <= 0f)
        {
            return 0f;
        }

        return overlapWidth / playerBounds.size.x;
    }

    public float GetHorizontalSnapX(Bounds playerBounds)
    {
        EnsureTriggerCollider();
        if (triggerCollider == null)
        {
            return playerBounds.center.x;
        }

        var zoneBounds = triggerCollider.bounds;
        var minCenterX = zoneBounds.min.x + playerBounds.extents.x;
        var maxCenterX = zoneBounds.max.x - playerBounds.extents.x;
        if (minCenterX > maxCenterX)
        {
            return zoneBounds.center.x;
        }

        return Mathf.Clamp(playerBounds.center.x, minCenterX, maxCenterX);
    }

    public float GetClimbAlignmentTargetX(Bounds playerBounds)
    {
        EnsureTriggerCollider();
        if (triggerCollider == null)
        {
            return playerBounds.center.x;
        }

        return horizontalAlignmentMode == HorizontalAlignmentMode.CenterOfZone
            ? triggerCollider.bounds.center.x
            : GetHorizontalSnapX(playerBounds);
    }

    public float GetCenterDeltaX(Bounds playerBounds)
    {
        return Mathf.Abs(playerBounds.center.x - GetClimbAlignmentTargetX(playerBounds));
    }

    public bool IsWithinAttachSnapRangeX(Bounds playerBounds)
    {
        if (horizontalAlignmentMode != HorizontalAlignmentMode.CenterOfZone)
        {
            return true;
        }

        var deltaX = GetCenterDeltaX(playerBounds);
        var result = deltaX <= attachSnapRangeX + AttachSnapRangeTolerance;
        LogClimbDebug(
            $"IsWithinAttachSnapRangeX mode={horizontalAlignmentMode} deltaX={deltaX:F3} range={attachSnapRangeX:F3} result={result}");
        return result;
    }

    public bool CanUsePartialAlignmentAssist(Bounds playerBounds)
    {
        if (!CanEnterClimbFromVerticalBounds(playerBounds))
        {
            return false;
        }

        var horizontalCoverage = GetHorizontalOverlapCoverage(playerBounds);
        if (horizontalCoverage <= 0f)
        {
            LogClimbDebug(
                $"CanUsePartialAlignmentAssist mode={horizontalAlignmentMode} horizontal={horizontalCoverage:F2} result=false");
            return false;
        }

        if (horizontalAlignmentMode != HorizontalAlignmentMode.CenterOfZone)
        {
            return true;
        }

        LogClimbDebug(
            $"CanUsePartialAlignmentAssist mode={horizontalAlignmentMode} horizontal={horizontalCoverage:F2} result=true");
        return true;
    }

    public bool CanBeginClimbFromCurrentBounds(Bounds playerBounds)
    {
        return CanBeginClimbFromCurrentBounds(playerBounds, 0f, false);
    }

    public bool CanBeginClimbFromCurrentBounds(Bounds playerBounds, float previousCenterX, bool hasPreviousCenterX)
    {
        if (!CanEnterClimbFromVerticalBounds(playerBounds))
        {
            return false;
        }

        if (!MeetsAutoAttachCoverage(playerBounds))
        {
            return false;
        }

        if (horizontalAlignmentMode != HorizontalAlignmentMode.CenterOfZone)
        {
            return IsWithinAttachSnapRangeX(playerBounds);
        }

        var deltaX = GetCenterDeltaX(playerBounds);
        var result = deltaX <= CenterAutoAttachCompletionTolerance;
        if (!result && hasPreviousCenterX)
        {
            var targetX = GetClimbAlignmentTargetX(playerBounds);
            result = Mathf.Min(previousCenterX, playerBounds.center.x) <= targetX &&
                     targetX <= Mathf.Max(previousCenterX, playerBounds.center.x);
            LogClimbDebug(
                $"CanBeginClimbFromCurrentBounds crossingCheck mode={horizontalAlignmentMode} previousX={previousCenterX:F3} " +
                $"currentX={playerBounds.center.x:F3} targetX={targetX:F3} result={result}");
        }

        LogClimbDebug(
            $"CanBeginClimbFromCurrentBounds mode={horizontalAlignmentMode} deltaX={deltaX:F3} tolerance={CenterAutoAttachCompletionTolerance:F3} result={result}");
        return result;
    }

    public bool CanEnterClimbFromVerticalBounds(Bounds playerBounds)
    {
        EnsureTriggerCollider();
        if (triggerCollider == null)
        {
            return false;
        }

        var zoneBottomY = triggerCollider.bounds.min.y;
        var result = playerBounds.min.y >= zoneBottomY - BottomEntryTolerance;
        LogClimbDebug(
            $"CanEnterClimbFromVerticalBounds playerBottom={playerBounds.min.y:F3} zoneBottom={zoneBottomY:F3} result={result}");
        return result;
    }

    public bool HasReachedPartialAlignmentCompletion(Bounds playerBounds)
    {
        if (horizontalAlignmentMode != HorizontalAlignmentMode.CenterOfZone)
        {
            var result = MeetsAutoAttachCoverage(playerBounds);
            LogClimbDebug(
                $"HasReachedPartialAlignmentCompletion mode={horizontalAlignmentMode} result={result}");
            return result;
        }

        var resultForCenteredZone = CanBeginClimbFromCurrentBounds(playerBounds);
        LogClimbDebug(
            $"HasReachedPartialAlignmentCompletion mode={horizontalAlignmentMode} result={resultForCenteredZone}");
        return resultForCenteredZone;
    }

    public bool TryGetPartialAlignmentScores(
        Bounds playerBounds,
        Bounds snappedBounds,
        out float attachScore,
        out float improvementScore)
    {
        if (horizontalAlignmentMode == HorizontalAlignmentMode.CenterOfZone)
        {
            var currentDelta = GetCenterDeltaX(playerBounds);
            var snappedDelta = GetCenterDeltaX(snappedBounds);
            improvementScore = currentDelta - snappedDelta;
            attachScore = -snappedDelta;
            var result = improvementScore > PartialAlignmentImprovementTolerance;
            LogClimbDebug(
                $"TryGetPartialAlignmentScores mode={horizontalAlignmentMode} currentDelta={currentDelta:F3} " +
                $"snappedDelta={snappedDelta:F3} improvement={improvementScore:F3} result={result}");
            return result;
        }

        var currentAreaCoverage = GetAutoAttachCoverage(playerBounds);
        var currentHorizontalCoverage = GetHorizontalOverlapCoverage(playerBounds);
        var snappedAreaCoverage = GetAutoAttachCoverage(snappedBounds);
        var snappedHorizontalCoverage = GetHorizontalOverlapCoverage(snappedBounds);
        var horizontalImprovement = snappedHorizontalCoverage - currentHorizontalCoverage;
        var areaImprovement = snappedAreaCoverage - currentAreaCoverage;
        improvementScore = horizontalImprovement * 10f + areaImprovement;
        attachScore = snappedHorizontalCoverage * 10f + snappedAreaCoverage;
        var hasImprovement = horizontalImprovement > PartialAlignmentImprovementTolerance ||
                             areaImprovement > PartialAlignmentImprovementTolerance;
        LogClimbDebug(
            $"TryGetPartialAlignmentScores mode={horizontalAlignmentMode} horizontalImprovement={horizontalImprovement:F3} " +
            $"areaImprovement={areaImprovement:F3} attachScore={attachScore:F3} result={hasImprovement}");
        return hasImprovement;
    }

    public int GetBoundaryDetachDirection(Bounds playerBounds)
    {
        if (movementMode != ClimbMovementMode.HorizontalAndVertical || triggerCollider == null)
        {
            return 0;
        }

        var zoneBounds = triggerCollider.bounds;
        if (playerBounds.min.x < zoneBounds.min.x - BoundaryDetachTolerance)
        {
            return -1;
        }

        if (playerBounds.max.x > zoneBounds.max.x + BoundaryDetachTolerance)
        {
            return 1;
        }

        return 0;
    }

    private void EnsureTriggerCollider()
    {
        if (triggerCollider == null)
        {
            triggerCollider = GetComponent<BoxCollider2D>();
        }

        if (triggerCollider != null)
        {
            triggerCollider.isTrigger = true;
        }
    }

    private void LogClimbDebug(PlayerController player, string message)
    {
        if (player == null || !player.EnableClimbDebug || !ClimbDebugLogSampling.ShouldLogCurrentMessage)
        {
            return;
        }

        Debug.Log($"[ClimbDebug][Zone:{name}] {message}", this);
    }

    private void LogClimbDebug(string message)
    {
        var player = Object.FindFirstObjectByType<PlayerController>();
        if (player == null || !player.EnableClimbDebug || !ClimbDebugLogSampling.ShouldLogCurrentMessage)
        {
            return;
        }

        Debug.Log($"[ClimbDebug][Zone:{name}] {message}", this);
    }
}

/// <summary>
/// Stable-for-the-active-scene IDs for static climb zones. Rewind records need
/// an identifier rather than a Unity object reference, while zones themselves
/// do not participate in the dynamic rewind-object registry.
/// </summary>
public static class SceneClimbZoneRewindRegistry
{
    private static readonly Dictionary<ClimbableZone, int> idsByZone = new();
    private static readonly Dictionary<int, ClimbableZone> zonesById = new();
    private static int sceneHandle = int.MinValue;

    public static int GetId(ClimbableZone zone)
    {
        EnsureCurrentScene();
        return zone != null && idsByZone.TryGetValue(zone, out var id) ? id : 0;
    }

    public static ClimbableZone Resolve(int id)
    {
        EnsureCurrentScene();
        return id != 0 && zonesById.TryGetValue(id, out var zone) ? zone : null;
    }

    private static void EnsureCurrentScene()
    {
        var activeScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (sceneHandle == activeScene.handle)
        {
            return;
        }

        sceneHandle = activeScene.handle;
        idsByZone.Clear();
        zonesById.Clear();
        var zones = Object.FindObjectsByType<ClimbableZone>(FindObjectsSortMode.None);
        System.Array.Sort(zones, (a, b) => string.CompareOrdinal(GetHierarchyKey(a.transform), GetHierarchyKey(b.transform)));
        for (var i = 0; i < zones.Length; i++)
        {
            var id = i + 1;
            idsByZone[zones[i]] = id;
            zonesById[id] = zones[i];
        }
    }

    private static string GetHierarchyKey(Transform transform)
    {
        var key = string.Empty;
        while (transform != null)
        {
            key = transform.GetSiblingIndex().ToString("D6") + "/" + transform.name + "/" + key;
            transform = transform.parent;
        }

        return key;
    }
}
