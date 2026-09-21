using UnityEngine;

/// <summary>
/// Draws a fixed gold border around the uncollected artwork of a <see cref="Collectible"/>.
///
/// The border sprite is the fragment's Collected artwork: it is the same puzzle piece drawn
/// slightly larger and hollow, so rendering it behind the Uncollected artwork leaves a rim.
/// The gold color and the slow pulse come from the golden highlight shader, driven per renderer
/// through a property block, so all fragments share one material and one set of parameters.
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
    [Tooltip("未收集主体渲染器，用于对齐中心与设置排序。留空时从父节点自动解析。")]
    [SerializeField] private SpriteRenderer targetRenderer;

    [Header("Gold Border")]
    [SerializeField] private Color goldColor = new(1f, 0.66f, 0.08f, 1f);
    [SerializeField] [ColorUsage(true, true)] private Color goldEmissionColor = new(1f, 0.48f, 0.03f, 1f);
    [Tooltip("固定金色强度，1 表示边框完全变成金色。")]
    [SerializeField] [Range(0f, 1f)] private float goldStrength = 1f;
    [Tooltip("边框相对未收集主体的排序偏移，负值表示绘制在主体之下。")]
    [SerializeField] private int sortingOrderOffset = -1;

    [Header("Gold Pulse")]
    [Tooltip("闪烁频率（Hz），0.5 表示 2 秒一个周期。")]
    [SerializeField] [Min(0f)] private float pulseFrequency = 0.5f;
    [Tooltip("脉冲最暗时的发光强度。")]
    [SerializeField] [Min(0f)] private float minEmissionStrength = 0.08f;
    [Tooltip("脉冲最亮时的发光强度。")]
    [SerializeField] [Min(0f)] private float maxEmissionStrength = 0.75f;

    private MaterialPropertyBlock propertyBlock;
    private Sprite collectedSprite;
    private Sprite uncollectedSprite;
    private bool visualStatePending;

    public float PulseFrequency => pulseFrequency;
    public float MinEmissionStrength => minEmissionStrength;
    public float MaxEmissionStrength => maxEmissionStrength;

    private void Awake()
    {
        AssignReferences();
    }

    private void OnEnable()
    {
        AssignReferences();
        ApplyVisualState();
    }

    private void OnValidate()
    {
        pulseFrequency = Mathf.Max(0f, pulseFrequency);
        minEmissionStrength = Mathf.Max(0f, minEmissionStrength);
        maxEmissionStrength = Mathf.Max(minEmissionStrength, maxEmissionStrength);
        goldStrength = Mathf.Clamp01(goldStrength);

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

        // Unscaled time keeps the pulse running while the game is frozen after a death.
        if (Application.isPlaying)
        {
            ApplyPulse(Time.unscaledTime);
        }
    }

    /// <summary>
    /// Assigns the border artwork and aligns it with the uncollected artwork.
    /// Called by <see cref="Collectible"/> every time the fragment visual is refreshed.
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

        borderRenderer.sprite = sprite;
        borderRenderer.enabled = true;

        AlignWithTarget();
        ApplySortingOrder();
        if (Application.isPlaying)
        {
            ApplyPulse(Time.unscaledTime);
        }
        else
        {
            // Edit mode / prefab stage: show the border at its brightest, without animating.
            ApplyPropertyBlock(maxEmissionStrength);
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

    private void ApplyPulse(float time)
    {
        var pulse = 0.5f + 0.5f * Mathf.Sin(time * pulseFrequency * Mathf.PI * 2f);
        var emissionStrength = Mathf.Lerp(minEmissionStrength, maxEmissionStrength, pulse);
        ApplyPropertyBlock(emissionStrength);
    }

    private void ApplyPropertyBlock(float emissionStrength)
    {
        if (borderRenderer == null)
        {
            return;
        }

        propertyBlock ??= new MaterialPropertyBlock();
        borderRenderer.GetPropertyBlock(propertyBlock);
        propertyBlock.SetColor(GoldColorId, goldColor);
        propertyBlock.SetFloat(GoldStrengthId, goldStrength);
        propertyBlock.SetColor(GoldEmissionColorId, goldEmissionColor);
        propertyBlock.SetFloat(GoldEmissionStrengthId, emissionStrength);
        borderRenderer.SetPropertyBlock(propertyBlock);
    }
}
