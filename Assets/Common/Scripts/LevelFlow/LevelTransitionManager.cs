using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[DefaultExecutionOrder(-1000)]
[DisallowMultipleComponent]
public sealed class LevelTransitionManager : MonoBehaviour
{
    private const string ManagerObjectName = "LevelTransitionManager";
    private const float FallbackFadeDuration = 0.25f;
    private const float FallbackBootstrapReadyTimeout = 5f;

    private static LevelTransitionManager instance;

    private CanvasGroup fadeCanvasGroup;
    private Image fadeImage;
    private bool isTransitioning;
    private bool targetBootstrapReady;
    private string expectedTargetScenePath = string.Empty;

    public static bool IsTransitioning => instance != null && instance.isTransitioning;

    public static bool TryBeginDoorTransition(
        string sourceLevel,
        string sourceDoorId,
        string sourceDoorName,
        string targetLevel,
        string targetDoorId)
    {
        var manager = GetOrCreate();
        return manager.TryBeginDoorTransitionInternal(
            sourceLevel,
            sourceDoorId,
            sourceDoorName,
            targetLevel,
            targetDoorId);
    }

    public static void NotifySceneBootstrapComplete(Scene scene)
    {
        if (instance == null || !instance.isTransitioning ||
            !string.Equals(scene.path, instance.expectedTargetScenePath, System.StringComparison.Ordinal))
        {
            return;
        }

        instance.targetBootstrapReady = true;
    }

    private static LevelTransitionManager GetOrCreate()
    {
        if (instance != null)
        {
            return instance;
        }

        var existing = FindFirstObjectByType<LevelTransitionManager>();
        if (existing != null)
        {
            instance = existing;
            return instance;
        }

        var managerObject = new GameObject(ManagerObjectName);
        return managerObject.AddComponent<LevelTransitionManager>();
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
        EnsureFadeOverlay();
        SetInputBlocker(false);
    }

    private void OnDestroy()
    {
        if (instance == this)
        {
            instance = null;
        }
    }

    private bool TryBeginDoorTransitionInternal(
        string sourceLevel,
        string sourceDoorId,
        string sourceDoorName,
        string targetLevel,
        string targetDoorId)
    {
        if (isTransitioning)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(targetLevel))
        {
            Debug.LogError("[LevelTransition] Cannot start a door transition with an empty targetLevel.");
            return false;
        }

        if (SceneUtility.GetBuildIndexByScenePath(targetLevel) < 0)
        {
            Debug.LogError($"[LevelTransition] Target scene '{targetLevel}' is not present in Build Settings.");
            return false;
        }

        EnsureFadeOverlay();
        isTransitioning = true;
        targetBootstrapReady = false;
        expectedTargetScenePath = targetLevel;
        LevelTransitionContext.SetDoorEntry(sourceLevel, sourceDoorId, sourceDoorName, targetLevel, targetDoorId);
        StartCoroutine(TransitionRoutine(targetLevel));
        return true;
    }

    private IEnumerator TransitionRoutine(string targetLevel)
    {
        var settings = GetSettings();
        ApplySettings(settings);
        SetInputBlocker(true);

        var loadOperation = SceneManager.LoadSceneAsync(targetLevel, LoadSceneMode.Single);
        if (loadOperation == null)
        {
            Debug.LogError($"[LevelTransition] Failed to create an async load operation for '{targetLevel}'.");
            LevelTransitionContext.Clear();
            yield return FadeTo(0f, GetFadeInDuration(settings));
            CompleteTransition();
            yield break;
        }

        loadOperation.allowSceneActivation = false;
        yield return FadeTo(1f, GetFadeOutDuration(settings));

        while (loadOperation.progress < 0.9f)
        {
            yield return null;
        }

        loadOperation.allowSceneActivation = true;
        while (!loadOperation.isDone)
        {
            yield return null;
        }

        var elapsed = 0f;
        var timeout = GetBootstrapReadyTimeout(settings);
        while (!targetBootstrapReady && elapsed < timeout)
        {
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }

        if (!targetBootstrapReady)
        {
            Debug.LogError(
                $"[LevelTransition] Target scene '{targetLevel}' did not report LevelSceneBootstrap completion within {timeout:0.##} seconds. Fading in to avoid a permanent black screen.");
        }

        yield return FadeTo(0f, GetFadeInDuration(settings));
        CompleteTransition();
    }

    private IEnumerator FadeTo(float targetAlpha, float duration)
    {
        if (fadeCanvasGroup == null)
        {
            yield break;
        }

        var startAlpha = fadeCanvasGroup.alpha;
        if (duration <= 0.0001f)
        {
            fadeCanvasGroup.alpha = targetAlpha;
            yield break;
        }

        var elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            fadeCanvasGroup.alpha = Mathf.Lerp(startAlpha, targetAlpha, Mathf.Clamp01(elapsed / duration));
            yield return null;
        }

        fadeCanvasGroup.alpha = targetAlpha;
    }

    private void CompleteTransition()
    {
        isTransitioning = false;
        targetBootstrapReady = false;
        expectedTargetScenePath = string.Empty;
        SetInputBlocker(false);
    }

    private void EnsureFadeOverlay()
    {
        if (fadeCanvasGroup != null && fadeImage != null)
        {
            return;
        }

        var canvasObject = new GameObject("FadeCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(CanvasGroup));
        canvasObject.transform.SetParent(transform, false);

        var canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.overrideSorting = true;
        canvas.sortingOrder = short.MaxValue;

        fadeCanvasGroup = canvasObject.GetComponent<CanvasGroup>();
        fadeCanvasGroup.alpha = 0f;

        var overlayObject = new GameObject("FadeOverlay", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        overlayObject.transform.SetParent(canvasObject.transform, false);
        var overlayTransform = (RectTransform)overlayObject.transform;
        overlayTransform.anchorMin = Vector2.zero;
        overlayTransform.anchorMax = Vector2.one;
        overlayTransform.offsetMin = Vector2.zero;
        overlayTransform.offsetMax = Vector2.zero;

        fadeImage = overlayObject.GetComponent<Image>();
        fadeImage.raycastTarget = true;
    }

    private void SetInputBlocker(bool blocksInput)
    {
        if (fadeCanvasGroup == null)
        {
            return;
        }

        fadeCanvasGroup.blocksRaycasts = blocksInput;
        fadeCanvasGroup.interactable = false;
    }

    private static LevelTransitionSettings GetSettings()
    {
        return LevelTransitionSettings.LoadDefault();
    }

    private void ApplySettings(LevelTransitionSettings settings)
    {
        if (fadeImage != null)
        {
            fadeImage.color = settings != null ? settings.FadeColor : Color.black;
        }
    }

    private static float GetFadeOutDuration(LevelTransitionSettings settings)
    {
        return settings != null ? settings.FadeOutDuration : FallbackFadeDuration;
    }

    private static float GetFadeInDuration(LevelTransitionSettings settings)
    {
        return settings != null ? settings.FadeInDuration : FallbackFadeDuration;
    }

    private static float GetBootstrapReadyTimeout(LevelTransitionSettings settings)
    {
        return settings != null ? settings.BootstrapReadyTimeout : FallbackBootstrapReadyTimeout;
    }
}
