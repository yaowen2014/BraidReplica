using UnityEngine;

/// <summary>
/// Applies a per-renderer color overlay while allowing all instances to share one material.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(SpriteRenderer))]
public sealed class SpriteColorOverlay : MonoBehaviour
{
    private static readonly int OverlayColorId = Shader.PropertyToID("_OverlayColor");

    [SerializeField] private SpriteRenderer targetRenderer;
    [SerializeField] private Material overlayMaterial;
    [SerializeField] private Color overlayColor = new(1f, 1f, 1f, 0f);

    private Material originalSharedMaterial;
    private bool originalStateCaptured;

    private MaterialPropertyBlock originalPropertyBlock;
    private MaterialPropertyBlock propertyBlock;
    private bool materialApplied;

    public SpriteRenderer TargetRenderer => targetRenderer;

    public Color OverlayColor
    {
        get => overlayColor;
        set
        {
            overlayColor = value;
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

    private void OnValidate()
    {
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

    public void SetOverlay(Color color)
    {
        OverlayColor = color;
    }

    public void ClearOverlay()
    {
        OverlayColor = new Color(overlayColor.r, overlayColor.g, overlayColor.b, 0f);
    }

    public void Refresh()
    {
        ResolveTargetRenderer();
        CaptureOriginalState();

        if (targetRenderer == null || overlayMaterial == null)
        {
            return;
        }

        if (Application.isPlaying && targetRenderer.sharedMaterial != overlayMaterial)
        {
            targetRenderer.sharedMaterial = overlayMaterial;
        }

        if (targetRenderer.sharedMaterial != overlayMaterial)
        {
            return;
        }

        propertyBlock ??= new MaterialPropertyBlock();
        targetRenderer.GetPropertyBlock(propertyBlock);
        propertyBlock.SetColor(OverlayColorId, overlayColor);
        targetRenderer.SetPropertyBlock(propertyBlock);
        materialApplied = true;
    }

    [ContextMenu("Apply Overlay Material")]
    public void ApplyConfiguredMaterial()
    {
        AssignTargetRendererIfMissing();
        CaptureOriginalState();
        if (targetRenderer == null || overlayMaterial == null)
        {
            return;
        }

        if (targetRenderer.sharedMaterial != overlayMaterial)
        {
            targetRenderer.sharedMaterial = overlayMaterial;
        }

        propertyBlock ??= new MaterialPropertyBlock();
        targetRenderer.GetPropertyBlock(propertyBlock);
        propertyBlock.SetColor(OverlayColorId, overlayColor);
        targetRenderer.SetPropertyBlock(propertyBlock);
        materialApplied = true;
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
        originalPropertyBlock = new MaterialPropertyBlock();
        targetRenderer.GetPropertyBlock(originalPropertyBlock);
        originalStateCaptured = true;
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

    private void RefreshPreviewProperties()
    {
        if (targetRenderer == null || targetRenderer.sharedMaterial != overlayMaterial)
        {
            return;
        }

        propertyBlock ??= new MaterialPropertyBlock();
        targetRenderer.GetPropertyBlock(propertyBlock);
        propertyBlock.SetColor(OverlayColorId, overlayColor);
        targetRenderer.SetPropertyBlock(propertyBlock);
    }
}
