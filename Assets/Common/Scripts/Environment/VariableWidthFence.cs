using System.Linq;
using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif

[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider2D), typeof(ClimbableZone))]
public sealed class VariableWidthFence : MonoBehaviour
{
    private const string FenceAtlasPath = "Assets/Images/Environment/Fence/FenceSprite.png";
    private const string VisualRootChildName = "VisualRoot";
    private const string BodyChildName = "FullFence";
    private const string LegacyBodyChildName = "Visual";
    private const string RightEdgeChildName = "RightEdge";
    private const string FullSpriteName = "Fence_Full";
    private const string RightEdgeSpriteName = "Fence_Long_RightEdge";
    private const int MinWidthUnits = 6;
    private const int MaxWidthUnits = 13;
    private const int HighestRightEdgeWidthUnits = 12;

    [SerializeField, Range(MinWidthUnits, MaxWidthUnits)] private int widthUnits = MaxWidthUnits;
    [SerializeField, Min(0)] private int cropWidthPerUnitPixels = 62;
    [SerializeField, Min(0)] private int fixedCropBorderWidth;
    [SerializeField, Min(1f)] private float minBodyWidthPixels = 16f;
    [SerializeField] private Vector3 width6RightEdgePosition;
    [SerializeField] private Vector3 width12RightEdgePosition;
    [SerializeField] private Sprite fullSprite;
    [SerializeField] private Sprite rightEdgeSprite;
    [SerializeField] private Transform visualRoot;
    [SerializeField] private SpriteRenderer bodyRenderer;
    [SerializeField] private SpriteRenderer rightEdgeRenderer;
    [SerializeField] private BoxCollider2D triggerCollider;
    [SerializeField] private string sortingLayerName = "Default";
    [SerializeField] private int sortingOrder;
    [SerializeField] private bool autoPlaceRightEdge = true;
    [SerializeField] private bool autoUpdateColliderWidth = true;

    [System.NonSerialized] private Sprite generatedBodySprite;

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

    private void Reset()
    {
        EnsureReferences();
        TryAssignDefaultSprites();
        widthUnits = MaxWidthUnits;
        cropWidthPerUnitPixels = 25;
        fixedCropBorderWidth = 0;

        if (rightEdgeRenderer != null)
        {
            width6RightEdgePosition = rightEdgeRenderer.transform.localPosition;
            width12RightEdgePosition = rightEdgeRenderer.transform.localPosition;
        }

        Rebuild();
    }

    private void OnEnable()
    {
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
        DestroyGeneratedBodySprite();
    }

    private void OnValidate()
    {
        widthUnits = Mathf.Clamp(widthUnits, MinWidthUnits, MaxWidthUnits);
        cropWidthPerUnitPixels = Mathf.Max(0, cropWidthPerUnitPixels);
        fixedCropBorderWidth = Mathf.Max(0, fixedCropBorderWidth);
        minBodyWidthPixels = Mathf.Max(1f, minBodyWidthPixels);

        EnsureReferences();
        TryAssignDefaultSprites();
        ApplySortingToVisuals();

        if (Application.isPlaying)
        {
            Rebuild();
            return;
        }

#if UNITY_EDITOR
        QueueEditorRebuild();
#endif
    }

    [ContextMenu("Rebuild Fence")]
    public void Rebuild()
    {
        EnsureReferences();
        TryAssignDefaultSprites();

        if (bodyRenderer == null || rightEdgeRenderer == null || fullSprite == null || rightEdgeSprite == null)
        {
            return;
        }

        if (fullSprite.texture == null || rightEdgeSprite.texture == null)
        {
            return;
        }

        var bodyTransform = bodyRenderer.transform;
        var rightEdgeTransform = rightEdgeRenderer.transform;

        ApplySortingToVisuals();
        SyncRightEdgeAppearance();
        DestroyGeneratedBodySprite();

        var pixelsPerUnit = fullSprite.pixelsPerUnit;
        if (pixelsPerUnit <= 0f)
        {
            return;
        }

        var widthDelta = MaxWidthUnits - widthUnits;
        var cropWidthPixels = widthDelta * cropWidthPerUnitPixels + fixedCropBorderWidth;
        var maxCropWidthPixels = Mathf.Max(0, Mathf.RoundToInt(fullSprite.rect.width - minBodyWidthPixels));
        cropWidthPixels = Mathf.Clamp(cropWidthPixels, 0, maxCropWidthPixels);
        var requestedBodyWidthPixels = Mathf.Clamp(
            Mathf.RoundToInt(fullSprite.rect.width) - cropWidthPixels,
            Mathf.RoundToInt(minBodyWidthPixels),
            Mathf.RoundToInt(fullSprite.rect.width));
        var bodyWidthPixels = Mathf.Max(1, requestedBodyWidthPixels);

        generatedBodySprite = CreateBodySprite(bodyWidthPixels);
        bodyRenderer.sprite = generatedBodySprite;
        rightEdgeRenderer.sprite = rightEdgeSprite;

        var shouldShowRightEdge = widthUnits <= HighestRightEdgeWidthUnits;
        rightEdgeTransform.localRotation = bodyTransform.localRotation;
        rightEdgeTransform.localScale = bodyTransform.localScale;
        if (autoPlaceRightEdge && shouldShowRightEdge)
        {
            var interpolation = Mathf.InverseLerp(MinWidthUnits, HighestRightEdgeWidthUnits, widthUnits);
            rightEdgeTransform.localPosition = Vector3.Lerp(width6RightEdgePosition, width12RightEdgePosition, interpolation);
        }
        rightEdgeRenderer.enabled = bodyRenderer.enabled && shouldShowRightEdge;

        if (!autoUpdateColliderWidth || triggerCollider == null)
        {
            return;
        }

        UpdateColliderFromVisualBounds();
    }

    private Sprite CreateBodySprite(int bodyWidthPixels)
    {
        var croppedRect = new Rect(
            fullSprite.rect.x,
            fullSprite.rect.y,
            bodyWidthPixels,
            fullSprite.rect.height);
        var sprite = Sprite.Create(
            fullSprite.texture,
            croppedRect,
            Vector2.zero,
            fullSprite.pixelsPerUnit,
            0,
            SpriteMeshType.FullRect);
        sprite.name = $"{fullSprite.name}_Runtime_{bodyWidthPixels}";
        sprite.hideFlags = HideFlags.HideAndDontSave;
        return sprite;
    }

    private void EnsureReferences()
    {
        EnsureVisualRoot();

        if (bodyRenderer == null)
        {
            bodyRenderer = FindOrCreateRenderer(BodyChildName, LegacyBodyChildName);
        }
        else
        {
            EnsureChildUnderVisualRoot(bodyRenderer.transform, BodyChildName);
        }

        if (rightEdgeRenderer == null)
        {
            rightEdgeRenderer = FindOrCreateRenderer(RightEdgeChildName);
        }
        else
        {
            EnsureChildUnderVisualRoot(rightEdgeRenderer.transform, RightEdgeChildName);
        }

        if (triggerCollider == null)
        {
            triggerCollider = GetComponent<BoxCollider2D>();
        }
    }

    private void EnsureVisualRoot()
    {
        if (visualRoot == null)
        {
            visualRoot = transform.Find(VisualRootChildName);
        }

        if (visualRoot != null)
        {
            return;
        }

        var visualRootObject = new GameObject(VisualRootChildName);
        visualRoot = visualRootObject.transform;
        visualRoot.SetParent(transform, false);
        visualRoot.localPosition = Vector3.zero;
        visualRoot.localRotation = Quaternion.identity;
        visualRoot.localScale = Vector3.one;
    }

    private SpriteRenderer FindOrCreateRenderer(string childName, string legacyChildName = null)
    {
        var childTransform = FindVisualChild(childName, legacyChildName);
        if (childTransform == null)
        {
            var childObject = new GameObject(childName);
            childTransform = childObject.transform;
            childTransform.SetParent(visualRoot, false);
        }

        EnsureChildUnderVisualRoot(childTransform, childName);

        var renderer = childTransform.GetComponent<SpriteRenderer>();
        if (renderer == null)
        {
            renderer = childTransform.gameObject.AddComponent<SpriteRenderer>();
        }

        return renderer;
    }

    private Transform FindVisualChild(string childName, string legacyChildName = null)
    {
        if (visualRoot != null)
        {
            var visualRootChild = visualRoot.Find(childName);
            if (visualRootChild != null)
            {
                return visualRootChild;
            }

            if (!string.IsNullOrEmpty(legacyChildName))
            {
                visualRootChild = visualRoot.Find(legacyChildName);
                if (visualRootChild != null)
                {
                    return visualRootChild;
                }
            }
        }

        var directChild = transform.Find(childName);
        if (directChild != null)
        {
            return directChild;
        }

        if (!string.IsNullOrEmpty(legacyChildName))
        {
            directChild = transform.Find(legacyChildName);
            if (directChild != null)
            {
                return directChild;
            }
        }

        return null;
    }

    private void EnsureChildUnderVisualRoot(Transform childTransform, string expectedName)
    {
        if (childTransform == null || visualRoot == null)
        {
            return;
        }

        if (childTransform.parent != visualRoot)
        {
            childTransform.SetParent(visualRoot, true);
        }

        if (childTransform.name != expectedName)
        {
            childTransform.name = expectedName;
        }
    }

    public void ApplySortingToVisuals()
    {
        ApplySorting(bodyRenderer);
        ApplySorting(rightEdgeRenderer);
    }

    private void SyncRightEdgeAppearance()
    {
        if (bodyRenderer == null || rightEdgeRenderer == null)
        {
            return;
        }

        rightEdgeRenderer.color = bodyRenderer.color;
        rightEdgeRenderer.flipX = bodyRenderer.flipX;
        rightEdgeRenderer.flipY = bodyRenderer.flipY;
        rightEdgeRenderer.maskInteraction = bodyRenderer.maskInteraction;
        rightEdgeRenderer.drawMode = SpriteDrawMode.Simple;
        rightEdgeRenderer.spriteSortPoint = bodyRenderer.spriteSortPoint;
        rightEdgeRenderer.sharedMaterials = bodyRenderer.sharedMaterials;
    }

    private void ApplySorting(SpriteRenderer renderer)
    {
        if (renderer == null)
        {
            return;
        }

        renderer.sortingLayerName = sortingLayerName;
        renderer.sortingOrder = sortingOrder;
    }

    private void DestroyGeneratedBodySprite()
    {
        if (generatedBodySprite == null)
        {
            return;
        }

        if (Application.isPlaying)
        {
            Destroy(generatedBodySprite);
        }
        else
        {
            DestroyImmediate(generatedBodySprite);
        }

        generatedBodySprite = null;
    }

    private void UpdateColliderFromVisualBounds()
    {
        if (triggerCollider == null || !TryGetVisibleBoundsInRootSpace(out var visibleBounds))
        {
            return;
        }

        var colliderSize = triggerCollider.size;
        colliderSize.x = Mathf.Max(0.01f, visibleBounds.size.x);
        colliderSize.y = Mathf.Max(0.01f, visibleBounds.size.y);
        triggerCollider.size = colliderSize;

        var colliderOffset = triggerCollider.offset;
        colliderOffset.x = visibleBounds.center.x;
        colliderOffset.y = visibleBounds.center.y;
        triggerCollider.offset = colliderOffset;
    }

    private bool TryGetVisibleBoundsInRootSpace(out Bounds visibleBounds)
    {
        visibleBounds = default;
        if (visualRoot == null)
        {
            return false;
        }

        var hasBounds = false;
        foreach (var renderer in visualRoot.GetComponentsInChildren<SpriteRenderer>())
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

    private void TryAssignDefaultSprites()
    {
#if UNITY_EDITOR
        if (fullSprite != null && rightEdgeSprite != null)
        {
            return;
        }

        var sprites = AssetDatabase.LoadAllAssetsAtPath(FenceAtlasPath)
            .OfType<Sprite>()
            .ToDictionary(sprite => sprite.name, sprite => sprite);

        var changed = false;
        if (fullSprite == null && sprites.TryGetValue(FullSpriteName, out var resolvedFullSprite))
        {
            fullSprite = resolvedFullSprite;
            changed = true;
        }

        if (rightEdgeSprite == null && sprites.TryGetValue(RightEdgeSpriteName, out var resolvedRightEdgeSprite))
        {
            rightEdgeSprite = resolvedRightEdgeSprite;
            changed = true;
        }

        if (changed && !Application.isPlaying)
        {
            EditorUtility.SetDirty(this);
            EditorUtility.SetDirty(gameObject);
        }
#endif
    }

#if UNITY_EDITOR
    private void QueueEditorRebuild()
    {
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
        if (this == null)
        {
            return;
        }

        Rebuild();
    }
#endif
}
