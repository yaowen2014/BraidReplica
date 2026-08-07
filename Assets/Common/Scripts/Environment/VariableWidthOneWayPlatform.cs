using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif

[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody2D), typeof(PlatformEffector2D), typeof(EdgeCollider2D))]
[SelectionBase]
public sealed class VariableWidthOneWayPlatform : MonoBehaviour
{
    private const int CurrentSerializedDataVersion = 1;
    private const float LegacyMeasurementPixelsPerUnit = 10f;

    [Serializable]
    private sealed class PlatformSkin
    {
        public string name = "Skin";
        public Sprite[] leftSprites = Array.Empty<Sprite>();
        public Sprite[] middleSprites = Array.Empty<Sprite>();
        public Sprite[] rightSprites = Array.Empty<Sprite>();
    }

    private readonly struct SegmentDefinition
    {
        public SegmentDefinition(string name, Sprite sprite, float surfaceStartX, float surfaceEndX)
        {
            Name = name;
            Sprite = sprite;
            SurfaceStartX = surfaceStartX;
            SurfaceEndX = surfaceEndX;
        }

        public string Name { get; }
        public Sprite Sprite { get; }
        public float SurfaceStartX { get; }
        public float SurfaceEndX { get; }
    }

    private readonly struct SegmentPlacement
    {
        public SegmentPlacement(float nextSurfaceCursor, float surfaceMinX, float surfaceMaxX)
        {
            NextSurfaceCursor = nextSurfaceCursor;
            SurfaceMinX = surfaceMinX;
            SurfaceMaxX = surfaceMaxX;
        }

        public float NextSurfaceCursor { get; }
        public float SurfaceMinX { get; }
        public float SurfaceMaxX { get; }
    }

    private readonly struct VisualBounds
    {
        public VisualBounds(float minX, float maxX, float maxY)
        {
            MinX = minX;
            MaxX = maxX;
            MaxY = maxY;
        }

        public float MinX { get; }
        public float MaxX { get; }
        public float MaxY { get; }
    }

    private const string VisualRootName = "VisualRoot";
    private const string PlatformAtlasPath = "Assets/Images/Environment/OneWayPlatforms/OnewayPlatformSprite.png";

    [SerializeField, Min(2)] private int width = 2;
    [SerializeField] private Transform visualRoot;
    [SerializeField] private PlatformSkin[] skins = Array.Empty<PlatformSkin>();
    [SerializeField, Min(0)] private int skinIndex;
    [SerializeField] private int randomSeed = 1;
    [SerializeField] private string sortingLayerName = "Default";
    [SerializeField] private int sortingOrder;
    [SerializeField, Min(0f)] private float segmentOverlapX = 1.49f;
    [SerializeField] private float surfaceY = 0.92f;
    [SerializeField, Min(0f)] private float leftSurfaceStartX = 0.18f;
    [SerializeField, Min(0f)] private float leftSurfaceEndX = 4.42f;
    [SerializeField, Min(0f)] private float middleSurfaceStartX = 0.06f;
    [SerializeField, Min(0f)] private float middleSurfaceEndX = 5.50f;
    [SerializeField, Min(0f)] private float rightSurfaceStartX = 0.08f;
    [SerializeField, Min(0f)] private float rightSurfaceEndX = 3.98f;
    [SerializeField, Min(0f)] private float edgeBevelWidth = 0.45f;
    [SerializeField, Min(0f)] private float edgeBevelDrop = 0.35f;
    [SerializeField, HideInInspector] private int serializedDataVersion;

#if UNITY_EDITOR
    [NonSerialized] private bool editorRebuildQueued;
#endif

    public int Width
    {
        get => width;
        set
        {
            width = Mathf.Max(2, value);
            Rebuild();
        }
    }

    private void Reset()
    {
        width = Mathf.Max(2, width);
        SetDefaultPixelMeasurements();
        EnsureVisualRoot();
        TryAssignDefaultSkins();
        ClampSkinIndex();
        ConfigureRequiredComponents();
        Rebuild();
    }

    private void OnEnable()
    {
        if (Application.isPlaying)
        {
            return;
        }

#if UNITY_EDITOR
        QueueEditorRebuild();
#endif
    }

    private void OnValidate()
    {
        width = Mathf.Max(2, width);
        TryResolveVisualRoot();
        TryAssignDefaultSkins();
        MigrateLegacyMeasurementsIfNeeded();
        ClampSkinIndex();
        ClampSurfaceRanges();
        ClampEdgeSettings();
        ConfigureRequiredComponents();
        ApplySortingToVisuals();

        if (Application.isPlaying)
        {
            return;
        }

#if UNITY_EDITOR
        QueueEditorRebuild();
#endif
    }

    [ContextMenu("Rebuild Platform")]
    public void Rebuild()
    {
#if UNITY_EDITOR
        TryAssignDefaultSkins();
        if (!Application.isPlaying && EditorUtility.IsPersistent(this))
        {
            return;
        }
#endif

        EnsureVisualRoot();
        MigrateLegacyMeasurementsIfNeeded();
        ClampSkinIndex();
        ConfigureRequiredComponents();

        if (!TryGetCurrentSkin(out var leftSprite, out var middleChoices, out var rightSprite))
        {
            return;
        }

        RebuildVisualsAndCollider(leftSprite, middleChoices, rightSprite);
    }

    [ContextMenu("Regenerate Variants")]
    public void RegenerateVariants()
    {
#if UNITY_EDITOR
        randomSeed = UnityEngine.Random.Range(int.MinValue, int.MaxValue);
        Rebuild();
        EditorUtility.SetDirty(this);
#endif
    }

    public void ApplySortingToVisuals()
    {
        if (visualRoot == null && !TryResolveVisualRoot())
        {
            return;
        }

        for (var i = 0; i < visualRoot.childCount; i++)
        {
            var child = visualRoot.GetChild(i);
            if (!child.TryGetComponent<SpriteRenderer>(out var renderer))
            {
                continue;
            }

            ApplySorting(renderer);
        }
    }

    private bool TryGetCurrentSkin(out Sprite leftSprite, out Sprite[] middleChoices, out Sprite rightSprite)
    {
        leftSprite = null;
        middleChoices = Array.Empty<Sprite>();
        rightSprite = null;

        if (skins == null || skins.Length == 0)
        {
            return false;
        }

        ClampSkinIndex();
        var skin = skins[skinIndex];
        if (skin == null)
        {
            return false;
        }

        leftSprite = GetFirstValidSprite(skin.leftSprites);
        rightSprite = GetFirstValidSprite(skin.rightSprites);
        middleChoices = GetValidSprites(skin.middleSprites);

        if (leftSprite == null || rightSprite == null)
        {
            return false;
        }

        return width <= 2 || middleChoices.Length > 0;
    }

    private void RebuildVisualsAndCollider(Sprite leftSprite, Sprite[] middleChoices, Sprite rightSprite)
    {
        ClearVisuals();
        visualRoot.localPosition = Vector3.zero;

        var segmentDefinitions = new List<SegmentDefinition>
        {
            new("Left", leftSprite, leftSurfaceStartX, leftSurfaceEndX)
        };

        var random = new System.Random(randomSeed);
        var middleCount = Mathf.Max(0, width - 2);
        for (var i = 0; i < middleCount; i++)
        {
            var middleSprite = middleChoices[random.Next(middleChoices.Length)];
            segmentDefinitions.Add(new SegmentDefinition($"Middle_{i + 1}", middleSprite, middleSurfaceStartX, middleSurfaceEndX));
        }

        segmentDefinitions.Add(new SegmentDefinition("Right", rightSprite, rightSurfaceStartX, rightSurfaceEndX));

        var referenceSprite = leftSprite != null ? leftSprite : rightSprite;
        var surfaceYWorld = PixelsToWorldUnits(referenceSprite, surfaceY);
        var bevelDropWorld = PixelsToWorldUnits(referenceSprite, edgeBevelDrop);
        var middleSurfaceWidth = middleChoices.Length > 0
            ? GetSurfaceWidth(middleChoices[0], middleSurfaceStartX, middleSurfaceEndX)
            : 0f;

        var topY = segmentDefinitions.Max(segment => segment.Sprite.bounds.max.y);
        var estimatedSurfaceWidth = GetSurfaceWidth(leftSprite, leftSurfaceStartX, leftSurfaceEndX) +
                                    GetSurfaceWidth(rightSprite, rightSurfaceStartX, rightSurfaceEndX) +
                                    Mathf.Max(0, width - 2) * middleSurfaceWidth;
        var surfaceCursor = -estimatedSurfaceWidth * 0.5f;
        var surfaceMinX = float.PositiveInfinity;
        var surfaceMaxX = float.NegativeInfinity;
        foreach (var segment in segmentDefinitions)
        {
            var placement = CreateSegment(segment, surfaceCursor, topY);
            surfaceCursor = placement.NextSurfaceCursor;
            surfaceMinX = Mathf.Min(surfaceMinX, placement.SurfaceMinX);
            surfaceMaxX = Mathf.Max(surfaceMaxX, placement.SurfaceMaxX);
        }

        if (!TryGetVisualBounds(out var visualBounds))
        {
            visualRoot.localPosition = Vector3.zero;
            return;
        }

        AlignVisualRootToPrefabAndCollider(surfaceYWorld, visualBounds);
        UpdateEdgeCollider(
            ConvertToOwnerLocalX(visualRoot, visualBounds.MinX),
            ConvertToOwnerLocalX(visualRoot, surfaceMinX),
            ConvertToOwnerLocalX(visualRoot, surfaceMaxX),
            ConvertToOwnerLocalX(visualRoot, visualBounds.MaxX),
            surfaceYWorld,
            bevelDropWorld);
    }

    private SegmentPlacement CreateSegment(SegmentDefinition segmentDefinition, float surfaceCursor, float topY)
    {
        var segment = new GameObject(segmentDefinition.Name);
        var segmentTransform = segment.transform;
        segmentTransform.SetParent(visualRoot, false);

        var renderer = segment.AddComponent<SpriteRenderer>();
        renderer.sprite = segmentDefinition.Sprite;
        ApplySorting(renderer);

        var sprite = segmentDefinition.Sprite;
        var spriteWidth = sprite.bounds.size.x;
        var spriteWidthPixels = sprite.rect.width;
        var clampedSurfaceStartPixels = Mathf.Clamp(segmentDefinition.SurfaceStartX, 0f, spriteWidthPixels);
        var clampedSurfaceEndPixels = Mathf.Clamp(segmentDefinition.SurfaceEndX, clampedSurfaceStartPixels, spriteWidthPixels);
        var clampedSurfaceStart = PixelsToWorldUnits(sprite, clampedSurfaceStartPixels);
        var clampedSurfaceEnd = PixelsToWorldUnits(sprite, clampedSurfaceEndPixels);
        if (Mathf.Approximately(clampedSurfaceStartPixels, clampedSurfaceEndPixels))
        {
            clampedSurfaceEnd = spriteWidth;
        }

        var spriteLeft = surfaceCursor - clampedSurfaceStart;
        var localY = topY - sprite.bounds.max.y;
        segmentTransform.localPosition = new Vector3(spriteLeft + spriteWidth * 0.5f, localY, 0f);
        return new SegmentPlacement(
            surfaceCursor + (clampedSurfaceEnd - clampedSurfaceStart) - PixelsToWorldUnits(sprite, segmentOverlapX),
            spriteLeft + clampedSurfaceStart,
            spriteLeft + clampedSurfaceEnd);
    }

    private float GetSurfaceWidth(Sprite sprite, float surfaceStartX, float surfaceEndX)
    {
        if (sprite == null)
        {
            return 0f;
        }

        var spriteWidth = sprite.bounds.size.x;
        var spriteWidthPixels = sprite.rect.width;
        var clampedSurfaceStartPixels = Mathf.Clamp(surfaceStartX, 0f, spriteWidthPixels);
        var clampedSurfaceEndPixels = Mathf.Clamp(surfaceEndX, clampedSurfaceStartPixels, spriteWidthPixels);
        return Mathf.Approximately(clampedSurfaceStartPixels, clampedSurfaceEndPixels)
            ? spriteWidth
            : PixelsToWorldUnits(sprite, clampedSurfaceEndPixels - clampedSurfaceStartPixels);
    }

    private void AlignVisualRootToPrefabAndCollider(float surfaceYWorld, VisualBounds visualBounds)
    {
        var centerX = (visualBounds.MinX + visualBounds.MaxX) * 0.5f;
        visualRoot.localPosition = new Vector3(-centerX, surfaceYWorld - visualBounds.MaxY, 0f);
    }

    private bool TryGetVisualBounds(out VisualBounds visualBounds)
    {
        visualBounds = default;
        if (visualRoot == null || visualRoot.childCount == 0)
        {
            return false;
        }

        var minX = float.PositiveInfinity;
        var maxX = float.NegativeInfinity;
        var maxY = float.NegativeInfinity;

        for (var i = 0; i < visualRoot.childCount; i++)
        {
            var child = visualRoot.GetChild(i);
            if (!child.TryGetComponent<SpriteRenderer>(out var renderer) || renderer.sprite == null)
            {
                continue;
            }

            var spriteBounds = renderer.sprite.bounds;
            var childPosition = child.localPosition;
            minX = Mathf.Min(minX, childPosition.x + spriteBounds.min.x);
            maxX = Mathf.Max(maxX, childPosition.x + spriteBounds.max.x);
            maxY = Mathf.Max(maxY, childPosition.y + spriteBounds.max.y);
        }

        if (float.IsInfinity(minX) || float.IsInfinity(maxX) || float.IsInfinity(maxY))
        {
            return false;
        }

        visualBounds = new VisualBounds(minX, maxX, maxY);
        return true;
    }

    private static Sprite GetFirstValidSprite(IEnumerable<Sprite> sprites)
    {
        return sprites?.FirstOrDefault(sprite => sprite != null);
    }

    private static Sprite[] GetValidSprites(IEnumerable<Sprite> sprites)
    {
        return sprites == null
            ? Array.Empty<Sprite>()
            : sprites.Where(sprite => sprite != null).ToArray();
    }

    private void UpdateEdgeCollider(
        float visualOuterMinX,
        float surfaceMinX,
        float surfaceMaxX,
        float visualOuterMaxX,
        float surfaceYWorld,
        float edgeBevelDropWorld)
    {
        var edgeCollider = GetComponent<EdgeCollider2D>();
        edgeCollider.usedByEffector = true;
        var clampedSurfaceMinX = Mathf.Clamp(surfaceMinX, visualOuterMinX, visualOuterMaxX);
        var clampedSurfaceMaxX = Mathf.Clamp(surfaceMaxX, clampedSurfaceMinX, visualOuterMaxX);

        if (Mathf.Approximately(clampedSurfaceMinX, clampedSurfaceMaxX) || edgeBevelDropWorld <= 0f)
        {
            edgeCollider.points = new[]
            {
                new Vector2(visualOuterMinX, surfaceYWorld),
                new Vector2(visualOuterMaxX, surfaceYWorld)
            };
            return;
        }

        edgeCollider.points = new[]
        {
            new Vector2(visualOuterMinX, surfaceYWorld - edgeBevelDropWorld),
            new Vector2(clampedSurfaceMinX, surfaceYWorld),
            new Vector2(clampedSurfaceMaxX, surfaceYWorld),
            new Vector2(visualOuterMaxX, surfaceYWorld - edgeBevelDropWorld)
        };
    }

    private void ConfigureRequiredComponents()
    {
        var rigidbody2D = GetComponent<Rigidbody2D>();
        rigidbody2D.bodyType = RigidbodyType2D.Kinematic;
        rigidbody2D.gravityScale = 0f;

        var platformEffector = GetComponent<PlatformEffector2D>();
        platformEffector.useOneWay = true;
        platformEffector.useOneWayGrouping = false;
        platformEffector.surfaceArc = 150f;
        platformEffector.useSideFriction = false;
        platformEffector.useSideBounce = false;
        platformEffector.sideArc = 1f;

        var edgeCollider = GetComponent<EdgeCollider2D>();
        edgeCollider.usedByEffector = true;
    }

    private void ClampSurfaceRanges()
    {
        leftSurfaceEndX = Mathf.Max(leftSurfaceStartX, leftSurfaceEndX);
        middleSurfaceEndX = Mathf.Max(middleSurfaceStartX, middleSurfaceEndX);
        rightSurfaceEndX = Mathf.Max(rightSurfaceStartX, rightSurfaceEndX);
    }

    private void ClampEdgeSettings()
    {
        segmentOverlapX = Mathf.Max(0f, segmentOverlapX);
        edgeBevelWidth = Mathf.Max(0f, edgeBevelWidth);
        edgeBevelDrop = Mathf.Max(0f, edgeBevelDrop);
    }

    private void SetDefaultPixelMeasurements()
    {
        segmentOverlapX = 14.9f;
        surfaceY = 9.2f;
        leftSurfaceStartX = 1.8f;
        leftSurfaceEndX = 44.2f;
        middleSurfaceStartX = 0.6f;
        middleSurfaceEndX = 55f;
        rightSurfaceStartX = 0.8f;
        rightSurfaceEndX = 39.8f;
        edgeBevelWidth = 4.5f;
        edgeBevelDrop = 3.5f;
        serializedDataVersion = CurrentSerializedDataVersion;
    }

    private void MigrateLegacyMeasurementsIfNeeded()
    {
        if (serializedDataVersion >= CurrentSerializedDataVersion)
        {
            return;
        }

        // Version 0 stored these measurements in world units authored for the legacy PPU=10 atlas.
        segmentOverlapX *= LegacyMeasurementPixelsPerUnit;
        surfaceY *= LegacyMeasurementPixelsPerUnit;
        leftSurfaceStartX *= LegacyMeasurementPixelsPerUnit;
        leftSurfaceEndX *= LegacyMeasurementPixelsPerUnit;
        middleSurfaceStartX *= LegacyMeasurementPixelsPerUnit;
        middleSurfaceEndX *= LegacyMeasurementPixelsPerUnit;
        rightSurfaceStartX *= LegacyMeasurementPixelsPerUnit;
        rightSurfaceEndX *= LegacyMeasurementPixelsPerUnit;
        edgeBevelWidth *= LegacyMeasurementPixelsPerUnit;
        edgeBevelDrop *= LegacyMeasurementPixelsPerUnit;
        serializedDataVersion = CurrentSerializedDataVersion;

#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            EditorUtility.SetDirty(this);
            EditorUtility.SetDirty(gameObject);
        }
#endif
    }

    private static float PixelsToWorldUnits(Sprite sprite, float pixelDistance)
    {
        if (sprite == null || Mathf.Approximately(sprite.pixelsPerUnit, 0f))
        {
            return 0f;
        }

        return pixelDistance / sprite.pixelsPerUnit;
    }

    private static float ConvertToOwnerLocalX(Transform root, float childLocalX)
    {
        return root.localPosition.x + childLocalX;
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

    private void ClearVisuals()
    {
        if (visualRoot == null)
        {
            return;
        }

        for (var i = visualRoot.childCount - 1; i >= 0; i--)
        {
            var child = visualRoot.GetChild(i).gameObject;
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

    private void EnsureVisualRoot()
    {
        if (visualRoot != null)
        {
            return;
        }

        if (TryResolveVisualRoot())
        {
            return;
        }

        var root = new GameObject(VisualRootName);
        visualRoot = root.transform;
        visualRoot.SetParent(transform, false);
    }

    private bool TryResolveVisualRoot()
    {
        if (visualRoot != null)
        {
            return true;
        }

        var existingRoot = transform.Find(VisualRootName);
        if (existingRoot == null)
        {
            return false;
        }

        visualRoot = existingRoot;
        return true;
    }

    private void ClampSkinIndex()
    {
        if (skins == null || skins.Length == 0)
        {
            skinIndex = 0;
            return;
        }

        skinIndex = Mathf.Clamp(skinIndex, 0, skins.Length - 1);
    }

    private static string GetDefaultSkinName(int index)
    {
        return $"Skin {index + 1:00}";
    }

    private static string GetDefaultSpriteName(int skinIndexValue, string segmentType, int variantIndex)
    {
        return $"one_way_platform_skin_{skinIndexValue + 1:00}_{segmentType}_{variantIndex + 1:00}";
    }

    private void TryAssignDefaultSkins()
    {
#if UNITY_EDITOR
        var sprites = AssetDatabase.LoadAllAssetRepresentationsAtPath(PlatformAtlasPath)
            .OfType<Sprite>()
            .ToDictionary(sprite => sprite.name, sprite => sprite);

        if (sprites.Count == 0)
        {
            return;
        }

        var discoveredSkins = new List<PlatformSkin>();
        for (var skin = 0; ; skin++)
        {
            var leftSprites = CollectVariantSprites(sprites, skin, "left");
            var middleSprites = CollectVariantSprites(sprites, skin, "middle");
            var rightSprites = CollectVariantSprites(sprites, skin, "right");
            if (leftSprites.Length == 0 && middleSprites.Length == 0 && rightSprites.Length == 0)
            {
                break;
            }

            var platformSkin = skins != null && skin < skins.Length && skins[skin] != null
                ? skins[skin]
                : new PlatformSkin();
            platformSkin.name = GetDefaultSkinName(skin);
            platformSkin.leftSprites = leftSprites;
            platformSkin.middleSprites = middleSprites;
            platformSkin.rightSprites = rightSprites;
            discoveredSkins.Add(platformSkin);
        }

        if (discoveredSkins.Count > 0)
        {
            skins = discoveredSkins.ToArray();
        }
#endif
    }

    private static Sprite[] CollectVariantSprites(IReadOnlyDictionary<string, Sprite> sprites, int skinIndexValue, string segmentType)
    {
        var collectedSprites = new List<Sprite>();
        for (var variant = 0; ; variant++)
        {
            if (!sprites.TryGetValue(GetDefaultSpriteName(skinIndexValue, segmentType, variant), out var sprite))
            {
                break;
            }

            collectedSprites.Add(sprite);
        }

        return collectedSprites.ToArray();
    }

#if UNITY_EDITOR
    private void QueueEditorRebuild()
    {
        if (editorRebuildQueued || EditorUtility.IsPersistent(this))
        {
            return;
        }

        editorRebuildQueued = true;
        EditorApplication.delayCall += PerformQueuedEditorRebuild;
    }

    private void PerformQueuedEditorRebuild()
    {
        EditorApplication.delayCall -= PerformQueuedEditorRebuild;
        editorRebuildQueued = false;

        if (this == null || Application.isPlaying || EditorUtility.IsPersistent(this))
        {
            return;
        }

        EnsureVisualRoot();
        Rebuild();
    }
#endif
}
