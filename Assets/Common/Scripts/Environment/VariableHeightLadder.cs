using System;
using System.Linq;
using UnityEngine;
using UnityEngine.Serialization;

#if UNITY_EDITOR
using UnityEditor;
#endif

[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider2D), typeof(ClimbableZone))]
[SelectionBase]
public sealed class VariableHeightLadder : MonoBehaviour
{
    [Serializable]
    private sealed class LadderSkin
    {
        public string name = "Skin";
        public Sprite bottomSprite;
        public Sprite[] middleSprites = Array.Empty<Sprite>();
    }

    private readonly struct VisualBounds
    {
        public VisualBounds(float minY, float maxY)
        {
            MinY = minY;
            MaxY = maxY;
        }

        public float MinY { get; }
        public float MaxY { get; }
    }

    private const string VisualRootName = "VisualRoot";
    private const string LadderAtlasPath = "Assets/Images/Environment/Ladders/LaddersSprite.png";
    private const int DefaultSkinCount = 6;
    private const int DefaultMiddleVariantCount = 3;

    [SerializeField, Min(2)] private int height = 2;
    [SerializeField] private Transform visualRoot;
    [SerializeField] private LadderSkin[] skins = Array.Empty<LadderSkin>();
    [SerializeField, Min(0)] private int skinIndex;
    [SerializeField] private int randomSeed = 1;
    [SerializeField, Min(0.1f)] private float climbZoneWidth = 1f;
    [SerializeField] private Vector2 climbZoneOffset;
    [FormerlySerializedAs("extraClimbZoneHeight")]
    [FormerlySerializedAs("boxColliderTopOffset")]
    [SerializeField, Min(0f)] private float climbZoneTopOverflow = 0.7f;
    [SerializeField] private string sortingLayerName = "Default";
    [SerializeField] private int sortingOrder;

    [Header("Segment Overlap (vertical, world units)")]
    [Tooltip("Bottom 与第一段 Middle 之间的垂直重叠：上段向下压入下段的距离，用于消除接缝缝隙。")]
    [SerializeField, Min(0f)] private float bottomToMiddleOverlap;
    [Tooltip("Middle 与 Middle 之间的垂直重叠。")]
    [SerializeField, Min(0f)] private float middleToMiddleOverlap;
    [Tooltip("最上一段（充当 Top）与其下一段之间的垂直重叠。")]
    [SerializeField, Min(0f)] private float middleToTopOverlap;

    public float BottomToMiddleOverlap => bottomToMiddleOverlap;
    public float MiddleToMiddleOverlap => middleToMiddleOverlap;
    public float MiddleToTopOverlap => middleToTopOverlap;

    public int Height
    {
        get => height;
        set
        {
            height = Mathf.Max(2, value);
            Rebuild();
        }
    }

    private void Reset()
    {
        height = Mathf.Max(2, height);
        EnsureVisualRoot();
        TryAssignDefaultSkins();
        ClampSkinIndex();
        Rebuild();
    }

    private void Awake()
    {
        ApplyClimbZoneHorizontalAlignment();
    }

    private void OnValidate()
    {
        height = Mathf.Max(2, height);
        ClampSegmentOverlaps();
        ClampSkinIndex();
        ApplyClimbZoneHorizontalAlignment();
    }

    private void ClampSegmentOverlaps()
    {
        bottomToMiddleOverlap = Mathf.Max(0f, bottomToMiddleOverlap);
        middleToMiddleOverlap = Mathf.Max(0f, middleToMiddleOverlap);
        middleToTopOverlap = Mathf.Max(0f, middleToTopOverlap);
    }

    /// <summary>
    /// A ladder is grabbed on its centre line only, matching the hand-authored
    /// <c>Ladder.prefab</c>. The serialized default is <c>ClampInsideZone</c>, which lets the
    /// player attach anywhere inside the zone width, so the generated ladder declares the
    /// mode itself instead of inheriting that default.
    /// </summary>
    private void ApplyClimbZoneHorizontalAlignment()
    {
        var zone = GetComponent<ClimbableZone>();
        if (zone == null || zone.HorizontalAlignment == ClimbableZone.HorizontalAlignmentMode.CenterOfZone)
        {
            return;
        }

        zone.SetHorizontalAlignment(ClimbableZone.HorizontalAlignmentMode.CenterOfZone);
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            UnityEditor.EditorUtility.SetDirty(zone);
        }
#endif
    }

    [ContextMenu("Rebuild Ladder")]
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

        if (!TryGetCurrentSkin(out var skin, out var middleChoices))
        {
            return;
        }

        var visualBounds = RebuildVisuals(skin, middleChoices);
        UpdateClimbZone(visualBounds);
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

    private bool TryGetCurrentSkin(out LadderSkin skin, out Sprite[] middleChoices)
    {
        skin = null;
        middleChoices = Array.Empty<Sprite>();

        if (skins == null || skins.Length == 0)
        {
            return false;
        }

        ClampSkinIndex();
        skin = skins[skinIndex];
        if (skin == null || skin.bottomSprite == null || skin.middleSprites == null)
        {
            return false;
        }

        middleChoices = skin.middleSprites.Where(sprite => sprite != null).ToArray();
        return middleChoices.Length > 0;
    }

    private VisualBounds RebuildVisuals(LadderSkin skin, Sprite[] middleChoices)
    {
        ClearVisuals();

        var random = new System.Random(randomSeed);
        var currentTop = 0f;
        var visualMinY = float.PositiveInfinity;
        var visualMaxY = float.NegativeInfinity;
        currentTop = CreateSegment("Bottom", skin.bottomSprite, currentTop, ref visualMinY, ref visualMaxY);

        var middleCount = Mathf.Max(0, height - 1);
        for (var i = 0; i < middleCount; i++)
        {
            // 每一段先按所属接缝向下压入下段，再堆叠；接缝重叠因此可独立配置。
            currentTop -= ResolveSeamOverlap(i, middleCount);
            var sprite = middleChoices[random.Next(middleChoices.Length)];
            currentTop = CreateSegment($"Middle_{i + 1}", sprite, currentTop, ref visualMinY, ref visualMaxY);
        }

        return new VisualBounds(visualMinY, visualMaxY);
    }

    /// <summary>
    /// 第 <paramref name="segmentIndex"/> 段（0 起，对应 Middle_1）与其下段之间的接缝重叠。
    /// 最上一段充当 Top，因此它使用 <see cref="middleToTopOverlap"/>。
    /// </summary>
    private float ResolveSeamOverlap(int segmentIndex, int middleCount)
    {
        if (segmentIndex <= 0)
        {
            return Mathf.Max(0f, bottomToMiddleOverlap);
        }

        return segmentIndex == middleCount - 1
            ? Mathf.Max(0f, middleToTopOverlap)
            : Mathf.Max(0f, middleToMiddleOverlap);
    }

    private float CreateSegment(string segmentName, Sprite sprite, float bottomY, ref float visualMinY, ref float visualMaxY)
    {
        var segment = new GameObject(segmentName);
        var segmentTransform = segment.transform;
        segmentTransform.SetParent(visualRoot, false);

        var renderer = segment.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.sortingLayerName = sortingLayerName;
        renderer.sortingOrder = sortingOrder;

        var spriteBounds = sprite.bounds;
        var segmentPosition = new Vector3(-spriteBounds.center.x, bottomY - spriteBounds.min.y, 0f);
        segmentTransform.localPosition = segmentPosition;

        var segmentMinY = segmentPosition.y + spriteBounds.min.y;
        var segmentMaxY = segmentPosition.y + spriteBounds.max.y;
        visualMinY = Mathf.Min(visualMinY, segmentMinY);
        visualMaxY = Mathf.Max(visualMaxY, segmentMaxY);
        return segmentMaxY;
    }

    private void UpdateClimbZone(VisualBounds visualBounds)
    {
        var collider = GetComponent<BoxCollider2D>();
        collider.isTrigger = true;

        var visualHeightScale = visualRoot != null ? Mathf.Abs(visualRoot.localScale.y) : 1f;
        var scaledVisualMinY = visualBounds.MinY * visualHeightScale;
        var scaledVisualMaxY = (visualBounds.MaxY + climbZoneTopOverflow) * visualHeightScale;
        var colliderHeight = scaledVisualMaxY - scaledVisualMinY;
        var colliderCenterY = (scaledVisualMinY + scaledVisualMaxY) * 0.5f;
        collider.size = new Vector2(climbZoneWidth, colliderHeight);
        collider.offset = climbZoneOffset + new Vector2(0f, colliderCenterY);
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

    private static string GetDefaultBottomSpriteName(int index)
    {
        return $"ladder_skin_{index + 1:00}_bottom";
    }

    private static string GetDefaultMiddleSpriteName(int skin, int middle)
    {
        return $"ladder_skin_{skin + 1:00}_middle_{middle + 1:00}";
    }

    private void TryAssignDefaultSkins()
    {
#if UNITY_EDITOR
        var sprites = AssetDatabase.LoadAllAssetRepresentationsAtPath(LadderAtlasPath)
            .OfType<Sprite>()
            .ToDictionary(sprite => sprite.name, sprite => sprite);

        if (sprites.Count == 0)
        {
            return;
        }

        if (skins == null || skins.Length != DefaultSkinCount)
        {
            var existingSkins = skins;
            var resizedSkins = new LadderSkin[DefaultSkinCount];
            for (var i = 0; i < DefaultSkinCount; i++)
            {
                resizedSkins[i] = existingSkins != null && i < existingSkins.Length && existingSkins[i] != null
                    ? existingSkins[i]
                    : new LadderSkin();
            }

            skins = resizedSkins;
        }

        for (var skin = 0; skin < skins.Length; skin++)
        {
            skins[skin] ??= new LadderSkin();
            skins[skin].name = GetDefaultSkinName(skin);

            if (sprites.TryGetValue(GetDefaultBottomSpriteName(skin), out var bottomSprite))
            {
                skins[skin].bottomSprite = bottomSprite;
            }

            var middleSprites = new Sprite[DefaultMiddleVariantCount];
            var hasAnyMiddleSprite = false;
            for (var middle = 0; middle < DefaultMiddleVariantCount; middle++)
            {
                if (!sprites.TryGetValue(GetDefaultMiddleSpriteName(skin, middle), out var middleSprite))
                {
                    continue;
                }

                middleSprites[middle] = middleSprite;
                hasAnyMiddleSprite = true;
            }

            if (hasAnyMiddleSprite)
            {
                skins[skin].middleSprites = middleSprites;
            }
        }
#endif
    }

}
