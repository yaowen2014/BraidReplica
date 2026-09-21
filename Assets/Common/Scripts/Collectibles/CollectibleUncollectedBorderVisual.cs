using UnityEngine;

/// <summary>
/// Draws the uncollected gold border of a <see cref="Collectible"/>.
///
/// The border sprite is the fragment's Collected artwork: the same puzzle piece drawn slightly
/// larger and hollow, so rendering it behind the Uncollected artwork leaves a rim. The rim blinks
/// between a dark state and a bright state; the bright state uses the configured gold and is drawn
/// one screen pixel wider per side by scaling the border around the body centre.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(SpriteRenderer))]
public sealed class CollectibleUncollectedBorderVisual : MonoBehaviour
{
    private static readonly int GoldColorId = Shader.PropertyToID("_HighlightColor");
    private static readonly int GoldStrengthId = Shader.PropertyToID("_HighlightStrength");
    private static readonly int GoldEmissionColorId = Shader.PropertyToID("_EmissionColor");
    private static readonly int GoldEmissionStrengthId = Shader.PropertyToID("_EmissionStrength");

    [Header("References")]
    [SerializeField] private Material borderMaterial;
    [SerializeField] private SpriteRenderer borderRenderer;
    [Tooltip("未收集主体渲染器，用于对齐中心、设置排序与换算线宽。留空时从父节点自动解析。")]
    [SerializeField] private SpriteRenderer targetRenderer;
    [Tooltip("把屏幕像素换算成世界单位用的相机，留空时用 Camera.main。")]
    [SerializeField] private Camera referenceCamera;

    [Header("Border")]
    [Tooltip("暗态颜色，默认纯黑。")]
    [SerializeField] private Color dimColor = new(0f, 0f, 0f, 1f);
    [Tooltip("亮态颜色，默认现成金色。")]
    [SerializeField] private Color brightColor = new(1f, 0.66f, 0.08f, 1f);
    [SerializeField] [ColorUsage(true, true)] private Color emissionColor = new(1f, 0.48f, 0.03f, 1f);
    [Tooltip("固定高亮强度，1 表示边框颜色完全等于 dimColor / brightColor。")]
    [SerializeField] [Range(0f, 1f)] private float highlightStrength = 1f;
    [Tooltip("边框相对未收集主体的排序偏移，负值表示绘制在主体之下。")]
    [SerializeField] private int sortingOrderOffset = -1;

    [Header("Blink")]
    [Tooltip("闪烁周期（秒）。")]
    [SerializeField] [Min(0.05f)] private float period = 2f;
    [Tooltip("一个周期里亮态占比。")]
    [SerializeField] [Range(0f, 1f)] private float brightRatio = 0.5f;
    [Tooltip("亮暗过渡时长（秒），0 表示硬切。")]
    [SerializeField] [Min(0f)] private float fadeDuration = 0.15f;
    [SerializeField] [Min(0f)] private float dimEmissionStrength;
    [SerializeField] [Min(0f)] private float brightEmissionStrength = 0.75f;

    [Header("Line Width (screen pixels)")]
    [Tooltip("暗态相对当前线宽的额外宽度，单位是游戏画面像素。")]
    [SerializeField] [Min(0f)] private float dimExtraWidthPixels;
    [Tooltip("亮态相对当前线宽的额外宽度，单位是游戏画面像素；1 表示亮态每侧比暗态粗 1 个像素。")]
    [SerializeField] [Min(0f)] private float brightExtraWidthPixels = 1f;

    private MaterialPropertyBlock propertyBlock;
    private Sprite collectedSprite;
    private Sprite uncollectedSprite;
    private Vector3 baseLocalScale = Vector3.one;
    private float baseSpriteWidthWorld;
    private bool baseScaleCaptured;
    private bool visualStatePending;
    private Camera resolvedCamera;

    public float Period => period;
    public float BrightRatio => brightRatio;
    public float FadeDuration => fadeDuration;
    public Color DimColor => dimColor;
    public Color BrightColor => brightColor;
    public float DimEmissionStrength => dimEmissionStrength;
    public float BrightEmissionStrength => brightEmissionStrength;
    public float DimExtraWidthPixels => dimExtraWidthPixels;
    public float BrightExtraWidthPixels => brightExtraWidthPixels;

    /// <summary>0 = 暗态，1 = 亮态，中间值表示正在过渡。</summary>
    public float CurrentBlinkValue { get; private set; }

    private void Awake()
    {
        AssignReferences();
    }

    private void OnEnable()
    {
        AssignReferences();
        baseScaleCaptured = false;
        ApplyVisualState();
    }

    private void OnValidate()
    {
        period = Mathf.Max(0.05f, period);
        brightRatio = Mathf.Clamp01(brightRatio);
        fadeDuration = Mathf.Max(0f, fadeDuration);
        dimEmissionStrength = Mathf.Max(0f, dimEmissionStrength);
        brightEmissionStrength = Mathf.Max(0f, brightEmissionStrength);
        dimExtraWidthPixels = Mathf.Max(0f, dimExtraWidthPixels);
        brightExtraWidthPixels = Mathf.Max(0f, brightExtraWidthPixels);
        highlightStrength = Mathf.Clamp01(highlightStrength);

        AssignReferences();
        // Not applied here: assigning a SpriteRenderer sprite inside OnValidate makes Unity log
        // "SendMessage cannot be called during Awake, CheckConsistency, or OnValidate".
        visualStatePending = true;
    }

    private void LateUpdate()
    {
        if (visualStatePending)
        {
            ApplyVisualState();
        }

        // Unscaled time keeps the blink running while the game is frozen after a death.
        if (Application.isPlaying)
        {
            ApplyBlink(Time.unscaledTime);
        }
    }

    /// <summary>
    /// Assigns the border artwork. Called by <see cref="Collectible"/> whenever the fragment
    /// visual is refreshed.
    /// </summary>
    public void SetSprites(Sprite collectedSprite, Sprite uncollectedSprite)
    {
        this.collectedSprite = collectedSprite;
        this.uncollectedSprite = uncollectedSprite;
        AssignReferences();

        if (Application.isPlaying)
        {
            ApplyVisualState();
            return;
        }

        // Editor previews run inside OnValidate, so the visual update is deferred by one tick.
        visualStatePending = true;
    }

    private void AssignReferences()
    {
        if (borderRenderer == null)
        {
            borderRenderer = GetComponent<SpriteRenderer>();
        }

        if (targetRenderer == null && transform.parent != null)
        {
            targetRenderer = transform.parent.GetComponentInChildren<SpriteRenderer>(true);
        }
    }

    private void ApplyVisualState()
    {
        if (borderRenderer == null)
        {
            return;
        }

        visualStatePending = false;

        if (Application.isPlaying && borderMaterial != null && borderRenderer.sharedMaterial != borderMaterial)
        {
            borderRenderer.sharedMaterial = borderMaterial;
        }

        // Falls back to the authored sprite so a hand-picked artwork survives a refresh.
        var sprite = collectedSprite != null ? collectedSprite : borderRenderer.sprite;
        if (sprite == null)
        {
            borderRenderer.enabled = false;
            return;
        }

        // The authored scale is captured at the start of a play session; the editor preview never
        // writes a scale, so the value that reaches the prefab asset is always the artist's.
        if (!baseScaleCaptured && Application.isPlaying)
        {
            baseLocalScale = borderRenderer.transform.localScale;
            baseScaleCaptured = true;
        }

        if (Application.isPlaying)
        {
            borderRenderer.transform.localScale = baseLocalScale;
        }

        borderRenderer.sprite = sprite;
        borderRenderer.enabled = true;
        // World width of the artwork at the authored scale, used to turn extra width into scale.
        baseSpriteWidthWorld = borderRenderer.bounds.size.x;

        ApplySortingOrder();
        AlignWithTarget();
        if (Application.isPlaying)
        {
            ApplyBlink(Time.unscaledTime);
        }
        else
        {
            // Editor preview shows the bright state without the per-frame width scaling.
            CurrentBlinkValue = 1f;
            ApplyPropertyBlock(brightColor, brightEmissionStrength);
        }
    }

    /// <summary>
    /// The two artworks differ in size and may use different pivots, so the border is positioned
    /// (in world space) so that its sprite centre matches the uncollected sprite centre.
    /// </summary>
    private void AlignWithTarget()
    {
        if (borderRenderer == null || targetRenderer == null)
        {
            return;
        }

        var targetSprite = uncollectedSprite != null ? uncollectedSprite : targetRenderer.sprite;
        if (targetSprite == null || borderRenderer.sprite == null)
        {
            return;
        }

        var borderTransform = borderRenderer.transform;
        var targetCenter = targetRenderer.transform.TransformPoint(targetSprite.bounds.center);
        borderTransform.position = targetCenter - borderTransform.rotation * Vector3.Scale(
            borderTransform.lossyScale,
            borderRenderer.sprite.bounds.center);
    }

    private void ApplySortingOrder()
    {
        if (borderRenderer == null || targetRenderer == null)
        {
            return;
        }

        borderRenderer.sortingLayerID = targetRenderer.sortingLayerID;
        borderRenderer.sortingOrder = targetRenderer.sortingOrder + sortingOrderOffset;
    }

    private void ApplyBlink(float time)
    {
        if (borderRenderer == null)
        {
            return;
        }

        var value = EvaluateBlink(time);
        CurrentBlinkValue = value;

        ApplyPropertyBlock(
            Color.Lerp(dimColor, brightColor, value),
            Mathf.Lerp(dimEmissionStrength, brightEmissionStrength, value));
        ApplyWidth(Mathf.Lerp(dimExtraWidthPixels, brightExtraWidthPixels, value));
    }

    /// <summary>0 = 暗态，1 = 亮态；过渡只发生在亮态窗口的两端。</summary>
    private float EvaluateBlink(float time)
    {
        var clampedPeriod = Mathf.Max(period, 0.05f);
        var brightDuration = clampedPeriod * Mathf.Clamp01(brightRatio);
        var fade = Mathf.Min(fadeDuration, Mathf.Min(brightDuration, clampedPeriod - brightDuration) * 0.5f);
        var phase = Mathf.Repeat(time, clampedPeriod);

        float value;
        if (phase >= brightDuration)
        {
            value = 0f;
        }
        else if (fade <= 0f)
        {
            value = 1f;
        }
        else
        {
            value = Mathf.Clamp01(Mathf.Min(phase / fade, (brightDuration - phase) / fade));
        }

        return value * value * (3f - 2f * value);
    }

    /// <summary>Scales the border around the body centre so each side grows by the extra width.</summary>
    private void ApplyWidth(float extraWidthPixels)
    {
        if (!Application.isPlaying)
        {
            // Never write a computed scale outside play mode: it would be saved into the prefab.
            return;
        }

        var borderTransform = borderRenderer.transform;
        if (baseSpriteWidthWorld <= 0.0001f)
        {
            borderTransform.localScale = baseLocalScale;
            return;
        }

        var extraWidthWorld = PixelsToWorld(extraWidthPixels);
        var factor = 1f + 2f * extraWidthWorld / baseSpriteWidthWorld;
        borderTransform.localScale = baseLocalScale * Mathf.Max(factor, 0.001f);

        if (extraWidthWorld > 0f)
        {
            // Scaling happens around the pivot, so the sprite centre is realigned afterwards.
            AlignWithTarget();
        }
    }

    private float PixelsToWorld(float pixels)
    {
        if (pixels <= 0f)
        {
            return 0f;
        }

        var camera = ResolveReferenceCamera();
        if (camera != null && camera.orthographic)
        {
            var screenHeight = Mathf.Max(Screen.height, 1);
            return pixels * (camera.orthographicSize * 2f / screenHeight);
        }

        // Fallback keeps a sane border when there is no camera to convert with.
        var sprite = borderRenderer != null ? borderRenderer.sprite : null;
        return sprite != null && sprite.pixelsPerUnit > 0f ? pixels / sprite.pixelsPerUnit : 0f;
    }

    private Camera ResolveReferenceCamera()
    {
        if (referenceCamera != null)
        {
            return referenceCamera;
        }

        if (resolvedCamera == null)
        {
            resolvedCamera = Camera.main;
        }

        return resolvedCamera;
    }

    private void ApplyPropertyBlock(Color color, float emissionStrength)
    {
        if (borderRenderer == null)
        {
            return;
        }

        propertyBlock ??= new MaterialPropertyBlock();
        borderRenderer.GetPropertyBlock(propertyBlock);
        propertyBlock.SetColor(GoldColorId, color);
        propertyBlock.SetFloat(GoldStrengthId, highlightStrength);
        propertyBlock.SetColor(GoldEmissionColorId, emissionColor);
        propertyBlock.SetFloat(GoldEmissionStrengthId, emissionStrength);
        borderRenderer.SetPropertyBlock(propertyBlock);
    }
}
