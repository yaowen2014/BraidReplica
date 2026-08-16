using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

[Serializable]
public struct CannonEjectionSettings
{
    [Min(0f)] public float distance;
    [Min(0f)] public float duration;
    [Min(0f)] public float visualClearanceDistance;

    public bool IsEnabled => distance > Mathf.Epsilon && duration > Mathf.Epsilon;

    public void Validate()
    {
        distance = Mathf.Max(0f, distance);
        duration = Mathf.Max(0f, duration);
        visualClearanceDistance = Mathf.Max(0f, visualClearanceDistance);
    }
}

public static class CannonEjectionUtility
{
    private const float MaxMonotonicEndpointSlope = 3f;

    public static Vector2 GetStartPosition(Vector2 muzzlePosition, Vector2 direction, in CannonEjectionSettings settings)
    {
        return muzzlePosition - NormalizeDirection(direction) * settings.distance;
    }

    public static Vector2 EvaluatePosition(
        Vector2 startPosition,
        Vector2 direction,
        float travelDistance,
        float duration,
        float elapsedTime,
        float exitSpeed)
    {
        if (travelDistance <= Mathf.Epsilon || duration <= Mathf.Epsilon)
        {
            return startPosition + NormalizeDirection(direction) * Mathf.Max(0f, travelDistance);
        }

        var normalizedTime = Mathf.Clamp01(elapsedTime / duration);
        var endpointSlope = Mathf.Clamp(
            Mathf.Max(0f, exitSpeed) * duration / travelDistance,
            0f,
            MaxMonotonicEndpointSlope);
        var progress = EvaluateHermiteProgress(normalizedTime, endpointSlope);
        return startPosition + NormalizeDirection(direction) * travelDistance * progress;
    }

    public static SpriteRenderer FindBarrelRenderer(Transform muzzleTransform)
    {
        return muzzleTransform != null ? muzzleTransform.GetComponentInParent<SpriteRenderer>() : null;
    }

    public static SortingGroup FindCannonSortingGroup(Transform muzzleTransform)
    {
        return muzzleTransform != null ? muzzleTransform.GetComponentInParent<SortingGroup>() : null;
    }

    public static Vector2 NormalizeDirection(Vector2 direction)
    {
        return direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector2.right;
    }

    private static float EvaluateHermiteProgress(float time, float endpointSlope)
    {
        var timeSquared = time * time;
        var timeCubed = timeSquared * time;
        var endValueBasis = -2f * timeCubed + 3f * timeSquared;
        var endTangentBasis = timeCubed - timeSquared;
        return endValueBasis + endTangentBasis * endpointSlope;
    }
}

public sealed class CannonEjectionVisualState
{
    private struct RendererSortingState
    {
        public SpriteRenderer Renderer;
        public int SortingLayerId;
        public int SortingOrder;
    }

    private readonly List<RendererSortingState> rendererStates = new();
    private SortingGroup visualSortingGroup;
    private int visualSortingGroupLayerId;
    private int visualSortingGroupOrder;
    private bool hasVisualSortingGroup;
    private bool captured;

    public void PlaceBehindBarrel(
        Transform visualRoot,
        SortingGroup cannonSortingGroup,
        SpriteRenderer barrelRenderer)
    {
        if (visualRoot == null)
        {
            return;
        }

        CaptureOriginalSorting(visualRoot);
        if (hasVisualSortingGroup && visualSortingGroup != null)
        {
            if (cannonSortingGroup == null)
            {
                return;
            }

            visualSortingGroup.sortingLayerID = cannonSortingGroup.sortingLayerID;
            visualSortingGroup.sortingOrder = cannonSortingGroup.sortingOrder - 1;
            return;
        }

        if (barrelRenderer == null || rendererStates.Count == 0)
        {
            return;
        }

        var targetSortingLayerId = cannonSortingGroup != null
            ? cannonSortingGroup.sortingLayerID
            : barrelRenderer.sortingLayerID;
        var targetSortingOrder = cannonSortingGroup != null
            ? cannonSortingGroup.sortingOrder
            : barrelRenderer.sortingOrder;
        var minimumOriginalOrder = int.MaxValue;
        var maximumOriginalOrder = int.MinValue;
        for (var i = 0; i < rendererStates.Count; i++)
        {
            minimumOriginalOrder = Mathf.Min(minimumOriginalOrder, rendererStates[i].SortingOrder);
            maximumOriginalOrder = Mathf.Max(maximumOriginalOrder, rendererStates[i].SortingOrder);
        }

        var temporaryMinimumOrder = targetSortingOrder - 1 - (maximumOriginalOrder - minimumOriginalOrder);
        for (var i = 0; i < rendererStates.Count; i++)
        {
            var state = rendererStates[i];
            if (state.Renderer == null)
            {
                continue;
            }

            state.Renderer.sortingLayerID = targetSortingLayerId;
            state.Renderer.sortingOrder = temporaryMinimumOrder + (state.SortingOrder - minimumOriginalOrder);
        }
    }

    public void RestoreOriginalSorting()
    {
        if (!captured)
        {
            return;
        }

        if (hasVisualSortingGroup && visualSortingGroup != null)
        {
            visualSortingGroup.sortingLayerID = visualSortingGroupLayerId;
            visualSortingGroup.sortingOrder = visualSortingGroupOrder;
            return;
        }

        for (var i = 0; i < rendererStates.Count; i++)
        {
            var state = rendererStates[i];
            if (state.Renderer == null)
            {
                continue;
            }

            state.Renderer.sortingLayerID = state.SortingLayerId;
            state.Renderer.sortingOrder = state.SortingOrder;
        }
    }

    private void CaptureOriginalSorting(Transform visualRoot)
    {
        if (captured)
        {
            return;
        }

        visualSortingGroup = visualRoot.GetComponent<SortingGroup>();
        if (visualSortingGroup != null)
        {
            visualSortingGroupLayerId = visualSortingGroup.sortingLayerID;
            visualSortingGroupOrder = visualSortingGroup.sortingOrder;
            hasVisualSortingGroup = true;
            captured = true;
            return;
        }

        var renderers = visualRoot.GetComponentsInChildren<SpriteRenderer>(true);
        for (var i = 0; i < renderers.Length; i++)
        {
            var renderer = renderers[i];
            if (renderer == null)
            {
                continue;
            }

            rendererStates.Add(new RendererSortingState
            {
                Renderer = renderer,
                SortingLayerId = renderer.sortingLayerID,
                SortingOrder = renderer.sortingOrder
            });
        }

        captured = true;
    }
}
