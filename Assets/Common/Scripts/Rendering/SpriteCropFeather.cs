using UnityEngine;

/// <summary>
/// Applies a one-sided pixel crop and alpha feather to a Simple SpriteRenderer.
/// The source Sprite and Texture are never modified; values are sent to the shared shader material per renderer.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(SpriteRenderer))]
public sealed class SpriteCropFeather : MonoBehaviour
{
    public enum CropSide
    {
        Top,
        Bottom,
        Left,
        Right
    }

    public enum FeatherMode
    {
        Linear,
        SmoothStep
    }

    private static readonly int CropDirectionId = Shader.PropertyToID("_CropDirection");
    private static readonly int CropFeatherId = Shader.PropertyToID("_CropFeather");
    private static readonly int LocalBoundsId = Shader.PropertyToID("_SpriteLocalBounds");
    private static readonly int FlipFlagsId = Shader.PropertyToID("_CropFlipFlags");

    [SerializeField] private SpriteRenderer targetRenderer;
    [SerializeField] private Material cropMaterial;
    [Header("Crop (pixels)")]
    [SerializeField] private CropSide cropSide = CropSide.Top;
    [SerializeField] [Min(0f)] private float cropPixels;
    [SerializeField] [Min(0f)] private float featherPixels;
    [SerializeField] private FeatherMode featherMode = FeatherMode.SmoothStep;

    private Material originalSharedMaterial;
    private bool originalStateCaptured;

    private MaterialPropertyBlock originalPropertyBlock;
    private MaterialPropertyBlock propertyBlock;
    private bool materialApplied;
    private Sprite lastSprite;
    private bool lastFlipX;
    private bool lastFlipY;
    private CropSide lastCropSide;
    private float lastCropPixels = float.NaN;
    private float lastFeatherPixels = float.NaN;
    private FeatherMode lastFeatherMode;

    public SpriteRenderer TargetRenderer => targetRenderer;

    public CropSide Side
    {
        get => cropSide;
        set
        {
            cropSide = value;
            Refresh();
        }
    }

    public float CropPixels
    {
        get => cropPixels;
        set
        {
            cropPixels = Mathf.Max(0f, value);
            Refresh();
        }
    }

    public float FeatherPixels
    {
        get => featherPixels;
        set
        {
            featherPixels = Mathf.Max(0f, value);
            Refresh();
        }
    }

    public FeatherMode Mode
    {
        get => featherMode;
        set
        {
            featherMode = value;
            Refresh();
        }
    }

    private void Reset()
    {
        AssignTargetRendererIfMissing();
    }

    private void Awake()
    {
        ResolveTargetRenderer();
        CaptureOriginalState();
    }

    private void OnEnable()
    {
        ResolveTargetRenderer();
        CaptureOriginalState();
        if (Application.isPlaying)
        {
            Refresh();
        }
    }

    private void LateUpdate()
    {
        if (HasRendererStateChanged())
        {
            Refresh();
        }
    }

    private void OnValidate()
    {
        cropPixels = Mathf.Max(0f, cropPixels);
        featherPixels = Mathf.Max(0f, featherPixels);

        if (!isActiveAndEnabled)
        {
            return;
        }

        ResolveTargetRenderer();
        CaptureOriginalState();
        RefreshPreviewProperties();
    }

    private void OnDisable()
    {
        if (Application.isPlaying)
        {
            RestoreOriginalState();
        }
    }

    private void OnDestroy()
    {
        if (Application.isPlaying)
        {
            RestoreOriginalState();
        }
    }

    public void Refresh()
    {
        ResolveTargetRenderer();
        CaptureOriginalState();

        if (targetRenderer == null || cropMaterial == null)
        {
            return;
        }

        if (targetRenderer.drawMode != SpriteDrawMode.Simple)
        {
            Debug.LogWarning($"[{nameof(SpriteCropFeather)}] '{name}' only supports SpriteRenderer Simple draw mode.", this);
            return;
        }

        if (Application.isPlaying && targetRenderer.sharedMaterial != cropMaterial)
        {
            targetRenderer.sharedMaterial = cropMaterial;
        }

        if (targetRenderer.sharedMaterial != cropMaterial)
        {
            return;
        }

        ApplyPropertyBlock();
        materialApplied = true;
        CacheRendererState();
    }

    [ContextMenu("Apply Crop Material")]
    public void ApplyConfiguredMaterial()
    {
        AssignTargetRendererIfMissing();
        CaptureOriginalState();
        if (targetRenderer == null || cropMaterial == null)
        {
            return;
        }

        if (targetRenderer.sharedMaterial != cropMaterial)
        {
            targetRenderer.sharedMaterial = cropMaterial;
        }

        ApplyPropertyBlock();
        materialApplied = true;
        CacheRendererState();
    }

    private void ResolveTargetRenderer()
    {
        if (targetRenderer == null && Application.isPlaying)
        {
            targetRenderer = GetComponent<SpriteRenderer>();
        }
    }

    private void AssignTargetRendererIfMissing()
    {
        if (targetRenderer == null)
        {
            targetRenderer = GetComponent<SpriteRenderer>();
        }
    }

    private void CaptureOriginalState()
    {
        if (originalStateCaptured || targetRenderer == null)
        {
            return;
        }

        originalSharedMaterial = targetRenderer.sharedMaterial;
        originalPropertyBlock ??= new MaterialPropertyBlock();
        originalPropertyBlock.Clear();
        targetRenderer.GetPropertyBlock(originalPropertyBlock);
        originalStateCaptured = true;
    }

    private bool HasRendererStateChanged()
    {
        if (targetRenderer == null)
        {
            return false;
        }

        return targetRenderer.sprite != lastSprite ||
               targetRenderer.flipX != lastFlipX ||
               targetRenderer.flipY != lastFlipY ||
               cropSide != lastCropSide ||
               !Mathf.Approximately(cropPixels, lastCropPixels) ||
               !Mathf.Approximately(featherPixels, lastFeatherPixels) ||
               featherMode != lastFeatherMode ||
               (Application.isPlaying && targetRenderer.sharedMaterial != cropMaterial);
    }

    private void ApplyPropertyBlock()
    {
        propertyBlock ??= new MaterialPropertyBlock();
        propertyBlock.Clear();
        targetRenderer.GetPropertyBlock(propertyBlock);

        var sprite = targetRenderer.sprite;
        if (sprite == null)
        {
            propertyBlock.SetFloat(CropDirectionId, (float)cropSide);
            propertyBlock.SetVector(CropFeatherId, Vector4.zero);
            propertyBlock.SetVector(LocalBoundsId, new Vector4(0f, 0f, 1f, 1f));
            propertyBlock.SetVector(FlipFlagsId, Vector4.zero);
            targetRenderer.SetPropertyBlock(propertyBlock);
            return;
        }

        var edgeLength = cropSide is CropSide.Top or CropSide.Bottom ? sprite.rect.height : sprite.rect.width;
        var clampedCropPixels = Mathf.Min(cropPixels, edgeLength);
        var clampedFeatherPixels = Mathf.Min(featherPixels, Mathf.Max(0f, edgeLength - clampedCropPixels));
        var bounds = sprite.bounds;
        var cropNormalized = edgeLength > 0f ? clampedCropPixels / edgeLength : 0f;
        var featherNormalized = edgeLength > 0f ? clampedFeatherPixels / edgeLength : 0f;

        propertyBlock.SetFloat(CropDirectionId, (float)cropSide);
        propertyBlock.SetVector(CropFeatherId, new Vector4(cropNormalized, featherNormalized, (float)featherMode, 0f));
        propertyBlock.SetVector(LocalBoundsId, new Vector4(bounds.min.x, bounds.min.y, Mathf.Max(bounds.size.x, 0.0001f), Mathf.Max(bounds.size.y, 0.0001f)));
        propertyBlock.SetVector(FlipFlagsId, new Vector4(targetRenderer.flipX ? 1f : 0f, targetRenderer.flipY ? 1f : 0f, 0f, 0f));
        targetRenderer.SetPropertyBlock(propertyBlock);
    }

    private void CacheRendererState()
    {
        lastSprite = targetRenderer != null ? targetRenderer.sprite : null;
        lastFlipX = targetRenderer != null && targetRenderer.flipX;
        lastFlipY = targetRenderer != null && targetRenderer.flipY;
        lastCropSide = cropSide;
        lastCropPixels = cropPixels;
        lastFeatherPixels = featherPixels;
        lastFeatherMode = featherMode;
    }

    private void RefreshPreviewProperties()
    {
        if (targetRenderer != null && targetRenderer.sharedMaterial == cropMaterial)
        {
            ApplyPropertyBlock();
            CacheRendererState();
        }
    }

    private void RestoreOriginalState()
    {
        if (!materialApplied || targetRenderer == null)
        {
            return;
        }

        targetRenderer.sharedMaterial = originalSharedMaterial;
        targetRenderer.SetPropertyBlock(originalPropertyBlock);
        materialApplied = false;
    }
}
