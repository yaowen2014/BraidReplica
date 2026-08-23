using UnityEngine;

[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(SpriteRenderer))]
public sealed class GoldenHighlightSpriteRenderer : MonoBehaviour
{
    private static readonly int HighlightStrengthId = Shader.PropertyToID("_HighlightStrength");
    private static readonly int EmissionStrengthId = Shader.PropertyToID("_EmissionStrength");
    private static readonly int AlphaMultiplierId = Shader.PropertyToID("_AlphaMultiplier");

    [SerializeField] private SpriteRenderer targetRenderer;
    [SerializeField] private Material highlightMaterial;
    [SerializeField] private bool highlightEnabled = true;
    [Header("Per-Renderer Overrides")]
    [SerializeField] [Range(0f, 1f)] private float highlightStrength = 1f;
    [SerializeField] [Min(0f)] private float emissionStrength;
    [SerializeField] [Range(0f, 1f)] private float alphaMultiplier = 1f;

    [SerializeField] [HideInInspector] private Material originalSharedMaterial;
    private MaterialPropertyBlock originalPropertyBlock;
    private MaterialPropertyBlock propertyBlock;
    [SerializeField] [HideInInspector] private bool originalStateCaptured;
    private bool highlightApplied;

    public bool IsHighlighted => highlightApplied;

    private void Reset()
    {
        targetRenderer = GetComponent<SpriteRenderer>();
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
        Refresh();
    }

    private void OnDisable()
    {
        RestoreOriginalState();
    }

    private void OnDestroy()
    {
        RestoreOriginalState();
    }

    private void OnValidate()
    {
        highlightStrength = Mathf.Clamp01(highlightStrength);
        emissionStrength = Mathf.Max(0f, emissionStrength);
        alphaMultiplier = Mathf.Clamp01(alphaMultiplier);

        if (!isActiveAndEnabled)
        {
            return;
        }

        ResolveTargetRenderer();
        CaptureOriginalState();
        Refresh();
    }

    public void SetHighlighted(bool enabled)
    {
        highlightEnabled = enabled;
        Refresh();
    }

    public void SetHighlightStrength(float value)
    {
        highlightStrength = Mathf.Clamp01(value);
        RefreshPropertyBlock();
    }

    public void SetEmissionStrength(float value)
    {
        emissionStrength = Mathf.Max(0f, value);
        RefreshPropertyBlock();
    }

    public void SetAlphaMultiplier(float value)
    {
        alphaMultiplier = Mathf.Clamp01(value);
        RefreshPropertyBlock();
    }

    public void Refresh()
    {
        ResolveTargetRenderer();
        CaptureOriginalState();

        if (!highlightEnabled || targetRenderer == null || highlightMaterial == null)
        {
            RestoreOriginalState();
            return;
        }

        if (targetRenderer.sharedMaterial != highlightMaterial)
        {
            targetRenderer.sharedMaterial = highlightMaterial;
        }

        ApplyPropertyBlock();
        highlightApplied = true;
    }

    private void RefreshPropertyBlock()
    {
        if (highlightApplied)
        {
            ApplyPropertyBlock();
        }
    }

    private void ResolveTargetRenderer()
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

    private void ApplyPropertyBlock()
    {
        if (targetRenderer == null)
        {
            return;
        }

        propertyBlock ??= new MaterialPropertyBlock();
        propertyBlock.Clear();
        targetRenderer.GetPropertyBlock(propertyBlock);
        propertyBlock.SetFloat(HighlightStrengthId, highlightStrength);
        propertyBlock.SetFloat(EmissionStrengthId, emissionStrength);
        propertyBlock.SetFloat(AlphaMultiplierId, alphaMultiplier);
        targetRenderer.SetPropertyBlock(propertyBlock);
    }

    private void RestoreOriginalState()
    {
        if (!highlightApplied || targetRenderer == null)
        {
            return;
        }

        targetRenderer.sharedMaterial = originalSharedMaterial;
        if (originalPropertyBlock != null)
        {
            targetRenderer.SetPropertyBlock(originalPropertyBlock);
        }
        else
        {
            targetRenderer.SetPropertyBlock(null);
        }

        highlightApplied = false;
    }
}
