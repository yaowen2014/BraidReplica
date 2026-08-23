using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

[DisallowMultipleComponent]
public sealed class KC053GoldenHighlightMaterialLabController : MonoBehaviour
{
    private static readonly int HighlightColorId = Shader.PropertyToID("_HighlightColor");
    private static readonly int ShadowColorId = Shader.PropertyToID("_ShadowColor");
    private static readonly int HighlightStrengthId = Shader.PropertyToID("_HighlightStrength");
    private static readonly int BrightnessId = Shader.PropertyToID("_Brightness");
    private static readonly int ContrastId = Shader.PropertyToID("_Contrast");
    private static readonly int ShadowStrengthId = Shader.PropertyToID("_ShadowStrength");
    private static readonly int SaturationId = Shader.PropertyToID("_Saturation");
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
    private static readonly int EmissionStrengthId = Shader.PropertyToID("_EmissionStrength");
    private static readonly int AlphaMultiplierId = Shader.PropertyToID("_AlphaMultiplier");

    [Header("Scene References")]
    [SerializeField] private SpriteRenderer primaryPreview;
    [SerializeField] private SpriteRenderer comparisonPreview;
    [SerializeField] private SpriteRenderer nonWoodPreview;
    [SerializeField] private Material goldenHighlightMaterial;
    [SerializeField] private Volume previewVolume;
    [SerializeField] private VolumeProfile sourceVolumeProfile;

    // MaterialPropertyBlock is runtime-only and Unity does not serialize it.
    // Initialize it explicitly after scene deserialization rather than relying
    // on a field initializer on a MonoBehaviour.
    private MaterialPropertyBlock primaryProperties;
    private MaterialPropertyBlock comparisonProperties;
    private MaterialPropertyBlock nonWoodProperties;

    private VolumeProfile runtimeVolumeProfile;
    private Bloom bloom;
    private Texture2D checkerTexture;
    private Sprite checkerSprite;
    private Vector2 pageScrollPosition;
    private TextMesh[] worldLabels;
    private int activePage;
    private int activeChallenge;
    private bool bloomEnabled = true;

    private Color highlightColor = new(1f, 0.66f, 0.08f, 1f);
    private Color shadowColor = new(0.22f, 0.075f, 0.005f, 1f);
    private Color emissionColor = new(1f, 0.48f, 0.03f, 1f);
    private float highlightStrength = 1f;
    private float brightness = 1.25f;
    private float contrast = 1.2f;
    private float shadowStrength = 0.75f;
    private float saturation = 1.15f;
    private float emissionStrength = 0.5f;
    private float alphaMultiplier = 1f;

    private static readonly string[] PageNames =
    {
        "1 色彩映射",
        "2 细节层次",
        "3 发光与透明",
        "4 共享材质"
    };

    private static readonly string[] CompactPageNames =
    {
        "色彩",
        "层次",
        "发光",
        "共享"
    };

    private static readonly string[] ChallengeNames =
    {
        "保留原图",
        "做出金属金",
        "做出泛光目标"
    };

    private void Awake()
    {
        if (goldenHighlightMaterial == null || primaryPreview == null || comparisonPreview == null || nonWoodPreview == null)
        {
            throw new System.InvalidOperationException("KC053 的材质或预览 SpriteRenderer 引用未配置。");
        }

        EnsurePropertyBlocks();
        primaryPreview.sharedMaterial = goldenHighlightMaterial;
        comparisonPreview.sharedMaterial = goldenHighlightMaterial;
        nonWoodPreview.sharedMaterial = goldenHighlightMaterial;

        CreateCheckerboard();
        CreateRuntimeVolumeProfile();
        worldLabels = FindObjectsByType<TextMesh>(FindObjectsSortMode.None);
        ResetDefaults();
    }

    // SpriteRenderer may finish its own initialization after this component's Awake.
    // Re-applying in Start guarantees the per-object MaterialPropertyBlock remains
    // in place in the running lab, regardless of component Awake order.
    private void Start()
    {
        ApplyBloomState();
        ApplyPreviewProperties();
    }

    private void Update()
    {
        var showWorldLabels = Screen.width >= 800 && Screen.height >= 500;
        if (worldLabels == null)
        {
            return;
        }

        foreach (var label in worldLabels)
        {
            if (label != null)
            {
                label.GetComponent<Renderer>().enabled = showWorldLabels;
            }
        }
    }

    private void OnDestroy()
    {
        if (checkerSprite != null)
        {
            Destroy(checkerSprite);
        }

        if (checkerTexture != null)
        {
            Destroy(checkerTexture);
        }

        if (runtimeVolumeProfile != null)
        {
            Destroy(runtimeVolumeProfile);
        }
    }

    private void CreateRuntimeVolumeProfile()
    {
        if (previewVolume == null || sourceVolumeProfile == null)
        {
            return;
        }

        runtimeVolumeProfile = Instantiate(sourceVolumeProfile);
        previewVolume.sharedProfile = runtimeVolumeProfile;
        if (runtimeVolumeProfile.TryGet(out bloom))
        {
            bloom.active = bloomEnabled;
        }
    }

    private void CreateCheckerboard()
    {
        const int cellSize = 20;
        const int columns = 12;
        const int rows = 6;
        checkerTexture = new Texture2D(columns * cellSize, rows * cellSize, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp,
            name = "KC053_RuntimeCheckerboard"
        };

        var dark = new Color(0.10f, 0.13f, 0.19f, 1f);
        var light = new Color(0.19f, 0.24f, 0.33f, 1f);
        for (var y = 0; y < checkerTexture.height; y++)
        {
            for (var x = 0; x < checkerTexture.width; x++)
            {
                var index = (x / cellSize + y / cellSize) % 2;
                checkerTexture.SetPixel(x, y, index == 0 ? dark : light);
            }
        }

        checkerTexture.Apply();
        checkerSprite = Sprite.Create(
            checkerTexture,
            new Rect(0f, 0f, checkerTexture.width, checkerTexture.height),
            new Vector2(0.5f, 0.5f),
            20f);

        var checkerboard = new GameObject("Runtime Checkerboard Background");
        checkerboard.transform.SetParent(transform, false);
        checkerboard.transform.localPosition = new Vector3(0f, 0.65f, 0f);
        var renderer = checkerboard.AddComponent<SpriteRenderer>();
        renderer.sprite = checkerSprite;
        renderer.sortingOrder = -10;
    }

    private void OnGUI()
    {
        var compact = Screen.width < 800 || Screen.height < 500;
        DrawHeader();

        var panelTop = compact ? 34f : Screen.height - 326f;
        var panelHeight = compact ? Screen.height - panelTop - 8f : 312f;
        var panel = new Rect(8f, panelTop, Screen.width - 16f, panelHeight);
        GUI.Box(panel, GUIContent.none);
        GUILayout.BeginArea(new Rect(panel.x + 12f, panel.y + 10f, panel.width - 24f, panel.height - 20f));

        activePage = GUILayout.Toolbar(activePage, compact ? CompactPageNames : PageNames, GUILayout.Height(24f));
        GUILayout.Space(4f);
        pageScrollPosition = GUILayout.BeginScrollView(pageScrollPosition, GUILayout.ExpandHeight(true));
        switch (activePage)
        {
            case 0:
                DrawColorMappingPage();
                break;
            case 1:
                DrawDetailPage();
                break;
            case 2:
                DrawGlowAndAlphaPage();
                break;
            default:
                DrawSharedMaterialPage();
                break;
        }
        GUILayout.EndScrollView();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("恢复默认值", GUILayout.Width(compact ? 90f : 130f)))
        {
            ResetDefaults();
        }

        GUILayout.Label(GetChallengeStatus(), GUILayout.ExpandWidth(true));
        GUILayout.EndHorizontal();
        GUILayout.EndArea();
    }

    private void DrawHeader()
    {
        var compact = Screen.width < 800 || Screen.height < 500;
        GUI.Label(
            new Rect(12f, 8f, Screen.width - 24f, 24f),
            compact
                ? "KC053 · 金色高亮材质实验室（参数只覆盖单个对象）"
                : "KC053 · Golden Highlight Material Lab  —  调参并观察原图、共享材质与单对象覆盖的区别");
        if (compact)
        {
            return;
        }

        GUI.Label(
            new Rect(16f, 40f, Screen.width - 32f, 24f),
            "左：原图。中：当前参数。右：同一材质、但以 MaterialPropertyBlock 使用不同对象参数。棋盘背景用于观察透明度。");
    }

    private void DrawColorMappingPage()
    {
        DrawWrappedLabel("色彩映射：原图亮度决定在 Shadow Color 与 Highlight Color 之间取哪一个金色层次；Highlight Strength 决定与原图混合多少。");
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("暖金", GUILayout.Width(70f)))
        {
            highlightColor = new Color(1f, 0.66f, 0.08f, 1f);
            shadowColor = new Color(0.22f, 0.075f, 0.005f, 1f);
        }

        if (GUILayout.Button("白金", GUILayout.Width(70f)))
        {
            highlightColor = new Color(1f, 0.93f, 0.63f, 1f);
            shadowColor = new Color(0.22f, 0.16f, 0.06f, 1f);
        }

        if (GUILayout.Button("琥珀", GUILayout.Width(70f)))
        {
            highlightColor = new Color(1f, 0.36f, 0.03f, 1f);
            shadowColor = new Color(0.15f, 0.02f, 0.002f, 1f);
        }
        GUILayout.EndHorizontal();

        DrawColorControls("Highlight Color（亮部金色）", ref highlightColor);
        DrawColorControls("Shadow Color（暗部金棕）", ref shadowColor);
        if (DrawSlider("Highlight Strength（0=原图，1=完整金色化）", ref highlightStrength, 0f, 1f))
        {
            ApplyPreviewProperties();
        }
        else
        {
            ApplyPreviewProperties();
        }
    }

    private void DrawDetailPage()
    {
        DrawWrappedLabel("细节层次：这些参数不改变高亮的目标色相，而是改变木纹、钉子和阴影如何从原图亮度中显现。");
        var changed = false;
        changed |= DrawSlider("Brightness（整体亮度）", ref brightness, 0f, 3f);
        changed |= DrawSlider("Contrast（亮暗反差）", ref contrast, 0f, 2.5f);
        changed |= DrawSlider("Shadow Strength（保留原图阴影）", ref shadowStrength, 0f, 1f);
        changed |= DrawSlider("Saturation（金色鲜艳程度）", ref saturation, 0f, 2f);
        if (changed)
        {
            ApplyPreviewProperties();
        }
        DrawWrappedLabel("观察建议：提高 Contrast 会拉开亮暗；提高 Shadow Strength 会让原始纹理的暗部更明显；提高 Saturation 会令颜色更偏鲜艳橙黄。");
    }

    private void DrawGlowAndAlphaPage()
    {
        DrawWrappedLabel("Emission 是材质额外输出的 HDR 亮度；Bloom 是相机后处理，负责让高亮向外扩散。Alpha 用棋盘背景最容易观察。");
        DrawColorControls("Emission Color（发光颜色）", ref emissionColor);
        var changed = DrawSlider("Emission Strength（本体亮度与泛光强度）", ref emissionStrength, 0f, 3f);
        changed |= DrawSlider("Alpha Multiplier（整体透明度）", ref alphaMultiplier, 0f, 1f);
        var requestedBloom = GUILayout.Toggle(bloomEnabled, "启用 Bloom：只增强向外泛光，不改变基础金色化逻辑");
        if (requestedBloom != bloomEnabled)
        {
            bloomEnabled = requestedBloom;
            ApplyBloomState();
        }

        if (changed)
        {
            ApplyPreviewProperties();
        }
    }

    private void DrawSharedMaterialPage()
    {
        DrawWrappedLabel("中间与右侧木板引用同一个 GoldenHighlightSpriteLit.mat。它们没有运行时材质副本，差异只写入各自的 MaterialPropertyBlock。");
        GUILayout.Label($"当前主预览：Strength {highlightStrength:0.00}，Emission {emissionStrength:0.00}，Alpha {alphaMultiplier:0.00}");
        GUILayout.Label($"右侧对照：Strength {GetComparisonStrength():0.00}，Emission 0.00，Alpha 1.00（固定对照值）");
        GUILayout.Space(4f);
        DrawWrappedLabel("小练习：选择一个目标并调参。满足条件后会显示完成提示。它们用于理解参数，不会写入共享材质资产。");
        activeChallenge = GUILayout.Toolbar(activeChallenge, ChallengeNames, GUILayout.Height(26f));
        GUILayout.Label(GetChallengeInstruction());
        ApplyPreviewProperties();
    }

    private void DrawColorControls(string label, ref Color color)
    {
        GUILayout.BeginVertical(GUI.skin.box);
        GUILayout.BeginHorizontal();
        GUILayout.Label(label, GUILayout.Width(210f));
        var previousColor = GUI.color;
        GUI.color = color;
        GUILayout.Box(GUIContent.none, GUILayout.Width(36f), GUILayout.Height(18f));
        GUI.color = previousColor;
        GUILayout.EndHorizontal();

        var red = color.r;
        var green = color.g;
        var blue = color.b;
        var changed = false;
        if (Screen.width < 800 || Screen.height < 500)
        {
            changed |= DrawColorChannel("R", ref red);
            changed |= DrawColorChannel("G", ref green);
            changed |= DrawColorChannel("B", ref blue);
        }
        else
        {
            GUILayout.BeginHorizontal();
            changed |= DrawColorChannel("R", ref red);
            changed |= DrawColorChannel("G", ref green);
            changed |= DrawColorChannel("B", ref blue);
            GUILayout.EndHorizontal();
        }
        GUILayout.EndVertical();

        if (changed)
        {
            color = new Color(red, green, blue, 1f);
            ApplyPreviewProperties();
        }
    }

    private static void DrawWrappedLabel(string text)
    {
        var style = new GUIStyle(GUI.skin.label) { wordWrap = true };
        GUILayout.Label(text, style);
    }

    private static bool DrawColorChannel(string label, ref float value)
    {
        GUILayout.BeginHorizontal();
        GUILayout.Label($"{label} {value:0.00}", GUILayout.Width(58f));
        var next = GUILayout.HorizontalSlider(value, 0f, 1f, GUILayout.ExpandWidth(true));
        GUILayout.EndHorizontal();
        if (Mathf.Approximately(value, next))
        {
            return false;
        }

        value = next;
        return true;
    }

    private static bool DrawSlider(string label, ref float value, float min, float max)
    {
        if (Screen.width < 800 || Screen.height < 500)
        {
            GUILayout.Label($"{label}: {value:0.00}");
            var compactNext = GUILayout.HorizontalSlider(value, min, max, GUILayout.ExpandWidth(true));
            if (Mathf.Approximately(value, compactNext))
            {
                return false;
            }

            value = compactNext;
            return true;
        }

        GUILayout.BeginHorizontal();
        GUILayout.Label($"{label}: {value:0.00}", GUILayout.Width(300f));
        var next = GUILayout.HorizontalSlider(value, min, max, GUILayout.Width(250f));
        GUILayout.EndHorizontal();
        if (Mathf.Approximately(value, next))
        {
            return false;
        }

        value = next;
        return true;
    }

    private void ResetDefaults()
    {
        highlightColor = new Color(1f, 0.66f, 0.08f, 1f);
        shadowColor = new Color(0.22f, 0.075f, 0.005f, 1f);
        emissionColor = new Color(1f, 0.48f, 0.03f, 1f);
        highlightStrength = 1f;
        brightness = 1.25f;
        contrast = 1.2f;
        shadowStrength = 0.75f;
        saturation = 1.15f;
        emissionStrength = 0.5f;
        alphaMultiplier = 1f;
        bloomEnabled = true;
        ApplyBloomState();
        ApplyPreviewProperties();
    }

    private void ApplyPreviewProperties()
    {
        EnsurePropertyBlocks();
        ApplyProperties(primaryPreview, primaryProperties, highlightStrength, emissionStrength, alphaMultiplier);
        ApplyProperties(comparisonPreview, comparisonProperties, GetComparisonStrength(), 0f, 1f);
        ApplyProperties(nonWoodPreview, nonWoodProperties, Mathf.Clamp01(highlightStrength * 0.85f), emissionStrength * 0.7f, alphaMultiplier);
    }

    private void EnsurePropertyBlocks()
    {
        primaryProperties ??= new MaterialPropertyBlock();
        comparisonProperties ??= new MaterialPropertyBlock();
        nonWoodProperties ??= new MaterialPropertyBlock();
    }

    private void ApplyProperties(SpriteRenderer renderer, MaterialPropertyBlock block, float strength, float emission, float alpha)
    {
        if (renderer == null)
        {
            return;
        }

        block.Clear();
        block.SetColor(HighlightColorId, highlightColor);
        block.SetColor(ShadowColorId, shadowColor);
        block.SetFloat(HighlightStrengthId, strength);
        block.SetFloat(BrightnessId, brightness);
        block.SetFloat(ContrastId, contrast);
        block.SetFloat(ShadowStrengthId, shadowStrength);
        block.SetFloat(SaturationId, saturation);
        block.SetColor(EmissionColorId, emissionColor);
        block.SetFloat(EmissionStrengthId, emission);
        block.SetFloat(AlphaMultiplierId, alpha);
        renderer.SetPropertyBlock(block);
    }

    private float GetComparisonStrength()
    {
        return Mathf.Clamp01(highlightStrength * 0.45f + 0.15f);
    }

    private void ApplyBloomState()
    {
        if (bloom != null)
        {
            bloom.active = bloomEnabled;
        }
    }

    private string GetChallengeInstruction()
    {
        return activeChallenge switch
        {
            0 => "目标：将 Highlight Strength 调到 0.08 以下，观察金色化逐步让位给原图。",
            1 => "目标：Contrast ≥ 1.35、Shadow Strength ≥ 0.75、Saturation ≥ 1.10，得到有明暗层次的金属金。",
            _ => "目标：开启 Bloom，并将 Emission Strength 调到 1.00 以上，观察本体亮度与向外泛光的区别。"
        };
    }

    private string GetChallengeStatus()
    {
        var completed = activeChallenge switch
        {
            0 => highlightStrength <= 0.08f,
            1 => contrast >= 1.35f && shadowStrength >= 0.75f && saturation >= 1.10f,
            _ => bloomEnabled && emissionStrength >= 1f
        };

        return completed ? "✓ 当前小练习完成：观察预览并切换到其他页继续探索。" : "小练习未完成：按当前页说明调整参数。";
    }
}
