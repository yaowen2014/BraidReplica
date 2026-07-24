using UnityEngine;

public sealed class KC044UVMappingLabController : MonoBehaviour
{
    private static readonly string[] TransformNames =
    {
        "Original", "Offset", "Scale / Tiling", "Flip", "Rotation",
        "Shear", "Polar", "Twirl", "Spherize", "Radial Shear", "Noise"
    };

    [SerializeField] private Renderer originalPanel;
    [SerializeField] private Renderer transformedPanel;
    [SerializeField] private Renderer uvColorPanel;
    [SerializeField] private Renderer displacementPanel;
    [SerializeField] private int transformIndex = 1;
    [SerializeField] private int wrapMode = 1;
    [SerializeField] private Vector2 center = new Vector2(0.5f, 0.5f);
    [SerializeField] private Vector2 offset = new Vector2(0.25f, 0f);
    [SerializeField] private Vector2 scale = new Vector2(1.5f, 1.5f);
    [SerializeField] private float strength = 0.5f;
    [SerializeField] private float rotationDegrees = 45f;
    [SerializeField] private float radius = 0.75f;
    [SerializeField] private float timeScale = 0.35f;
    [SerializeField] private bool animate;
    [SerializeField] private bool showControls;

    [System.NonSerialized] private MaterialPropertyBlock propertyBlock;

    private void Awake()
    {
        EnsurePropertyBlock();
    }

    private void OnEnable()
    {
        EnsurePropertyBlock();
    }

    private void Update()
    {
        if (animate)
        {
            strength = Mathf.Sin(Time.time * timeScale);
        }

        ApplyPanel(originalPanel, 0, 0);
        ApplyPanel(transformedPanel, transformIndex, 0);
        ApplyPanel(uvColorPanel, transformIndex, 1);
        ApplyPanel(displacementPanel, transformIndex, 2);
    }

    private void ApplyPanel(Renderer panel, int mode, int displayMode)
    {
        if (panel == null)
        {
            return;
        }

        EnsurePropertyBlock();
        propertyBlock.Clear();
        propertyBlock.SetFloat("_TransformMode", mode);
        propertyBlock.SetFloat("_DisplayMode", displayMode);
        propertyBlock.SetFloat("_WrapMode", wrapMode);
        propertyBlock.SetVector("_Center", center);
        propertyBlock.SetVector("_Offset", offset);
        propertyBlock.SetVector("_Scale", scale);
        propertyBlock.SetFloat("_Strength", strength);
        propertyBlock.SetFloat("_Rotation", rotationDegrees);
        propertyBlock.SetFloat("_Radius", radius);
        propertyBlock.SetFloat("_TimeScale", animate ? timeScale : 0f);
        panel.SetPropertyBlock(propertyBlock);
    }

    private void EnsurePropertyBlock()
    {
        if (propertyBlock == null)
        {
            propertyBlock = new MaterialPropertyBlock();
        }
    }

    private void OnGUI()
    {
        var panelHeight = showControls ? 230f : 130f;
        var area = new Rect(12f, Screen.height - panelHeight - 12f, Screen.width - 24f, panelHeight);
        GUI.Box(area, GUIContent.none);
        GUILayout.BeginArea(new Rect(area.x + 12f, area.y + 8f, area.width - 24f, area.height - 16f));
        GUILayout.Label("UV Mapping Lab — the image is sampled at f(UV), so UV scale 2 means the pattern repeats twice.", GUI.skin.label, GUILayout.Height(18));
        transformIndex = GUILayout.SelectionGrid(transformIndex, TransformNames, 6, GUILayout.Height(36));

        if (showControls)
        {
            GUILayout.BeginHorizontal();
            DrawSlider("Center U", ref center.x, 0f, 1f);
            DrawSlider("Center V", ref center.y, 0f, 1f);
            DrawSlider("Strength", ref strength, -1.5f, 1.5f);
            DrawSlider("Rotation", ref rotationDegrees, -180f, 180f);
            DrawSlider("Radius", ref radius, 0.05f, 1.5f);
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            DrawSlider("Offset U", ref offset.x, -1f, 1f);
            DrawSlider("Offset V", ref offset.y, -1f, 1f);
            DrawSlider("Scale U", ref scale.x, -2f, 3f);
            DrawSlider("Scale V", ref scale.y, -2f, 3f);
            DrawSlider("Speed (Strength/Time)", ref timeScale, 0f, 2f);
            GUILayout.EndHorizontal();
        }

        GUILayout.BeginHorizontal();
        if (GUILayout.Button(showControls ? "Hide parameters" : "Show parameters", GUILayout.Width(115))) showControls = !showControls;
        GUILayout.Label("Wrap", GUILayout.Width(36));
        wrapMode = GUILayout.Toolbar(wrapMode, new[] { "Clamp", "Repeat", "Mirror" }, GUILayout.Width(185));
        animate = GUILayout.Toggle(animate, "Animate strength (uses speed)", GUILayout.Width(175));
        if (GUILayout.Button("-1", GUILayout.Width(42))) strength = -1f;
        if (GUILayout.Button("0", GUILayout.Width(42))) strength = 0f;
        if (GUILayout.Button("+1", GUILayout.Width(42))) strength = 1f;
        if (GUILayout.Button("Reset", GUILayout.Width(60))) ResetCurrentTransform();
        GUILayout.EndHorizontal();

        GUILayout.Label(CurrentFormula(), GUILayout.Height(18));
        GUILayout.EndArea();

        DrawPanelHeading(new Rect(25f, 22f, 230f, 20f), "A  Original texture: Sample(UV)");
        DrawPanelHeading(new Rect(Screen.width * 0.5f + 12f, 22f, 290f, 20f), "B  Transformed texture: Sample(f(UV))");
        DrawPanelHeading(new Rect(25f, Screen.height * 0.37f, 350f, 20f), "C  Sample UV color: (Wrap(f(U)), Wrap(f(V)), 0)");
        DrawPanelHeading(new Rect(Screen.width * 0.5f + 12f, Screen.height * 0.37f, 290f, 20f), "D  Displacement: (f(UV) - UV) / 2 + 0.5");
    }

    private static void DrawPanelHeading(Rect rect, string text)
    {
        var previous = GUI.color;
        GUI.color = new Color(1f, 1f, 1f, 0.92f);
        GUI.Label(rect, text);
        GUI.color = previous;
    }

    private static void DrawSlider(string label, ref float value, float min, float max)
    {
        GUILayout.BeginVertical(GUILayout.Width(145));
        GUILayout.Label($"{label}: {value:0.00}");
        value = GUILayout.HorizontalSlider(value, min, max, GUILayout.Width(135));
        GUILayout.EndVertical();
    }

    private void ResetCurrentTransform()
    {
        center = new Vector2(0.5f, 0.5f);
        offset = transformIndex == 1 ? new Vector2(0.25f, 0f) : Vector2.zero;
        scale = transformIndex == 2 ? new Vector2(1.5f, 1.5f) : Vector2.one;
        strength = transformIndex switch
        {
            5 => 0.7f,
            7 => 0.7f,
            8 => 0.5f,
            9 => 0.5f,
            10 => 0.8f,
            _ => 0f
        };
        rotationDegrees = transformIndex == 4 ? 45f : 0f;
        radius = 0.75f;
        animate = false;
    }

    private string CurrentFormula()
    {
        return transformIndex switch
        {
            1 => "Formula: f(UV) = UV + Offset (+ time on U when animation is enabled).",
            2 => "Formula: f(UV) = (UV - Center) × Scale + Center.  Negative scale is a flip.",
            3 => "Formula: f(UV) = (1 - U, V).  This is horizontal flip around U = 0.5.",
            4 => "Formula: f(UV) = Center + R(angle) × (UV - Center).",
            5 => "Formula: f(UV) = (U + Strength × (V - CenterV), V).",
            6 => "Formula: f(UV) = (atan2(p.y,p.x) / 2π + 0.5, |p| × 2), where p = UV - Center.",
            7 => "Formula: rotate p by Strength × π × (1 - |p| / Radius)² inside Radius.",
            8 => "Formula: f(UV) = Center + p × (1 + Strength × 2 × |p|²).",
            9 => "Formula: f(UV) = Center + p + perpendicular(p) × Strength × 2.5 × |p|.",
            10 => "Formula: f(UV) = UV + (noise(UV,t) - 0.5) × Strength × 0.35.",
            _ => "Formula: f(UV) = UV.  This is the no-transform reference state."
        };
    }

    private string CurrentObservation()
    {
        return transformIndex switch
        {
            2 => "Observe: Larger UV values make the texture pattern appear smaller and repeat more often (with Repeat).",
            4 => "Observe: the Center point is fixed; the visual texture rotation appears opposite to the sampling-coordinate rotation.",
            6 => "Observe: C shows angle in red and radius in green. The center becomes a polar-coordinate seam.",
            7 => "Observe: unlike Rotation, Twirl uses a different angle at each radius; the center remains fixed.",
            8 => "Observe: ray directions stay the same while point spacing changes along each ray.",
            9 => "Observe: examine C and D near the edges for non-linear sideways displacement and possible folding.",
            10 => "Observe: noise is used as a coordinate displacement, not as a final color. Increase speed to see the motion.",
            _ => "Compare B, C and D: B is the final sampled pattern; C/D expose the coordinate change that caused it."
        };
    }
}
