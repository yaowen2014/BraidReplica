using System.Text;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Build-usable frame-rate / frame-time readout (Issue #229, first deliverable).
///
/// The editor can lean on the profiler, but a built player could not answer "is this stuttering?":
/// the existing debug displays are compiled out of release builds and none of them shows frame
/// timing. This display therefore exists in every build and reports, for the sliding window:
/// rolling frame rate, average and worst frame time, the configured physics step
/// (<see cref="Time.fixedDeltaTime"/>) next to the <em>measured</em> physics step rate, and the
/// settings that decide both (timeScale, maximumDeltaTime, quality level, vSync, target frame rate).
///
/// Visibility stays owned by <see cref="RuntimeDebugDisplayToggle"/> so the project keeps a single
/// shortcut instead of one per display.
/// </summary>
[DisallowMultipleComponent]
public sealed class RuntimePerformanceDisplay : MonoBehaviour
{
    private const string OverlayObjectName = "RuntimePerformanceOverlay";
    private const float DefaultSampleWindowSeconds = 1f;
    private const float DefaultRefreshIntervalSeconds = 0.25f;
    private const int OverlaySortingOrder = short.MaxValue - 1;
    private const int PanelWidth = 620;
    private const int PanelHeight = 104;

    [SerializeField, Min(0.1f)] private float sampleWindowSeconds = DefaultSampleWindowSeconds;
    [SerializeField, Min(0.05f)] private float refreshIntervalSeconds = DefaultRefreshIntervalSeconds;

    private static RuntimePerformanceDisplay instance;

    private readonly StringBuilder builder = new(256);
    private FrameRateStats frameStats;
    private GameObject overlayRoot;
    private Text displayText;
    private float refreshElapsedSeconds;
    private int physicsStepsSinceMeasurement;
    private float physicsMeasurementElapsedSeconds;
    private float measuredPhysicsStepsPerSecond;
    private bool hasPhysicsMeasurement;
    private bool isVisible;

    /// <summary>The auto-created instance, or null before the first scene finishes loading.</summary>
    public static RuntimePerformanceDisplay Instance => instance;

    /// <summary>Current overlay text; empty while the display has never been shown.</summary>
    public string CurrentText => displayText != null ? displayText.text : string.Empty;

    public bool IsVisible => isVisible;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void CreateInstance()
    {
        if (instance != null)
        {
            return;
        }

        var displayObject = new GameObject(nameof(RuntimePerformanceDisplay));
        DontDestroyOnLoad(displayObject);
        displayObject.AddComponent<RuntimePerformanceDisplay>();
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        DontDestroyOnLoad(gameObject);
        frameStats = new FrameRateStats(sampleWindowSeconds);

        // The overlay is created on first show so a hidden readout costs nothing but one component.
        ApplyVisibility(RuntimeDebugDisplayToggle.IsVisible);
    }

    private void OnEnable()
    {
        RuntimeDebugDisplayToggle.VisibilityChanged += ApplyVisibility;
    }

    private void OnDisable()
    {
        RuntimeDebugDisplayToggle.VisibilityChanged -= ApplyVisibility;
    }

    private void Update()
    {
        if (!isVisible)
        {
            return;
        }

        // Unscaled so the readout keeps ticking while the game is paused (timeScale 0) or rewinding.
        var unscaledDelta = Time.unscaledDeltaTime;
        frameStats.Sample(unscaledDelta);

        // The physics rate is measured over the full sample window, not over the shorter refresh
        // interval: at 50 Hz a 0.25 s window catches either 12 or 13 steps, which would display as a
        // misleading 48-52 Hz wobble instead of the real rate.
        physicsMeasurementElapsedSeconds += unscaledDelta;
        if (physicsMeasurementElapsedSeconds >= sampleWindowSeconds)
        {
            measuredPhysicsStepsPerSecond = physicsStepsSinceMeasurement / physicsMeasurementElapsedSeconds;
            physicsStepsSinceMeasurement = 0;
            physicsMeasurementElapsedSeconds = 0f;
            hasPhysicsMeasurement = true;
        }

        refreshElapsedSeconds += unscaledDelta;
        if (refreshElapsedSeconds < refreshIntervalSeconds)
        {
            return;
        }

        RefreshText();
        refreshElapsedSeconds = 0f;
    }

    private void FixedUpdate()
    {
        if (!isVisible)
        {
            return;
        }

        // Counted rather than derived, so a frame rate that starves the physics loop shows up here.
        physicsStepsSinceMeasurement++;
    }

    private void ApplyVisibility(bool visible)
    {
        isVisible = visible;
        if (visible)
        {
            EnsureOverlay();
            frameStats?.Clear();
            physicsStepsSinceMeasurement = 0;
            physicsMeasurementElapsedSeconds = 0f;
            measuredPhysicsStepsPerSecond = 0f;
            hasPhysicsMeasurement = false;
            refreshElapsedSeconds = 0f;
        }

        if (overlayRoot != null && overlayRoot.activeSelf != visible)
        {
            overlayRoot.SetActive(visible);
        }
    }

    private void RefreshText()
    {
        var fixedDeltaMilliseconds = Time.fixedDeltaTime * 1000f;
        var configuredPhysicsRate = Time.fixedDeltaTime > Mathf.Epsilon ? 1f / Time.fixedDeltaTime : 0f;
        var qualityLevel = QualitySettings.GetQualityLevel();
        var qualityNames = QualitySettings.names;
        var qualityName = qualityNames != null && qualityLevel >= 0 && qualityLevel < qualityNames.Length
            ? qualityNames[qualityLevel]
            : "?";

        builder.Clear();
        builder.Append("FPS ").Append(frameStats.AverageFramesPerSecond.ToString("F1"))
            .Append("   帧 ").Append(frameStats.AverageFrameMilliseconds.ToString("F1")).Append(" ms")
            .Append("   最差 ").Append(frameStats.WorstFrameMilliseconds.ToString("F1")).Append(" ms")
            .Append(" / ").Append(sampleWindowSeconds.ToString("F1")).Append(" s\n");
        builder.Append("物理 固定步 ").Append(fixedDeltaMilliseconds.ToString("F1")).Append(" ms (")
            .Append(configuredPhysicsRate.ToString("F0")).Append(" Hz)   实测 ");

        // Hold the readout blank until a whole window has been measured: a partial window at 50 Hz
        // catches 12 or 13 steps and would otherwise read as a misleading 48-52 Hz.
        builder.Append(hasPhysicsMeasurement ? measuredPhysicsStepsPerSecond.ToString("F1") : "--");
        builder.Append(" 步/秒\n");
        builder.Append("时间 scale ").Append(Time.timeScale.ToString("F2"))
            .Append("   maxDt ").Append((Time.maximumDeltaTime * 1000f).ToString("F0")).Append(" ms\n");
        builder.Append("质量 ").Append(qualityName).Append(" (").Append(qualityLevel).Append(")")
            .Append("   vSync ").Append(QualitySettings.vSyncCount)
            .Append("   target ").Append(Application.targetFrameRate);

        displayText.text = builder.ToString();
    }

    private void EnsureOverlay()
    {
        if (overlayRoot != null)
        {
            return;
        }

        var canvasObject = new GameObject(OverlayObjectName, typeof(Canvas), typeof(CanvasScaler));
        canvasObject.transform.SetParent(transform, false);
        var canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.overrideSorting = true;
        canvas.sortingOrder = OverlaySortingOrder;

        var scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        var panelObject = new GameObject("Panel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        panelObject.transform.SetParent(canvasObject.transform, false);
        var panelRect = (RectTransform)panelObject.transform;
        panelRect.anchorMin = new Vector2(0f, 1f);
        panelRect.anchorMax = new Vector2(0f, 1f);
        panelRect.pivot = new Vector2(0f, 1f);
        panelRect.anchoredPosition = new Vector2(12f, -12f);
        panelRect.sizeDelta = new Vector2(PanelWidth, PanelHeight);
        var panelImage = panelObject.GetComponent<Image>();
        panelImage.color = new Color(0f, 0f, 0f, 0.55f);
        // Never intercept clicks: the readout must not change gameplay input in a build.
        panelImage.raycastTarget = false;

        var textObject = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        textObject.transform.SetParent(panelObject.transform, false);
        var textRect = (RectTransform)textObject.transform;
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(8f, 6f);
        textRect.offsetMax = new Vector2(-8f, -6f);
        displayText = textObject.GetComponent<Text>();
        displayText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        displayText.fontSize = 18;
        displayText.color = Color.white;
        displayText.alignment = TextAnchor.UpperLeft;
        displayText.horizontalOverflow = HorizontalWrapMode.Overflow;
        displayText.verticalOverflow = VerticalWrapMode.Overflow;
        displayText.raycastTarget = false;
        displayText.text = string.Empty;

        overlayRoot = canvasObject;
        overlayRoot.SetActive(false);
    }
}
