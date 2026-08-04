using UnityEngine;

[CreateAssetMenu(menuName = "Braid Replica/Level Flow/Transition Settings", fileName = "LevelTransitionSettings")]
public sealed class LevelTransitionSettings : ScriptableObject
{
    public const string ResourcePath = "LevelFlow/LevelTransitionSettings";

    [SerializeField, Min(0f)] private float fadeOutDuration = 0.25f;
    [SerializeField, Min(0f)] private float fadeInDuration = 0.25f;
    [SerializeField, Min(0.1f)] private float bootstrapReadyTimeout = 5f;
    [SerializeField] private Color fadeColor = Color.black;
    [Header("Level Title Presentation")]
    [SerializeField, Min(0f)] private float levelTitleBackgroundFadeDuration = 0.75f;
    [SerializeField, Min(0f)] private float levelTitleContentFadeDelay = 0.4f;
    [SerializeField, Min(0f)] private float levelTitleContentFadeDuration = 0.5f;
    [SerializeField] private AnimationCurve levelTitleBackgroundAlphaByMaskAlpha = new AnimationCurve(
        new Keyframe(0f, 0f),
        new Keyframe(0.5f, 0.3f),
        new Keyframe(1f, 1f));
    [Header("Level Title Outline")]
    [SerializeField] private Color levelTitleOutlineColor = new(0f, 0f, 0f, 0.9f);
    [SerializeField, Min(0f)] private float levelTitleOutlineWidth = 1.2f;

    public float FadeOutDuration => fadeOutDuration;
    public float FadeInDuration => fadeInDuration;
    public float BootstrapReadyTimeout => bootstrapReadyTimeout;
    public Color FadeColor => fadeColor;
    public float LevelTitleBackgroundFadeDuration => levelTitleBackgroundFadeDuration;
    public float LevelTitleContentFadeDelay => levelTitleContentFadeDelay;
    public float LevelTitleContentFadeDuration => levelTitleContentFadeDuration;
    public AnimationCurve LevelTitleBackgroundAlphaByMaskAlpha => levelTitleBackgroundAlphaByMaskAlpha;
    public Color LevelTitleOutlineColor => levelTitleOutlineColor;
    public float LevelTitleOutlineWidth => levelTitleOutlineWidth;

    public static LevelTransitionSettings LoadDefault()
    {
        return Resources.Load<LevelTransitionSettings>(ResourcePath);
    }

    private void OnValidate()
    {
        fadeOutDuration = Mathf.Max(0f, fadeOutDuration);
        fadeInDuration = Mathf.Max(0f, fadeInDuration);
        bootstrapReadyTimeout = Mathf.Max(0.1f, bootstrapReadyTimeout);
        levelTitleBackgroundFadeDuration = Mathf.Max(0f, levelTitleBackgroundFadeDuration);
        levelTitleContentFadeDelay = Mathf.Max(0f, levelTitleContentFadeDelay);
        levelTitleContentFadeDuration = Mathf.Max(0f, levelTitleContentFadeDuration);
        levelTitleOutlineWidth = Mathf.Max(0f, levelTitleOutlineWidth);
        levelTitleBackgroundAlphaByMaskAlpha ??= new AnimationCurve(
            new Keyframe(0f, 0f),
            new Keyframe(0.5f, 0.3f),
            new Keyframe(1f, 1f));
    }
}
