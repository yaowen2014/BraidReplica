using System.Linq;
using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif

[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider2D), typeof(ClimbableZone))]
[SelectionBase]
public sealed class VariableWidthWideFence : MonoBehaviour
{
    private const string FenceAtlasPath = "Assets/Images/Environment/Fence/FenceSprite.png";
    private const string FullSpriteName = "Fence_Full";
    private const string VisualRootName = "VisualRoot";
    private const string FullSegmentsRootName = "FullSegments";
    private const int MinWidthUnits = 2;
    private const int MaxWidthUnits = 80;
    private const int FullSegmentWidthUnits = 12;
    private const int MinHeightUnits = 6;
    private const int MaxHeightUnits = 25;
    private const float DefaultHeightUnitWorldSize = 0.2525f;

    [SerializeField, Range(MinWidthUnits, MaxWidthUnits)] private int widthUnits = 20;
    [SerializeField, Min(0f)] private float horizontalOverlapWorldUnits = 0.25f;
    [SerializeField, Range(MinHeightUnits, MaxHeightUnits)] private int heightUnits = MaxHeightUnits;
    [SerializeField, Min(0.001f)] private float heightUnitWorldSize = DefaultHeightUnitWorldSize;
    [SerializeField, Min(1f)] private float minBodyHeightPixels = 16f;
    [SerializeField] private Sprite fullSprite;
    [SerializeField] private Transform visualRoot;
    [SerializeField] private Transform fullSegmentsRoot;
    [SerializeField] private VariableWidthFence tailFence;
    [SerializeField] private BoxCollider2D triggerCollider;
    [SerializeField] private string sortingLayerName = "Default";
    [SerializeField] private int sortingOrder;
    [SerializeField] private bool autoUpdateCollider = true;

    [System.NonSerialized] private Sprite generatedFullSegmentSprite;

#if UNITY_EDITOR
    [System.NonSerialized] private bool editorRebuildQueued;
#endif

    public int WidthUnits
    {
        get => widthUnits;
        set
        {
            widthUnits = Mathf.Clamp(value, MinWidthUnits, MaxWidthUnits);
            Rebuild();
        }
    }

    public int HeightUnits
    {
        get => heightUnits;
        set
        {
            heightUnits = Mathf.Clamp(value, MinHeightUnits, MaxHeightUnits);
            Rebuild();
        }
    }

    private void Reset()
    {
        widthUnits = 20;
        heightUnits = MaxHeightUnits;
        heightUnitWorldSize = DefaultHeightUnitWorldSize;
        horizontalOverlapWorldUnits = 0.25f;
        EnsureReferences();
        TryAssignDefaultSprite();
        Rebuild();
    }

    private void OnEnable()
    {
#if UNITY_EDITOR
        if (IsPrefabAsset())
        {
            return;
        }
#endif

        if (Application.isPlaying)
        {
            Rebuild();
            return;
        }

#if UNITY_EDITOR
        QueueEditorRebuild();
#endif
    }

    private void OnDisable()
    {
        DestroyGeneratedFullSegmentSprite();
    }

    private void OnValidate()
    {
        widthUnits = Mathf.Clamp(widthUnits, MinWidthUnits, MaxWidthUnits);
        horizontalOverlapWorldUnits = Mathf.Max(0f, horizontalOverlapWorldUnits);
        heightUnits = Mathf.Clamp(heightUnits, MinHeightUnits, MaxHeightUnits);
        heightUnitWorldSize = Mathf.Max(0.001f, heightUnitWorldSize);
        minBodyHeightPixels = Mathf.Max(1f, minBodyHeightPixels);

        EnsureReferences();
        TryAssignDefaultSprite();

        if (Application.isPlaying)
        {
            Rebuild();
            return;
        }

#if UNITY_EDITOR
        QueueEditorRebuild();
#endif
    }

    [ContextMenu("Rebuild Wide Fence")]
    public void Rebuild()
    {
#if UNITY_EDITOR
        if (IsPrefabAsset())
        {
            return;
        }
#endif

        EnsureReferences();
        TryAssignDefaultSprite();

        if (visualRoot == null || fullSegmentsRoot == null || tailFence == null || fullSprite == null)
        {
            return;
        }

        widthUnits = Mathf.Clamp(widthUnits, MinWidthUnits, MaxWidthUnits);
        heightUnits = Mathf.Clamp(heightUnits, MinHeightUnits, MaxHeightUnits);

        var fullSegmentCount = Mathf.FloorToInt((widthUnits - MinWidthUnits) / (float)FullSegmentWidthUnits);
        var tailWidthUnits = widthUnits - fullSegmentCount * FullSegmentWidthUnits;

        ConfigureTailFence(tailWidthUnits);
        ClearFullSegments();

        var fullSegmentSprite = GetFullSegmentSprite();
        if (fullSegmentSprite == null)
        {
            return;
        }

        var nextVisualLeft = 0f;
        for (var index = 0; index < fullSegmentCount; index++)
        {
            var segmentRenderer = CreateFullSegment(index + 1, fullSegmentSprite);
            if (segmentRenderer == null || !TryGetVisibleBoundsInRootSpace(segmentRenderer.transform, out var segmentBounds))
            {
                continue;
            }

            MoveScopeVisualLeftTo(segmentRenderer.transform, segmentBounds.min.x, nextVisualLeft);
            if (TryGetVisibleBoundsInRootSpace(segmentRenderer.transform, out segmentBounds))
            {
                nextVisualLeft = segmentBounds.max.x - horizontalOverlapWorldUnits;
            }
        }

        var tailTransform = tailFence.transform;
        tailTransform.localPosition = Vector3.zero;
        if (TryGetVisibleBoundsInRootSpace(tailTransform, out var tailBounds))
        {
            MoveScopeVisualLeftTo(tailTransform, tailBounds.min.x, nextVisualLeft);
        }

        if (autoUpdateCollider)
        {
            UpdateColliderFromVisualBounds();
        }
    }

    private void ConfigureTailFence(int tailWidthUnits)
    {
        tailFence.WidthUnits = tailWidthUnits;
        tailFence.HeightUnits = heightUnits;

        var tailCollider = tailFence.GetComponent<BoxCollider2D>();
        if (tailCollider != null)
        {
            tailCollider.enabled = false;
        }

        var tailClimbableZone = tailFence.GetComponent<ClimbableZone>();
        if (tailClimbableZone != null)
        {
            tailClimbableZone.enabled = false;
        }
    }

    private Sprite GetFullSegmentSprite()
    {
        DestroyGeneratedFullSegmentSprite();

        var cropHeightPixels = GetCroppedHeightPixels(fullSprite);
        if (Mathf.Approximately(cropHeightPixels, fullSprite.rect.height))
        {
            return fullSprite;
        }

        generatedFullSegmentSprite = CreateCroppedSprite(fullSprite, fullSprite.rect.width, cropHeightPixels, Vector2.zero);
        return generatedFullSegmentSprite;
    }

    private float GetCroppedHeightPixels(Sprite sourceSprite)
    {
        var cropHeightPixels = (MaxHeightUnits - heightUnits) * heightUnitWorldSize * sourceSprite.pixelsPerUnit;
        var maxCropHeightPixels = Mathf.Max(0f, sourceSprite.rect.height - minBodyHeightPixels);
        cropHeightPixels = Mathf.Clamp(cropHeightPixels, 0f, maxCropHeightPixels);
        return Mathf.Max(1f, sourceSprite.rect.height - cropHeightPixels);
    }

    private SpriteRenderer CreateFullSegment(int segmentIndex, Sprite segmentSprite)
    {
        var segmentObject = new GameObject($"FullSegment_{segmentIndex}");
        var segmentTransform = segmentObject.transform;
        segmentTransform.SetParent(fullSegmentsRoot, false);

#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            segmentObject.hideFlags = HideFlags.DontSaveInEditor;
        }
#endif

        var renderer = segmentObject.AddComponent<SpriteRenderer>();
        renderer.sprite = segmentSprite;
        ApplySegmentAppearance(renderer);
        AlignSegmentBottomToTailBody(segmentTransform, renderer);
        return renderer;
    }

    private void AlignSegmentBottomToTailBody(Transform segmentTransform, SpriteRenderer segmentRenderer)
    {
        var tailBodyRenderer = GetTailBodyRenderer();
        if (tailBodyRenderer == null)
        {
            return;
        }

        var tailBodyBounds = GetRendererBoundsInRootSpace(tailBodyRenderer);
        var segmentBounds = GetRendererBoundsInRootSpace(segmentRenderer);
        var deltaInRootSpace = tailBodyBounds.min.y - segmentBounds.min.y;
        segmentTransform.position += transform.TransformVector(new Vector3(0f, deltaInRootSpace, 0f));
    }

    private void ApplySegmentAppearance(SpriteRenderer renderer)
    {
        var tailBodyRenderer = GetTailBodyRenderer();
        if (tailBodyRenderer == null)
        {
            renderer.sortingLayerName = sortingLayerName;
            renderer.sortingOrder = sortingOrder;
            return;
        }

        renderer.sortingLayerName = tailBodyRenderer.sortingLayerName;
        renderer.sortingOrder = tailBodyRenderer.sortingOrder;
        renderer.color = tailBodyRenderer.color;
        renderer.flipX = tailBodyRenderer.flipX;
        renderer.flipY = tailBodyRenderer.flipY;
        renderer.maskInteraction = tailBodyRenderer.maskInteraction;
        renderer.spriteSortPoint = tailBodyRenderer.spriteSortPoint;
        renderer.sharedMaterials = tailBodyRenderer.sharedMaterials;
    }

    private SpriteRenderer GetTailBodyRenderer()
    {
        if (tailFence == null)
        {
            return null;
        }

        var bodyTransform = tailFence.transform.Find("VisualRoot/FullFence");
        return bodyTransform != null ? bodyTransform.GetComponent<SpriteRenderer>() : null;
    }

    private void ClearFullSegments()
    {
        if (fullSegmentsRoot != null)
        {
            for (var index = fullSegmentsRoot.childCount - 1; index >= 0; index--)
            {
                var child = fullSegmentsRoot.GetChild(index).gameObject;
                if (Application.isPlaying)
                {
                    Destroy(child);
                }
                else
                {
                    DestroyImmediate(child);
                }
            }
        }

        DestroyGeneratedFullSegmentSprite();
    }

    private void DestroyGeneratedFullSegmentSprite()
    {
        if (generatedFullSegmentSprite == null)
        {
            return;
        }

        if (Application.isPlaying)
        {
            Destroy(generatedFullSegmentSprite);
        }
        else
        {
            DestroyImmediate(generatedFullSegmentSprite);
        }

        generatedFullSegmentSprite = null;
    }

    private static Sprite CreateCroppedSprite(Sprite sourceSprite, float widthPixels, float heightPixels, Vector2 pivot)
    {
        var croppedRect = new Rect(sourceSprite.rect.x, sourceSprite.rect.y, widthPixels, heightPixels);
        var sprite = Sprite.Create(
            sourceSprite.texture,
            croppedRect,
            pivot,
            sourceSprite.pixelsPerUnit,
            0,
            SpriteMeshType.FullRect);
        sprite.name = $"{sourceSprite.name}_WideFence_Runtime_{Mathf.RoundToInt(widthPixels)}x{Mathf.RoundToInt(heightPixels)}";
        sprite.hideFlags = HideFlags.HideAndDontSave;
        return sprite;
    }

    private void MoveScopeVisualLeftTo(Transform scope, float currentVisualLeft, float targetVisualLeft)
    {
        var deltaInRootSpace = targetVisualLeft - currentVisualLeft;
        scope.position += transform.TransformVector(new Vector3(deltaInRootSpace, 0f, 0f));
    }

    private void UpdateColliderFromVisualBounds()
    {
        if (triggerCollider == null || !TryGetVisibleBoundsInRootSpace(visualRoot, out var visibleBounds))
        {
            return;
        }

        triggerCollider.size = new Vector2(
            Mathf.Max(0.01f, visibleBounds.size.x),
            Mathf.Max(0.01f, visibleBounds.size.y));
        triggerCollider.offset = new Vector2(visibleBounds.center.x, visibleBounds.center.y);
    }

    private bool TryGetVisibleBoundsInRootSpace(Transform scope, out Bounds visibleBounds)
    {
        visibleBounds = default;
        if (scope == null)
        {
            return false;
        }

        var hasBounds = false;
        foreach (var renderer in scope.GetComponentsInChildren<SpriteRenderer>(true))
        {
            if (renderer == null || !renderer.enabled || renderer.sprite == null)
            {
                continue;
            }

            var rendererBounds = GetRendererBoundsInRootSpace(renderer);
            if (!hasBounds)
            {
                visibleBounds = rendererBounds;
                hasBounds = true;
                continue;
            }

            visibleBounds.Encapsulate(rendererBounds.min);
            visibleBounds.Encapsulate(rendererBounds.max);
        }

        return hasBounds;
    }

    private Bounds GetRendererBoundsInRootSpace(SpriteRenderer renderer)
    {
        var localBounds = renderer.localBounds;
        var toRootSpace = transform.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
        var min = new Vector3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
        var max = new Vector3(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);

        for (var xIndex = 0; xIndex < 2; xIndex++)
        {
            for (var yIndex = 0; yIndex < 2; yIndex++)
            {
                for (var zIndex = 0; zIndex < 2; zIndex++)
                {
                    var corner = new Vector3(
                        xIndex == 0 ? localBounds.min.x : localBounds.max.x,
                        yIndex == 0 ? localBounds.min.y : localBounds.max.y,
                        zIndex == 0 ? localBounds.min.z : localBounds.max.z);
                    var cornerInRootSpace = toRootSpace.MultiplyPoint3x4(corner);
                    min = Vector3.Min(min, cornerInRootSpace);
                    max = Vector3.Max(max, cornerInRootSpace);
                }
            }
        }

        return new Bounds((min + max) * 0.5f, max - min);
    }

    private void EnsureReferences()
    {
        if (visualRoot == null)
        {
            visualRoot = transform.Find(VisualRootName);
        }

        if (visualRoot == null)
        {
            var visualRootObject = new GameObject(VisualRootName);
            visualRoot = visualRootObject.transform;
            visualRoot.SetParent(transform, false);
        }

        if (fullSegmentsRoot == null)
        {
            fullSegmentsRoot = visualRoot.Find(FullSegmentsRootName);
        }

        if (fullSegmentsRoot == null)
        {
            var fullSegmentsObject = new GameObject(FullSegmentsRootName);
            fullSegmentsRoot = fullSegmentsObject.transform;
            fullSegmentsRoot.SetParent(visualRoot, false);
        }

        if (tailFence == null)
        {
            tailFence = visualRoot.GetComponentInChildren<VariableWidthFence>(true);
        }

        if (triggerCollider == null)
        {
            triggerCollider = GetComponent<BoxCollider2D>();
        }
    }

    private void TryAssignDefaultSprite()
    {
#if UNITY_EDITOR
        if (fullSprite != null)
        {
            return;
        }

        fullSprite = AssetDatabase.LoadAllAssetsAtPath(FenceAtlasPath)
            .OfType<Sprite>()
            .FirstOrDefault(sprite => sprite.name == FullSpriteName);

        if (fullSprite != null && !Application.isPlaying)
        {
            EditorUtility.SetDirty(this);
            EditorUtility.SetDirty(gameObject);
        }
#endif
    }

#if UNITY_EDITOR
    private void QueueEditorRebuild()
    {
        if (IsPrefabAsset())
        {
            return;
        }

        if (editorRebuildQueued)
        {
            return;
        }

        editorRebuildQueued = true;
        EditorApplication.delayCall += HandleEditorDelayCall;
    }

    private void HandleEditorDelayCall()
    {
        editorRebuildQueued = false;
        if (this != null && !IsPrefabAsset())
        {
            Rebuild();
        }
    }

    private bool IsPrefabAsset()
    {
        return EditorUtility.IsPersistent(this);
    }
#endif
}
