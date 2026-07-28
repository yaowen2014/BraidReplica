using UnityEngine;

[CreateAssetMenu(menuName = "Braid Replica/Level Flow/Transition Settings", fileName = "LevelTransitionSettings")]
public sealed class LevelTransitionSettings : ScriptableObject
{
    public const string ResourcePath = "LevelFlow/LevelTransitionSettings";

    [SerializeField, Min(0f)] private float fadeOutDuration = 0.25f;
    [SerializeField, Min(0f)] private float fadeInDuration = 0.25f;
    [SerializeField, Min(0.1f)] private float bootstrapReadyTimeout = 5f;
    [SerializeField] private Color fadeColor = Color.black;

    public float FadeOutDuration => fadeOutDuration;
    public float FadeInDuration => fadeInDuration;
    public float BootstrapReadyTimeout => bootstrapReadyTimeout;
    public Color FadeColor => fadeColor;

    public static LevelTransitionSettings LoadDefault()
    {
        return Resources.Load<LevelTransitionSettings>(ResourcePath);
    }

    private void OnValidate()
    {
        fadeOutDuration = Mathf.Max(0f, fadeOutDuration);
        fadeInDuration = Mathf.Max(0f, fadeInDuration);
        bootstrapReadyTimeout = Mathf.Max(0.1f, bootstrapReadyTimeout);
    }
}
