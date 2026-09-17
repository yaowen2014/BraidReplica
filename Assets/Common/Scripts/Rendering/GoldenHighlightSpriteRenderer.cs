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

    private Material originalSharedMaterial;
    private MaterialPropertyBlock originalPropertyBlock;
    private MaterialPropertyBlock propertyBlock;
    private bool originalStateCaptured;
    private bool highlightApplied;

    public bool IsHighlighted => highlightApplied;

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
        RefreshPreviewProperties();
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

        if (Application.isPlaying && targetRenderer.sharedMaterial != highlightMaterial)
        {
            targetRenderer.sharedMaterial = highlightMaterial;
        }

        if (targetRenderer.sharedMaterial != highlightMaterial)
        {
            return;
        }

        ApplyPropertyBlock();
        highlightApplied = true;
    }

    [ContextMenu("Apply Highlight Material")]
    public void ApplyConfiguredMaterial()
    {
        AssignTargetRendererIfMissing();
        CaptureOriginalState();
        if (targetRenderer == null || highlightMaterial == null)
        {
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

    private void RefreshPreviewProperties()
    {
        if (highlightEnabled && targetRenderer != null && targetRenderer.sharedMaterial == highlightMaterial)
        {
            ApplyPropertyBlock();
        }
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
