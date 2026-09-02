using UnityEngine;

[DisallowMultipleComponent]
public sealed class KC054FigmaStyleImageAdjustmentShaderController : MonoBehaviour
{
    private static readonly int ExposureId = Shader.PropertyToID("_Exposure");
    private static readonly int ContrastId = Shader.PropertyToID("_Contrast");
    private static readonly int SaturationId = Shader.PropertyToID("_Saturation");
    private static readonly int TemperatureId = Shader.PropertyToID("_Temperature");
    private static readonly int TemperatureStrengthId = Shader.PropertyToID("_TemperatureStrength");
    private static readonly int TintId = Shader.PropertyToID("_Tint");
    private static readonly int HighlightsId = Shader.PropertyToID("_Highlights");
    private static readonly int ShadowsId = Shader.PropertyToID("_Shadows");

    [Header("Scene References")]
    [SerializeField] private SpriteRenderer primaryPreview;
    [SerializeField] private SpriteRenderer comparisonPreview;
    [SerializeField] private SpriteRenderer alphaPreview;
    [SerializeField] private Material adjustmentMaterial;

    private MaterialPropertyBlock primaryProperties;
    private MaterialPropertyBlock comparisonProperties;
    private MaterialPropertyBlock alphaProperties;
    private Vector2 panelScroll;

    [Header("Live Adjustment")]
    [SerializeField, Range(-3f, 3f)] private float exposure;
    [SerializeField, Range(-1f, 1f)] private float contrast;
    [SerializeField, Range(-1f, 1f)] private float saturation;
    [SerializeField, Range(-1f, 1f)] private float temperature;
    [SerializeField, Range(0f, 0.5f)] private float temperatureStrength = 0.16f;
    [SerializeField, Range(-1f, 1f)] private float tint;
    [SerializeField, Range(-1f, 1f)] private float highlights;
    [SerializeField, Range(-1f, 1f)] private float shadows;

    private void Awake()
    {
        if (primaryPreview == null || comparisonPreview == null || alphaPreview == null || adjustmentMaterial == null)
        {
            throw new System.InvalidOperationException("KC054 的材质或 SpriteRenderer 引用未配置。");
        }

        primaryPreview.sharedMaterial = adjustmentMaterial;
        comparisonPreview.sharedMaterial = adjustmentMaterial;
        alphaPreview.sharedMaterial = adjustmentMaterial;
        EnsurePropertyBlocks();
        ResetToNeutral();
    }

    private void Start()
    {
        ApplyAllProperties();
    }

    private void OnValidate()
    {
        ClampValues();
        if (isActiveAndEnabled)
        {
            ApplyAllProperties();
        }
    }

    private void ResetToNeutral()
    {
        exposure = 0f;
        contrast = 0f;
        saturation = 0f;
        temperature = 0f;
        temperatureStrength = 0.16f;
        tint = 0f;
        highlights = 0f;
        shadows = 0f;
        ApplyAllProperties();
    }

    private void ApplyPreset(int preset)
    {
        ResetToNeutral();
        switch (preset)
        {
            case 1: // Warm Contrast
                exposure = 0.2f;
                contrast = 0.45f;
                saturation = 0.25f;
                temperature = 0.65f;
                temperatureStrength = 0.2f;
                tint = 0.12f;
                highlights = -0.2f;
                shadows = 0.12f;
                break;
            case 2: // Cool Desaturated
                exposure = -0.15f;
                contrast = -0.1f;
                saturation = -0.6f;
                temperature = -0.65f;
                temperatureStrength = 0.2f;
                tint = -0.08f;
                highlights = -0.15f;
                shadows = 0.08f;
                break;
            case 3: // Lift Shadows / Reduce Highlights
                exposure = 0.05f;
                contrast = 0.08f;
                saturation = 0.08f;
                highlights = -0.65f;
                shadows = 0.7f;
                break;
        }

        ApplyAllProperties();
    }

    private void EnsurePropertyBlocks()
    {
        primaryProperties ??= new MaterialPropertyBlock();
        comparisonProperties ??= new MaterialPropertyBlock();
        alphaProperties ??= new MaterialPropertyBlock();
    }

    private void ApplyAllProperties()
    {
        if (primaryPreview == null || comparisonPreview == null || alphaPreview == null)
        {
            return;
        }

        ClampValues();
        EnsurePropertyBlocks();
        Apply(primaryPreview, primaryProperties, exposure, contrast, saturation, temperature, temperatureStrength, tint, highlights, shadows);

        // A deliberately different parameter set proves that each renderer can share
        // the one Material while retaining independent per-renderer appearance.
        Apply(comparisonPreview, comparisonProperties, 0.35f, 0.32f, -0.24f, -0.5f, 0.24f, -0.1f, -0.38f, 0.45f);
        Apply(alphaPreview, alphaProperties, 0.15f, 0.2f, 0.3f, 0.42f, 0.1f, 0.08f, -0.2f, 0.3f);
    }

    private static void Apply(SpriteRenderer renderer, MaterialPropertyBlock properties, float valueExposure, float valueContrast, float valueSaturation, float valueTemperature, float valueTemperatureStrength, float valueTint, float valueHighlights, float valueShadows)
    {
        properties.Clear();
        renderer.GetPropertyBlock(properties);
        properties.SetFloat(ExposureId, valueExposure);
        properties.SetFloat(ContrastId, valueContrast);
        properties.SetFloat(SaturationId, valueSaturation);
        properties.SetFloat(TemperatureId, valueTemperature);
        properties.SetFloat(TemperatureStrengthId, valueTemperatureStrength);
        properties.SetFloat(TintId, valueTint);
        properties.SetFloat(HighlightsId, valueHighlights);
        properties.SetFloat(ShadowsId, valueShadows);
        renderer.SetPropertyBlock(properties);
    }

    private void ClampValues()
    {
        exposure = Mathf.Clamp(exposure, -3f, 3f);
        contrast = Mathf.Clamp(contrast, -1f, 1f);
        saturation = Mathf.Clamp(saturation, -1f, 1f);
        temperature = Mathf.Clamp(temperature, -1f, 1f);
        temperatureStrength = Mathf.Clamp(temperatureStrength, 0f, 0.5f);
        tint = Mathf.Clamp(tint, -1f, 1f);
        highlights = Mathf.Clamp(highlights, -1f, 1f);
        shadows = Mathf.Clamp(shadows, -1f, 1f);
    }

    private void OnGUI()
    {
        var panelWidth = Mathf.Min(470f, Screen.width - 24f);
        GUILayout.BeginArea(new Rect(12f, Screen.height - 310f, panelWidth, 298f), GUI.skin.box);
        panelScroll = GUILayout.BeginScrollView(panelScroll);
        GUILayout.Label("Figma-Style Image Adjustment · 当前参数仅作用于中间预览", GUI.skin.label);
        exposure = DrawSlider("Exposure (EV)", exposure, -3f, 3f);
        contrast = DrawSlider("Contrast", contrast, -1f, 1f);
        saturation = DrawSlider("Saturation", saturation, -1f, 1f);
        temperature = DrawSlider("Temperature", temperature, -1f, 1f);
        temperatureStrength = DrawSlider("Temperature Strength (Advanced)", temperatureStrength, 0f, 0.5f);
        tint = DrawSlider("Tint", tint, -1f, 1f);
        highlights = DrawSlider("Highlights", highlights, -1f, 1f);
        shadows = DrawSlider("Shadows", shadows, -1f, 1f);

        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Neutral")) ApplyPreset(0);
        if (GUILayout.Button("Warm Contrast")) ApplyPreset(1);
        if (GUILayout.Button("Cool Desaturated")) ApplyPreset(2);
        if (GUILayout.Button("Lift Shadows")) ApplyPreset(3);
        GUILayout.EndHorizontal();

        var materialShared = primaryPreview != null && comparisonPreview != null && ReferenceEquals(primaryPreview.sharedMaterial, comparisonPreview.sharedMaterial);
        GUILayout.Label(materialShared
            ? "✓ 中、右预览共享同一个 Material；差异来自 MaterialPropertyBlock。"
            : "✗ 共享材质验证失败。", GUI.skin.label);
        GUILayout.EndScrollView();
        GUILayout.EndArea();

        ApplyAllProperties();
    }

    private static float DrawSlider(string label, float value, float min, float max)
    {
        GUILayout.BeginHorizontal();
        GUILayout.Label(label, GUILayout.Width(118f));
        value = GUILayout.HorizontalSlider(value, min, max, GUILayout.Width(220f));
        GUILayout.Label(value.ToString("0.00"), GUILayout.Width(44f));
        GUILayout.EndHorizontal();
        return value;
    }
}
