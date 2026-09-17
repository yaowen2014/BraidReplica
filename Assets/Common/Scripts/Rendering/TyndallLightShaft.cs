using UnityEngine;

/// <summary>
/// Drives a reusable 2D Tyndall light shaft without creating a unique material per renderer.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(SpriteRenderer))]
public sealed class TyndallLightShaft : MonoBehaviour
{
    private static readonly int ShaftColorId = Shader.PropertyToID("_ShaftColor");
    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
    private static readonly int TopWidthId = Shader.PropertyToID("_TopWidth");
    private static readonly int BottomWidthId = Shader.PropertyToID("_BottomWidth");
    private static readonly int EdgeSoftnessId = Shader.PropertyToID("_EdgeSoftness");
    private static readonly int CoreSharpnessId = Shader.PropertyToID("_CoreSharpness");
    private static readonly int NoiseScaleId = Shader.PropertyToID("_NoiseScale");
    private static readonly int NoiseStrengthId = Shader.PropertyToID("_NoiseStrength");
    private static readonly int NoiseScrollSpeedId = Shader.PropertyToID("_NoiseScrollSpeed");
    private static readonly int NoisePhaseId = Shader.PropertyToID("_NoisePhase");
    private static readonly int BreathAmountId = Shader.PropertyToID("_BreathAmount");
    private static readonly int BreathSpeedId = Shader.PropertyToID("_BreathSpeed");

    [Header("Rendering")]
    [SerializeField] private SpriteRenderer targetRenderer;
    [SerializeField] private Material shaftMaterial;
    [SerializeField] private Color shaftColor = new(1f, 0.82f, 0.42f, 0.34f);
    [SerializeField, Min(0f)] private float intensity = 1f;
    [SerializeField, Range(0.01f, 0.5f)] private float topWidth = 0.16f;
    [SerializeField, Range(0.01f, 0.5f)] private float bottomWidth = 0.42f;
    [SerializeField, Range(0.005f, 0.3f)] private float edgeSoftness = 0.12f;
    [SerializeField, Range(0.25f, 6f)] private float coreSharpness = 1.8f;

    [Header("Canopy Breakup")]
    [SerializeField, Min(0.1f)] private float noiseScale = 3.2f;
    [SerializeField, Range(0f, 1f)] private float noiseStrength = 0.52f;
    [SerializeField, Min(0f)] private float noiseScrollSpeed = 0.08f;

    [Header("Motion")]
    [SerializeField] private int randomSeed = 1;
    [SerializeField] private bool animate = true;
    [SerializeField, Min(0f)] private float swayDistance = 0.12f;
    [SerializeField, Min(0f)] private float swayAngle = 1.2f;
    [SerializeField, Min(0f)] private float swaySpeed = 0.18f;
    [SerializeField, Range(0f, 1f)] private float widthBreathAmount = 0.05f;
    [SerializeField, Range(0f, 1f)] private float intensityBreathAmount = 0.08f;

    private MaterialPropertyBlock propertyBlock;
    private Vector3 restLocalPosition;
    private Quaternion restLocalRotation;
    private Vector3 restLocalScale;
    private bool restPoseCaptured;
    private float runtimeIntensityMultiplier = 1f;

    public SpriteRenderer TargetRenderer => targetRenderer;
    public Material ShaftMaterial => shaftMaterial;

    /// <summary>
    /// Configures this shaft for a batch controller. The existing standalone Motion settings
    /// are disabled so the batch can own its transform and lifecycle intensity.
    /// </summary>
    public void ConfigureBatchRuntime(int seed, float intensityMultiplier)
    {
        randomSeed = seed;
        animate = false;
        SetRuntimeIntensityMultiplier(intensityMultiplier);
    }

    /// <summary>Applies a non-negative multiplier to this shaft's configured static intensity.</summary>
    public void SetRuntimeIntensityMultiplier(float multiplier)
    {
        runtimeIntensityMultiplier = Mathf.Max(0f, multiplier);
        ApplyProperties();
    }

    /// <summary>Restores the runtime intensity used by normal standalone shafts.</summary>
    public void ResetRuntimeIntensityMultiplier()
    {
        SetRuntimeIntensityMultiplier(1f);
    }

    private void Reset()
    {
        AssignRendererIfMissing();
    }

    private void Awake()
    {
        ResolveRenderer();
        CaptureRestPose();
    }

    private void OnEnable()
    {
        ResolveRenderer();
        if (!restPoseCaptured)
        {
            CaptureRestPose();
        }

        if (Application.isPlaying)
        {
            Refresh();
        }
        else
        {
            RefreshPreviewProperties();
        }
    }

    private void OnValidate()
    {
        ResolveRenderer();
        if (!Application.isPlaying)
        {
            CaptureRestPose();
        }

        if (Application.isPlaying)
        {
            Refresh();
        }
        else
        {
            RefreshPreviewProperties();
        }
    }

    private void Update()
    {
        if (targetRenderer == null)
        {
            return;
        }

        if (Application.isPlaying && animate)
        {
            ApplyMotion(Time.time);
        }

        ApplyProperties();
    }

    /// <summary>Re-record the transform used as the center of the shaft's movement.</summary>
    public void CaptureRestPose()
    {
        restLocalPosition = transform.localPosition;
        restLocalRotation = transform.localRotation;
        restLocalScale = transform.localScale;
        restPoseCaptured = true;
    }

    /// <summary>Applies the shared material and the per-renderer shader parameters.</summary>
    public void Refresh()
    {
        ResolveRenderer();
        if (targetRenderer == null || shaftMaterial == null)
        {
            return;
        }

        if (Application.isPlaying && targetRenderer.sharedMaterial != shaftMaterial)
        {
            targetRenderer.sharedMaterial = shaftMaterial;
        }

        if (targetRenderer.sharedMaterial != shaftMaterial)
        {
            return;
        }

        ApplyProperties();
    }

    [ContextMenu("Apply Shaft Material")]
    public void ApplyConfiguredMaterial()
    {
        AssignRendererIfMissing();
        if (targetRenderer == null || shaftMaterial == null)
        {
            return;
        }

        if (targetRenderer.sharedMaterial != shaftMaterial)
        {
            targetRenderer.sharedMaterial = shaftMaterial;
        }

        ApplyProperties();
    }

    private void ResolveRenderer()
    {
        if (targetRenderer == null && Application.isPlaying)
        {
            targetRenderer = GetComponent<SpriteRenderer>();
        }
    }

    private void AssignRendererIfMissing()
    {
        if (targetRenderer == null)
        {
            targetRenderer = GetComponent<SpriteRenderer>();
        }
    }

    private void ApplyMotion(float time)
    {
        if (!restPoseCaptured)
        {
            CaptureRestPose();
        }

        var phase = randomSeed * 1.6180339f;
        var sway = Mathf.Sin(time * swaySpeed + phase);
        var secondarySway = Mathf.Sin(time * (swaySpeed * 0.61f + 0.03f) + phase * 2.17f);
        transform.localPosition = restLocalPosition + new Vector3((sway * 0.75f + secondarySway * 0.25f) * swayDistance, 0f, 0f);
        transform.localRotation = restLocalRotation * Quaternion.Euler(0f, 0f, sway * swayAngle + secondarySway * swayAngle * 0.35f);
        transform.localScale = new Vector3(restLocalScale.x * (1f + sway * widthBreathAmount), restLocalScale.y, restLocalScale.z);
    }

    private void ApplyProperties()
    {
        if (targetRenderer == null)
        {
            return;
        }

        propertyBlock ??= new MaterialPropertyBlock();
        targetRenderer.GetPropertyBlock(propertyBlock);
        var phase = randomSeed * 1.6180339f;

        propertyBlock.SetColor(ShaftColorId, shaftColor);
        propertyBlock.SetFloat(IntensityId, intensity * runtimeIntensityMultiplier);
        propertyBlock.SetFloat(TopWidthId, topWidth);
        propertyBlock.SetFloat(BottomWidthId, bottomWidth);
        propertyBlock.SetFloat(EdgeSoftnessId, edgeSoftness);
        propertyBlock.SetFloat(CoreSharpnessId, coreSharpness);
        propertyBlock.SetFloat(NoiseScaleId, noiseScale);
        propertyBlock.SetFloat(NoiseStrengthId, noiseStrength);
        propertyBlock.SetFloat(NoiseScrollSpeedId, noiseScrollSpeed);
        propertyBlock.SetFloat(NoisePhaseId, phase);
        propertyBlock.SetFloat(BreathAmountId, animate ? intensityBreathAmount : 0f);
        propertyBlock.SetFloat(BreathSpeedId, swaySpeed * 0.83f + 0.04f);
        targetRenderer.SetPropertyBlock(propertyBlock);
    }

    private void RefreshPreviewProperties()
    {
        if (targetRenderer != null && targetRenderer.sharedMaterial == shaftMaterial)
        {
            ApplyProperties();
        }
    }
}
