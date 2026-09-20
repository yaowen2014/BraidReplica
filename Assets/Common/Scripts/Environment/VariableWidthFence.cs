using System.Linq;
using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif

[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider2D), typeof(ClimbableZone))]
[SelectionBase]
public sealed class VariableWidthFence : MonoBehaviour
{
    private const string FenceAtlasPath = "Assets/Images/Environment/Fence/FenceSprite.png";
    private const string VisualRootChildName = "VisualRoot";
    private const string BodyChildName = "FullFence";
    private const string LegacyBodyChildName = "Visual";
    private const string RightEdgeChildName = "RightEdge";
    private const string PreviewChildSuffix = "_Preview";
    private const string FullSpriteName = "Fence_Full";
    private const string RightEdgeSpriteName = "Fence_Long_RightEdge";
    private const int MinWidthUnits = 2;
    private const int MaxWidthUnits = 13;
    private const int RightEdgeInterpolationMinWidthUnits = 6;
    private const int HighestRightEdgeWidthUnits = 12;
    private const int MinHeightUnits = 6;
    private const int MaxHeightUnits = 25;
    private const float DefaultHeightUnitWorldSize = 0.2525f;

    [SerializeField, Range(MinWidthUnits, MaxWidthUnits)] private int widthUnits = MaxWidthUnits;
    [SerializeField, Min(0)] private int cropWidthPerUnitPixels = 62;
    [SerializeField, Min(0)] private int fixedCropBorderWidth;
    [SerializeField, Min(1f)] private float minBodyWidthPixels = 16f;
    [SerializeField, Range(MinHeightUnits, MaxHeightUnits)] private int heightUnits = MaxHeightUnits;
    [SerializeField, Min(0.001f)] private float heightUnitWorldSize = DefaultHeightUnitWorldSize;
    [SerializeField, Min(1f)] private float minBodyHeightPixels = 16f;
    [SerializeField] private Vector3 width6RightEdgePosition;
    [SerializeField] private Vector3 width12RightEdgePosition;
    [SerializeField] private Sprite fullSprite;
    [SerializeField] private Sprite rightEdgeSprite;
    [SerializeField] private Transform visualRoot;
    [SerializeField] private SpriteRenderer bodyRenderer;
    [SerializeField] private SpriteRenderer rightEdgeRenderer;
    [SerializeField] private BoxCollider2D triggerCollider;
    [SerializeField, Min(0f)] private float climbZoneTopOverflow = 0.7f;
    [SerializeField] private string sortingLayerName = "Default";
    [SerializeField] private int sortingOrder;
    [SerializeField] private bool autoPlaceRightEdge = true;
    [SerializeField] private bool autoUpdateColliderWidth = true;

    [System.NonSerialized] private Sprite generatedBodySprite;
    [System.NonSerialized] private Sprite generatedRightEdgeSprite;
    // Edit-mode preview: the real renderers keep the authored data (writing a runtime Sprite into
    // their serialized m_Sprite leaves an empty override in the scene/prefab). The cropped visuals
    // are shown by these non-persistent preview renderers instead, so opening a scene stays clean.
    [System.NonSerialized] private SpriteRenderer previewBodyRenderer;
    [System.NonSerialized] private SpriteRenderer previewRightEdgeRenderer;
    // Preview-only dimension overrides (used by VariableWidthWideFence for its tail): the preview
    // may render at a different width/height than the component's serialized values without
    // touching them, because edit-mode lifecycle callbacks must not modify authoring data.
    [System.NonSerialized] private int previewWidthUnits = -1;
    [System.NonSerialized] private int previewHeightUnits = -1;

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
        EnsureReferences();
        TryAssignDefaultSprites();
        widthUnits = MaxWidthUnits;
        cropWidthPerUnitPixels = 25;
        fixedCropBorderWidth = 0;
        heightUnits = MaxHeightUnits;
        heightUnitWorldSize = DefaultHeightUnitWorldSize;
        minBodyHeightPixels = 16f;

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
        }
    }

    private void OnDisable()
    {
        DestroyGeneratedSprites();
        DestroyEditModePreview();
    }

    private void OnValidate()
    {
        widthUnits = Mathf.Clamp(widthUnits, MinWidthUnits, MaxWidthUnits);
        cropWidthPerUnitPixels = Mathf.Max(0, cropWidthPerUnitPixels);
        fixedCropBorderWidth = Mathf.Max(0, fixedCropBorderWidth);
        minBodyWidthPixels = Mathf.Max(1f, minBodyWidthPixels);
        heightUnits = Mathf.Clamp(heightUnits, MinHeightUnits, MaxHeightUnits);
        heightUnitWorldSize = Mathf.Max(0.001f, heightUnitWorldSize);
        minBodyHeightPixels = Mathf.Max(1f, minBodyHeightPixels);
        climbZoneTopOverflow = Mathf.Max(0f, climbZoneTopOverflow);
    }

    [ContextMenu("Rebuild Fence")]
    public void Rebuild()
    {
        if (Application.isPlaying)
        {
            RebuildRuntime();
            return;
        }

#if UNITY_EDITOR
        if (EditorUtility.IsPersistent(this))
        {
            // Prefab assets are never rebuilt: the authoring preview targets scene objects, and
            // VariableWidthWideFence has always had the same guard.
            return;
        }

        // Edit mode: never write a runtime Sprite into the real renderers (that is what left empty
        // m_Sprite overrides in scenes). Refresh the non-persistent preview instead; when the caller
        // is an explicit authoring action, the collider is allowed to follow the new width.
        RefreshEditModePreview(updateCollider: autoUpdateColliderWidth);
#endif
    }

    private void RebuildRuntime()
    {
        DestroyEditModePreview();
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
        SyncRightEdgeAppearance(bodyRenderer, rightEdgeRenderer);
        DestroyGeneratedSprites();

        var pixelsPerUnit = fullSprite.pixelsPerUnit;
        if (pixelsPerUnit <= 0f)
        {
            return;
        }

        var bodyWidthPixels = GetBodyWidthPixels();
        var bodyHeightPixels = GetCroppedHeightPixels(fullSprite);

        generatedBodySprite = CreateBodySprite(bodyWidthPixels, bodyHeightPixels);
        bodyRenderer.sprite = generatedBodySprite;

        var shouldShowRightEdge = widthUnits <= HighestRightEdgeWidthUnits;
        ApplyRightEdgePlacement(rightEdgeTransform, bodyTransform, shouldShowRightEdge, widthUnits);

        generatedRightEdgeSprite = CreateRightEdgeSprite(GetCroppedHeightPixels(rightEdgeSprite));
        rightEdgeRenderer.sprite = generatedRightEdgeSprite;
        rightEdgeRenderer.enabled = bodyRenderer.enabled && shouldShowRightEdge;

        if (!autoUpdateColliderWidth || triggerCollider == null)
        {
            return;
        }

        UpdateColliderFromVisualBounds();
    }

    /// <summary>
    /// Edit-mode visual refresh. The cropped sprites go to non-persistent preview renderers so the
    /// real (serialized) renderers keep their authored values: opening a scene therefore neither
    /// dirties it nor leaves empty sprite overrides behind.
    ///
    /// This is driven from the editor assembly (scene opened / inspector change), never from
    /// Awake/OnEnable/OnValidate: ProceduralEnvironmentLifecycleTests asserts that these generators
    /// do not rebuild from lifecycle callbacks.
    /// </summary>
    private void RefreshEditModePreview(bool updateCollider, bool allowCreateHierarchy = true)
    {
        if (allowCreateHierarchy)
        {
            // Explicit authoring action: fixing up missing references is allowed (and marked dirty
            // by TryAssignDefaultSprites), because the author asked for the rebuild.
            EnsureReferences();
            TryAssignDefaultSprites();
        }
        else
        {
            // Automatic path (OnEnable): resolve existing children only. Creating objects or
            // assigning the sprite fields here would write into the scene just by opening it.
            ResolveReferencesReadOnly();
        }

        if (bodyRenderer == null || rightEdgeRenderer == null || fullSprite == null || rightEdgeSprite == null ||
            fullSprite.texture == null || rightEdgeSprite.texture == null || fullSprite.pixelsPerUnit <= 0f)
        {
            DestroyGeneratedSprites();
            DestroyEditModePreview();
            return;
        }

        var bodyPreview = EnsurePreviewRenderer(ref previewBodyRenderer, bodyRenderer, BodyChildName);
        var rightEdgePreview = EnsurePreviewRenderer(ref previewRightEdgeRenderer, rightEdgeRenderer, RightEdgeChildName);

        var effectiveWidthUnits = previewWidthUnits > 0 ? previewWidthUnits : widthUnits;
        var effectiveHeightUnits = previewHeightUnits > 0 ? previewHeightUnits : heightUnits;

        ApplySorting(bodyPreview);
        ApplySorting(rightEdgePreview);
        CopyRendererAppearance(bodyRenderer, bodyPreview);
        SyncRightEdgeAppearance(bodyRenderer, rightEdgePreview);

        DestroyGeneratedSprites();
        generatedBodySprite = CreateBodySprite(
            GetBodyWidthPixels(effectiveWidthUnits),
            GetCroppedHeightPixels(fullSprite, effectiveHeightUnits));
        generatedRightEdgeSprite = CreateRightEdgeSprite(GetCroppedHeightPixels(rightEdgeSprite, effectiveHeightUnits));
        bodyPreview.sprite = generatedBodySprite;
        rightEdgePreview.sprite = generatedRightEdgeSprite;

        var bodyTransform = bodyRenderer.transform;
        var shouldShowRightEdge = effectiveWidthUnits <= HighestRightEdgeWidthUnits;
        CopyRendererTransform(bodyTransform, bodyPreview.transform);
        CopyRendererTransform(bodyTransform, rightEdgePreview.transform);
        // Position is authored unless the edge is actually placed: a fence with autoPlaceRightEdge
        // disabled would otherwise show its edge where the runtime does not.
        rightEdgePreview.transform.localPosition = rightEdgeRenderer.transform.localPosition;
        ApplyRightEdgePlacement(rightEdgePreview.transform, bodyTransform, shouldShowRightEdge, effectiveWidthUnits);

        bodyPreview.enabled = bodyRenderer.enabled;
        rightEdgePreview.enabled = bodyRenderer.enabled && shouldShowRightEdge;

        if (updateCollider)
        {
            // The visible bounds are computed from the renderers under the visual root, which in
            // edit mode are exactly these previews.
            UpdateColliderFromVisualBounds();
        }
    }

    /// <summary>Read-only sibling of <see cref="EnsureReferences"/>: never creates or reassigns anything.</summary>
    private void ResolveReferencesReadOnly()
    {
        if (visualRoot == null)
        {
            visualRoot = transform.Find(VisualRootChildName);
        }

        if (bodyRenderer == null && visualRoot != null)
        {
            var bodyTransform = visualRoot.Find(BodyChildName);
            if (bodyTransform == null)
            {
                bodyTransform = visualRoot.Find(LegacyBodyChildName);
            }

            if (bodyTransform != null)
            {
                bodyRenderer = bodyTransform.GetComponent<SpriteRenderer>();
            }
        }

        if (rightEdgeRenderer == null && visualRoot != null)
        {
            var rightEdgeTransform = visualRoot.Find(RightEdgeChildName);
            if (rightEdgeTransform != null)
            {
                rightEdgeRenderer = rightEdgeTransform.GetComponent<SpriteRenderer>();
            }
        }

        if (triggerCollider == null)
        {
            triggerCollider = GetComponent<BoxCollider2D>();
        }
    }

    private SpriteRenderer EnsurePreviewRenderer(ref SpriteRenderer cached, SpriteRenderer source, string childName)
    {
        var parent = visualRoot != null ? visualRoot : transform;
        var previewName = childName + PreviewChildSuffix;
        if (cached == null)
        {
            var previewTransform = parent != null ? parent.Find(previewName) : null;
            if (previewTransform == null)
            {
                previewTransform = new GameObject(previewName).transform;
                previewTransform.SetParent(parent, false);
            }

            cached = previewTransform.GetComponent<SpriteRenderer>();
            if (cached == null)
            {
                cached = previewTransform.gameObject.AddComponent<SpriteRenderer>();
            }
        }

        cached.gameObject.hideFlags = HideFlags.DontSaveInEditor;
        if (source != null)
        {
            cached.spriteSortPoint = source.spriteSortPoint;
            cached.transform.SetSiblingIndex(source.transform.GetSiblingIndex() + 1);
        }

        return cached;
    }

    private static void CopyRendererAppearance(SpriteRenderer source, SpriteRenderer target)
    {
        if (source == null || target == null)
        {
            return;
        }

        target.color = source.color;
        target.flipX = source.flipX;
        target.flipY = source.flipY;
        target.maskInteraction = source.maskInteraction;
        target.drawMode = source.drawMode;
        target.spriteSortPoint = source.spriteSortPoint;
        target.sharedMaterials = source.sharedMaterials;
    }

    private static void CopyRendererTransform(Transform source, Transform target)
    {
        if (source == null || target == null)
        {
            return;
        }

        target.localPosition = source.localPosition;
        target.localRotation = source.localRotation;
        target.localScale = source.localScale;
    }

    private void DestroyEditModePreview()
    {
        previewBodyRenderer = DestroyPreviewObject(previewBodyRenderer, BodyChildName + PreviewChildSuffix);
        previewRightEdgeRenderer = DestroyPreviewObject(previewRightEdgeRenderer, RightEdgeChildName + PreviewChildSuffix);
    }

    private SpriteRenderer DestroyPreviewObject(SpriteRenderer cached, string previewName)
    {
        var parent = visualRoot != null ? visualRoot : transform;
        if (cached != null)
        {
            DestroyObjectSafe(cached.gameObject);
        }

        var existing = parent != null ? parent.Find(previewName) : null;
        if (existing != null && (cached == null || existing.gameObject != cached.gameObject))
        {
            DestroyObjectSafe(existing.gameObject);
        }

        return null;
    }

    private void DestroyObjectSafe(GameObject target)
    {
        if (target == null)
        {
            return;
        }

        if (Application.isPlaying)
        {
            Destroy(target);
        }
        else
        {
            DestroyImmediate(target);
        }
    }

    /// <summary>Editor-only entry point used by the fence authoring-preview refresh and by the wide fence's tail.</summary>
    public void RefreshAuthoringPreview() => RefreshAuthoringPreview(widthUnits, heightUnits);

    /// <summary>
    /// Editor-only: rebuild the non-persistent preview at the given dimensions without touching any
    /// serialized value, so a clean scene/prefab keeps its data and dirty state.
    /// </summary>
    public void RefreshAuthoringPreview(int previewWidth, int previewHeight)
    {
        if (Application.isPlaying)
        {
            return;
        }

        previewWidthUnits = Mathf.Clamp(previewWidth, MinWidthUnits, MaxWidthUnits);
        previewHeightUnits = Mathf.Clamp(previewHeight, MinHeightUnits, MaxHeightUnits);
        RefreshEditModePreview(updateCollider: false, allowCreateHierarchy: false);
    }

    /// <summary>Editor-only: shift the preview visuals without moving the real (serialized) root.</summary>
    public void OffsetAuthoringPreviewWorld(Vector3 worldDelta)
    {
        if (Application.isPlaying || worldDelta == Vector3.zero)
        {
            return;
        }

        if (previewBodyRenderer != null)
        {
            previewBodyRenderer.transform.position += worldDelta;
        }

        if (previewRightEdgeRenderer != null)
        {
            previewRightEdgeRenderer.transform.position += worldDelta;
        }
    }

    private float GetBodyWidthPixels() => GetBodyWidthPixels(widthUnits);

    private float GetBodyWidthPixels(int effectiveWidthUnits)
    {
        var widthDelta = MaxWidthUnits - effectiveWidthUnits;
        var cropWidthPixels = (float)(widthDelta * cropWidthPerUnitPixels + fixedCropBorderWidth);
        var maxCropWidthPixels = Mathf.Max(0f, fullSprite.rect.width - minBodyWidthPixels);
        cropWidthPixels = Mathf.Clamp(cropWidthPixels, 0f, maxCropWidthPixels);
        return Mathf.Max(1f, fullSprite.rect.width - cropWidthPixels);
    }

    private float GetCroppedHeightPixels(Sprite sourceSprite) => GetCroppedHeightPixels(sourceSprite, heightUnits);

    private float GetCroppedHeightPixels(Sprite sourceSprite, int effectiveHeightUnits)
    {
        var cropHeightPixels = (MaxHeightUnits - effectiveHeightUnits) * heightUnitWorldSize * sourceSprite.pixelsPerUnit;
        var maxCropHeightPixels = Mathf.Max(0f, sourceSprite.rect.height - minBodyHeightPixels);
        cropHeightPixels = Mathf.Clamp(cropHeightPixels, 0f, maxCropHeightPixels);
        return Mathf.Max(1f, sourceSprite.rect.height - cropHeightPixels);
    }

    private Sprite CreateBodySprite(float bodyWidthPixels, float bodyHeightPixels)
    {
        return CreateCroppedSprite(fullSprite, bodyWidthPixels, bodyHeightPixels, Vector2.zero);
    }

    private Sprite CreateRightEdgeSprite(float rightEdgeHeightPixels)
    {
        var pivot = new Vector2(
            rightEdgeSprite.pivot.x / rightEdgeSprite.rect.width,
            rightEdgeSprite.pivot.y / rightEdgeHeightPixels);
        return CreateCroppedSprite(rightEdgeSprite, rightEdgeSprite.rect.width, rightEdgeHeightPixels, pivot);
    }

    private static Sprite CreateCroppedSprite(Sprite sourceSprite, float widthPixels, float heightPixels, Vector2 pivot)
    {
        var croppedRect = new Rect(
            sourceSprite.rect.x,
            sourceSprite.rect.y,
            widthPixels,
            heightPixels);
        var sprite = Sprite.Create(
            sourceSprite.texture,
            croppedRect,
            pivot,
            sourceSprite.pixelsPerUnit,
            0,
            SpriteMeshType.FullRect);
        sprite.name = $"{sourceSprite.name}_Runtime_{Mathf.RoundToInt(widthPixels)}x{Mathf.RoundToInt(heightPixels)}";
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

    private void SyncRightEdgeAppearance(SpriteRenderer source, SpriteRenderer target)
    {
        if (source == null || target == null)
        {
            return;
        }

        target.color = source.color;
        target.flipX = source.flipX;
        target.flipY = source.flipY;
        target.maskInteraction = source.maskInteraction;
        target.drawMode = SpriteDrawMode.Simple;
        target.spriteSortPoint = source.spriteSortPoint;
        target.sharedMaterials = source.sharedMaterials;
    }

    /// <summary>
    /// Shared right-edge placement used by both the runtime rebuild and the edit-mode preview, so
    /// the two can never drift apart.
    /// </summary>
    private void ApplyRightEdgePlacement(Transform rightEdgeTransform, Transform bodyTransform, bool shouldShowRightEdge, int effectiveWidthUnits)
    {
        rightEdgeTransform.localRotation = bodyTransform.localRotation;
        rightEdgeTransform.localScale = bodyTransform.localScale;
        if (!autoPlaceRightEdge || !shouldShowRightEdge)
        {
            return;
        }

        var interpolation = (effectiveWidthUnits - RightEdgeInterpolationMinWidthUnits)
            / (float)(HighestRightEdgeWidthUnits - RightEdgeInterpolationMinWidthUnits);
        rightEdgeTransform.localPosition = Vector3.LerpUnclamped(
            width6RightEdgePosition,
            width12RightEdgePosition,
            interpolation);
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

    private void DestroyGeneratedSprites()
    {
        DestroyGeneratedSprite(ref generatedBodySprite);
        DestroyGeneratedSprite(ref generatedRightEdgeSprite);
    }

    private static void DestroyGeneratedSprite(ref Sprite generatedSprite)
    {
        if (generatedSprite == null)
        {
            return;
        }

        if (Application.isPlaying)
        {
            Destroy(generatedSprite);
        }
        else
        {
            DestroyImmediate(generatedSprite);
        }

        generatedSprite = null;
    }

    private void UpdateColliderFromVisualBounds()
    {
        if (triggerCollider == null || !TryGetVisibleBoundsInRootSpace(out var visibleBounds))
        {
            return;
        }

        var visualMinY = visibleBounds.min.y;
        var visualRootScaleY = visualRoot != null ? Mathf.Abs(visualRoot.localScale.y) : 1f;
        var climbZoneMaxY = visibleBounds.max.y + climbZoneTopOverflow * visualRootScaleY;

        var colliderSize = triggerCollider.size;
        colliderSize.x = Mathf.Max(0.01f, visibleBounds.size.x);
        colliderSize.y = Mathf.Max(0.01f, climbZoneMaxY - visualMinY);
        // Guarded writes: assigning an identical value would still push a no-op change into the
        // scene/prefab, and the edit-mode preview calls this when the author changes the width.
        if (triggerCollider.size != colliderSize)
        {
            triggerCollider.size = colliderSize;
        }

        var colliderOffset = triggerCollider.offset;
        colliderOffset.x = visibleBounds.center.x;
        colliderOffset.y = (visualMinY + climbZoneMaxY) * 0.5f;
        if (triggerCollider.offset != colliderOffset)
        {
            triggerCollider.offset = colliderOffset;
        }

#if UNITY_EDITOR
        if (!Application.isPlaying && PrefabUtility.IsPartOfPrefabInstance(triggerCollider))
        {
            // Code-driven writes are not turned into prefab overrides automatically, so an
            // authoring rebuild would silently lose the collider change on the next scene load.
            PrefabUtility.RecordPrefabInstancePropertyModifications(triggerCollider);
        }
#endif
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

}
