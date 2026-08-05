using System;
using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif

[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(DeadlySurface), typeof(BoxCollider2D))]
public sealed class VariableWidthDeadlySurface : MonoBehaviour
{
    private const string GeneratedSegmentPrefix = "GeneratedSpike_";
    private const float MinimumWorldWidth = 0.5f;
    private const float MinimumOverlap = 0.2f;
    private const float MaximumOverlap = 1f;

    [Header("Width (World Units)")]
    [SerializeField, Min(MinimumWorldWidth)] private float width = 5f;
    [SerializeField, Range(MinimumOverlap, MaximumOverlap)] private float middleOverlap = 0.5f;

    [Header("Middle Variants")]
    [SerializeField] private bool randomFlipMiddle = true;
    [SerializeField] private int randomSeed = 1;

    [Header("References")]
    [SerializeField] private BoxCollider2D surfaceCollider;
    [SerializeField] private BoxCollider2D killZone;
    [SerializeField] private Transform visualRoot;
    [SerializeField] private SpriteRenderer visualStyleSource;
    [SerializeField] private Sprite leftSprite;
    [SerializeField] private Sprite middleSprite;
    [SerializeField] private Sprite rightSprite;

#if UNITY_EDITOR
    [NonSerialized] private bool editorRebuildQueued;
#endif

    public float Width => width;

    private void Reset()
    {
        AssignReferences();
        ClampSettings();

#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            Rebuild();
        }
#endif
    }

    private void OnEnable()
    {
        if (Application.isPlaying)
        {
            return;
        }

#if UNITY_EDITOR
        if (!CanModifyGeneratedHierarchy())
        {
            return;
        }

        QueueEditorRebuild();
#endif
    }

    private void OnValidate()
    {
        AssignReferences();
        ClampSettings();

        if (Application.isPlaying)
        {
            return;
        }

#if UNITY_EDITOR
        if (!CanModifyGeneratedHierarchy())
        {
            return;
        }

        QueueEditorRebuild();
#endif
    }

    [ContextMenu("Rebuild Deadly Surface")]
    public void Rebuild()
    {
        if (Application.isPlaying)
        {
            return;
        }

#if UNITY_EDITOR
        // Unity invokes ExecuteAlways callbacks while importing and saving prefab
        // assets. Their hierarchy is read-only in that context, so generation must
        // wait for a scene instance, Prefab Mode, or the prefab builder's instance.
        if (!CanModifyGeneratedHierarchy())
        {
            return;
        }
#endif

        AssignReferences();
        ClampSettings();
        if (surfaceCollider == null || killZone == null || visualRoot == null ||
            leftSprite == null || middleSprite == null || rightSprite == null)
        {
            return;
        }

        var localScaleX = GetAbsoluteWorldScaleX();
        var localWidth = width / localScaleX;
        var minimumLocalWidth = MinimumWorldWidth / localScaleX;
        if (localWidth < minimumLocalWidth)
        {
            localWidth = minimumLocalWidth;
            width = minimumLocalWidth * localScaleX;
        }

        ClearGeneratedVisuals();
        RebuildVisuals(localWidth);
        UpdateColliderWidth(surfaceCollider, localWidth);
        UpdateColliderWidth(killZone, localWidth);

#if UNITY_EDITOR
        EditorUtility.SetDirty(this);
        EditorUtility.SetDirty(surfaceCollider);
        EditorUtility.SetDirty(killZone);
#endif
    }

    [ContextMenu("Regenerate Middle Flips")]
    private void RegenerateMiddleFlips()
    {
        randomSeed = UnityEngine.Random.Range(int.MinValue, int.MaxValue);
        Rebuild();
    }

    private void AssignReferences()
    {
        if (surfaceCollider == null)
        {
            surfaceCollider = GetComponent<BoxCollider2D>();
        }

        if (killZone == null)
        {
            var killZoneTransform = transform.Find("KillZone");
            if (killZoneTransform != null)
            {
                killZone = killZoneTransform.GetComponent<BoxCollider2D>();
            }
        }

        if (visualRoot == null)
        {
            var visualRootTransform = transform.Find("VisualRoot");
            if (visualRootTransform != null)
            {
                visualRoot = visualRootTransform;
            }
        }

        if (visualStyleSource == null)
        {
            var legacyVisual = transform.Find("Visual");
            if (legacyVisual != null)
            {
                visualStyleSource = legacyVisual.GetComponent<SpriteRenderer>();
            }
        }
    }

    private void ClampSettings()
    {
        middleOverlap = Mathf.Clamp(middleOverlap, MinimumOverlap, MaximumOverlap);
        width = Mathf.Max(MinimumWorldWidth, width);
    }

    private float GetAbsoluteWorldScaleX()
    {
        return Mathf.Max(0.0001f, Mathf.Abs(transform.lossyScale.x));
    }

    private void RebuildVisuals(float localWidth)
    {
        var leftWidth = leftSprite.bounds.size.x;
        var rightWidth = rightSprite.bounds.size.x;
        var middleWidth = middleSprite.bounds.size.x;
        var halfWidth = localWidth * 0.5f;
        var minimumWidth = leftWidth + middleWidth + rightWidth;

        if (localWidth < middleWidth)
        {
            // Very narrow hazards cannot fit both caps. Keep only the original
            // middle image's left-hand content, clipped at the right edge.
            CreateCroppedMiddleSegment(
                "Middle_Clipped",
                new Vector3(0f, 0f, 0f),
                localWidth);
            return;
        }

        if (localWidth < minimumWidth)
        {
            // The caps still fit, but a full middle image does not. Anchor the
            // cropped middle between the caps so its right side is the only part cut.
            var clippedMiddleWidth = localWidth - leftWidth - rightWidth;
            CreateSegment("Left", leftSprite, new Vector3(-halfWidth + leftWidth * 0.5f, 0f, 0f), false);
            CreateCroppedMiddleSegment(
                "Middle_Clipped",
                new Vector3(-halfWidth + leftWidth + clippedMiddleWidth * 0.5f, 0f, 0f),
                clippedMiddleWidth);
            CreateSegment("Right", rightSprite, new Vector3(halfWidth - rightWidth * 0.5f, 0f, 0f), false);
            return;
        }

        var extraWidth = Mathf.Max(0f, localWidth - minimumWidth);

        // Keep a small connection overlap between the end caps and the middle run.
        // At the minimum width there is no room for that overlap, so the three
        // sprites simply meet at their bounds instead of being stretched.
        var endOverlap = Mathf.Min(
            middleOverlap,
            Mathf.Min(leftWidth, rightWidth),
            extraWidth * 0.5f);
        var middleCoverageStart = -halfWidth + leftWidth - endOverlap;
        var middleCoverageEnd = halfWidth - rightWidth + endOverlap;
        var preferredMiddleStep = Mathf.Max(0.0001f, middleWidth - middleOverlap);
        var targetMiddleCoverageWidth = middleCoverageEnd - middleCoverageStart;
        var coverageBeyondOneMiddle = targetMiddleCoverageWidth - middleWidth;
        var middleCount = 1;
        var middleStep = 0f;

        if (coverageBeyondOneMiddle > 0.0001f)
        {
            // Select a count whose calculated overlap stays in the normal range,
            // choosing the result closest to the Inspector's preferred overlap.
            var minimumCount = Mathf.CeilToInt(coverageBeyondOneMiddle / (middleWidth - MinimumOverlap)) + 1;
            var maximumCount = Mathf.FloorToInt(coverageBeyondOneMiddle / (middleWidth - MaximumOverlap)) + 1;
            if (minimumCount <= maximumCount)
            {
                var preferredCount = Mathf.RoundToInt(coverageBeyondOneMiddle / preferredMiddleStep) + 1;
                middleCount = Mathf.Clamp(preferredCount, minimumCount, maximumCount);
                middleStep = coverageBeyondOneMiddle / (middleCount - 1);
            }
        }

        CreateSegment("Left", leftSprite, new Vector3(-halfWidth + leftWidth * 0.5f, 0f, 0f), false);

        var random = new System.Random(randomSeed);
        for (var index = 0; index < middleCount; index++)
        {
            var flipX = randomFlipMiddle && random.Next(0, 2) == 1;
            var x = middleCoverageStart + middleWidth * 0.5f + index * middleStep;
            CreateSegment($"Middle_{index + 1}", middleSprite, new Vector3(x, 0f, 0f), flipX);
        }

        var lastMiddleRightEdge = middleCoverageStart + middleWidth + (middleCount - 1) * middleStep;
        if (lastMiddleRightEdge < middleCoverageEnd - 0.0001f)
        {
            // A whole number of regular segments cannot always cover the remaining
            // width while preserving the configured overlap. Add one right-aligned
            // segment as a deliberate exception so the final cap never has a gap.
            var flipX = randomFlipMiddle && random.Next(0, 2) == 1;
            var x = middleCoverageEnd - middleWidth * 0.5f;
            CreateSegment("Middle_Fill", middleSprite, new Vector3(x, 0f, 0f), flipX);
        }

        CreateSegment("Right", rightSprite, new Vector3(halfWidth - rightWidth * 0.5f, 0f, 0f), false);
    }

    private void CreateSegment(string name, Sprite sprite, Vector3 localPosition, bool flipX)
    {
        var segmentObject = new GameObject(GeneratedSegmentPrefix + name, typeof(SpriteRenderer));
        segmentObject.transform.SetParent(visualRoot, false);
        segmentObject.transform.localPosition = localPosition;

        var renderer = segmentObject.GetComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.flipX = flipX;
        ApplyVisualStyle(renderer);
    }

    private void CreateCroppedMiddleSegment(string name, Vector3 localPosition, float visibleWidth)
    {
        var segmentObject = new GameObject(GeneratedSegmentPrefix + name, typeof(SpriteRenderer));
        segmentObject.transform.SetParent(visualRoot, false);
        segmentObject.transform.localPosition = localPosition;

        var renderer = segmentObject.GetComponent<SpriteRenderer>();
        renderer.sprite = middleSprite;
        renderer.drawMode = SpriteDrawMode.Tiled;
        renderer.size = new Vector2(visibleWidth, middleSprite.bounds.size.y);
        ApplyVisualStyle(renderer);
    }

    private void ApplyVisualStyle(SpriteRenderer renderer)
    {
        if (visualStyleSource == null)
        {
            return;
        }

        renderer.sharedMaterial = visualStyleSource.sharedMaterial;
        // The source prefab uses a red tint. Variable-width spikes should show the
        // atlas' original colours, so only inherit rendering settings, not its tint.
        renderer.color = Color.white;
        renderer.sortingLayerID = visualStyleSource.sortingLayerID;
        renderer.sortingOrder = visualStyleSource.sortingOrder;
        renderer.maskInteraction = visualStyleSource.maskInteraction;
        renderer.flipY = visualStyleSource.flipY;
    }

    private void UpdateColliderWidth(BoxCollider2D collider, float localWidth)
    {
        if (collider == null)
        {
            return;
        }

        var size = collider.size;
        size.x = localWidth;
        collider.size = size;
    }

    private void ClearGeneratedVisuals()
    {
        if (visualRoot == null)
        {
            return;
        }

        for (var index = visualRoot.childCount - 1; index >= 0; index--)
        {
            var child = visualRoot.GetChild(index);
            if (!child.name.StartsWith(GeneratedSegmentPrefix, StringComparison.Ordinal))
            {
                continue;
            }

#if UNITY_EDITOR
            DestroyImmediate(child.gameObject);
#else
            Destroy(child.gameObject);
#endif
        }
    }

#if UNITY_EDITOR
    private void QueueEditorRebuild()
    {
        if (!CanModifyGeneratedHierarchy())
        {
            return;
        }

        if (editorRebuildQueued)
        {
            return;
        }

        editorRebuildQueued = true;
        EditorApplication.delayCall += RebuildQueuedEditorVisuals;
    }

    private void RebuildQueuedEditorVisuals()
    {
        editorRebuildQueued = false;
        if (this == null || Application.isPlaying || !CanModifyGeneratedHierarchy())
        {
            return;
        }

        Rebuild();
    }

    private bool CanModifyGeneratedHierarchy()
    {
        return !EditorUtility.IsPersistent(gameObject);
    }
#endif
}
