using UnityEngine;

/// <summary>
/// Tuning for <see cref="CameraLetterboxService"/>. Lives in Resources so the fixed design-aspect frame
/// can be re-tuned (or switched off) without touching code — see Issue #235.
/// </summary>
[CreateAssetMenu(menuName = "Braid Replica/Display/Letterbox Settings", fileName = "CameraLetterboxSettings")]
public sealed class CameraLetterboxSettings : ScriptableObject
{
    public const string ResourcePath = "Display/CameraLetterboxSettings";

    [SerializeField] private bool letterboxEnabled = true;
    [SerializeField, Min(0.1f)] private float designAspect = 16f / 9f;
    [SerializeField] private Color barColor = Color.black;

    /// <summary>False makes the game render to the whole screen again, exactly like before the frame existed.</summary>
    public bool LetterboxEnabled => letterboxEnabled;

    /// <summary>The aspect the game content is authored for; 16:9 matches the entry screens and level layouts.</summary>
    public float DesignAspect => designAspect;

    /// <summary>Color of the bars outside the frame.</summary>
    public Color BarColor => barColor;

    public static CameraLetterboxSettings LoadDefault()
    {
        return Resources.Load<CameraLetterboxSettings>(ResourcePath);
    }

    private void OnValidate()
    {
        designAspect = Mathf.Max(0.1f, designAspect);
    }
}
