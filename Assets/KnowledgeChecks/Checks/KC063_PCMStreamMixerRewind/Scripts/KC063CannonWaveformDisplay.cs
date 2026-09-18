using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class KC063CannonWaveformDisplay : MonoBehaviour
{
    private const int Width = 560;
    private const int Height = 112;
    private const int DisplayFrames = 24000;

    [SerializeField] private PcmMixerAudioExperiment experiment;
    [SerializeField] private PcmStreamMixerRewindController mixer;
    [SerializeField] private RawImage sourceImage;
    [SerializeField] private RawImage actualImage;
    [SerializeField] private Text statusText;

    private readonly float[] sourceFrames = new float[Width];
    private readonly float[] actualFrames = new float[DisplayFrames * 2];
    private Color32[] sourcePixels;
    private Color32[] actualPixels;
    private Texture2D sourceTexture;
    private Texture2D actualTexture;
    private int frameCountdown;

    public void Configure(PcmMixerAudioExperiment experimentSource, PcmStreamMixerRewindController mixerSource, RawImage sourceTarget, RawImage actualTarget, Text statusTarget)
    {
        experiment = experimentSource;
        mixer = mixerSource;
        sourceImage = sourceTarget;
        actualImage = actualTarget;
        statusText = statusTarget;
    }

    /// <summary>Lets an existing KC063 scene gain the diagnostic panel without requiring a manual scene migration.</summary>
    public static void EnsureRuntimeDisplay(PcmMixerAudioExperiment experiment, PcmStreamMixerRewindController mixer)
    {
        if (FindFirstObjectByType<KC063CannonWaveformDisplay>() != null || experiment == null || mixer == null) return;
        var canvas = FindFirstObjectByType<Canvas>();
        if (canvas == null) return;
        var source = CreateImage(canvas.transform, "CannonSourceWaveform", new Vector2(28f, -432f));
        var actual = CreateImage(canvas.transform, "CannonActualWaveform", new Vector2(628f, -432f));
        var status = CreateText(canvas.transform, "CannonWaveformStatus", new Vector2(28f, -560f), new Vector2(1160f, 28f), 17);
        var display = canvas.gameObject.AddComponent<KC063CannonWaveformDisplay>();
        display.Configure(experiment, mixer, source, actual, status);
    }

    private void OnEnable() => EnsureTextures();

    private void OnDestroy()
    {
        if (sourceTexture != null) Destroy(sourceTexture);
        if (actualTexture != null) Destroy(actualTexture);
    }

    private void Update()
    {
        if (--frameCountdown > 0) return;
        frameCountdown = 2;
        EnsureTextures();
        if (sourceTexture == null || actualTexture == null) return;

        var sourceCount = experiment == null ? 0 : experiment.CopyCannonWaveform(sourceFrames);
        DrawWaveform(sourcePixels, sourceFrames, sourceCount);
        sourceTexture.SetPixels32(sourcePixels);
        sourceTexture.Apply(false, false);

        var actualCount = mixer == null ? 0 : mixer.CopyDiagnosticSourceHistory(actualFrames);
        DrawStereoWaveform(actualPixels, actualFrames, actualCount);
        actualTexture.SetPixels32(actualPixels);
        actualTexture.Apply(false, false);

        if (statusText != null)
        {
            var seconds = mixer == null || mixer.SampleRate <= 0 ? 0d : actualFrames.Length / 2d / mixer.SampleRate;
            statusText.text = $"Source: cannon_fire_bullet1.wav ({(experiment?.CannonFrameCount ?? 0) / (double)Mathf.Max(1, mixer?.SampleRate ?? 1):F3}s)    " +
                              $"Actual: cannon-only mixer output, latest {seconds:F2}s, {actualCount} captured frames";
        }
    }

    private void EnsureTextures()
    {
        if (sourceTexture != null) return;
        sourcePixels = new Color32[Width * Height];
        actualPixels = new Color32[Width * Height];
        sourceTexture = CreateTexture();
        actualTexture = CreateTexture();
        if (sourceImage != null) sourceImage.texture = sourceTexture;
        if (actualImage != null) actualImage.texture = actualTexture;
    }

    private static Texture2D CreateTexture()
    {
        var texture = new Texture2D(Width, Height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        return texture;
    }

    private static RawImage CreateImage(Transform parent, string name, Vector2 position)
    {
        var gameObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
        gameObject.transform.SetParent(parent, false);
        var rect = gameObject.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = position;
        rect.sizeDelta = new Vector2(Width, Height);
        return gameObject.GetComponent<RawImage>();
    }

    private static Text CreateText(Transform parent, string name, Vector2 position, Vector2 size, int fontSize)
    {
        var gameObject = new GameObject(name, typeof(RectTransform), typeof(Text));
        gameObject.transform.SetParent(parent, false);
        var rect = gameObject.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        var text = gameObject.GetComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = fontSize;
        text.alignment = TextAnchor.UpperLeft;
        text.color = new Color(0.75f, 0.85f, 0.92f, 1f);
        return text;
    }

    private static void DrawWaveform(Color32[] pixels, float[] samples, int sampleCount)
    {
        FillBackground(pixels);
        if (sampleCount <= 0) return;
        for (var x = 0; x < Width; x++)
        {
            var first = x * sampleCount / Width;
            var end = Mathf.Max(first + 1, (x + 1) * sampleCount / Width);
            var min = 1f;
            var max = -1f;
            for (var index = first; index < end && index < sampleCount; index++)
            {
                min = Mathf.Min(min, samples[index]);
                max = Mathf.Max(max, samples[index]);
            }
            DrawColumn(pixels, x, min, max, new Color32(90, 222, 255, 255));
        }
    }

    private static void DrawStereoWaveform(Color32[] pixels, float[] samples, int sampleCount)
    {
        FillBackground(pixels);
        if (sampleCount <= 0) return;
        var frames = samples.Length / 2;
        var firstFrame = Mathf.Max(0, frames - sampleCount);
        for (var x = 0; x < Width; x++)
        {
            var first = firstFrame + x * sampleCount / Width;
            var end = Mathf.Max(first + 1, firstFrame + (x + 1) * sampleCount / Width);
            var min = 1f;
            var max = -1f;
            for (var frame = first; frame < end && frame < frames; frame++)
            {
                var mono = (samples[frame * 2] + samples[frame * 2 + 1]) * 0.5f;
                min = Mathf.Min(min, mono);
                max = Mathf.Max(max, mono);
            }
            DrawColumn(pixels, x, min, max, new Color32(255, 190, 86, 255));
        }
    }

    private static void FillBackground(Color32[] pixels)
    {
        var background = new Color32(12, 22, 34, 235);
        var centre = Height / 2;
        for (var index = 0; index < pixels.Length; index++) pixels[index] = background;
        for (var x = 0; x < Width; x++) pixels[centre * Width + x] = new Color32(68, 88, 104, 255);
    }

    private static void DrawColumn(Color32[] pixels, int x, float min, float max, Color32 color)
    {
        var centre = Height / 2;
        var first = Mathf.Clamp(Mathf.RoundToInt(centre + min * (centre - 4)), 0, Height - 1);
        var last = Mathf.Clamp(Mathf.RoundToInt(centre + max * (centre - 4)), 0, Height - 1);
        for (var y = Mathf.Min(first, last); y <= Mathf.Max(first, last); y++) pixels[y * Width + x] = color;
    }
}
