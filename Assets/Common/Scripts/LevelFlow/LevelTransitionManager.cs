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
    /// <summary>Upper bound on the "wait for in-flight sounds" step of a transition.</summary>
    private const float MaxLevelSoundWaitSeconds = 1.5f;
    private const float FallbackBootstrapReadyTimeout = 5f;

    private static LevelTransitionManager instance;

    private CanvasGroup fadeCanvasGroup;
    private Image fadeImage;
    private CanvasGroup levelTitleContentCanvasGroup;
    private Image levelTitleBackgroundImage;
    private Image levelTitleIconImage;
    private Text levelTitleText;
    private Outline levelTitleOutline;
    private bool isTransitioning;
    private bool targetBootstrapReady;
    private string expectedTargetScenePath = string.Empty;
    private PlayerController transitionPlayer;
    private MapDefinition pendingLevelTitleMap;
    private float levelTitleBackgroundShownAt;
    private LevelTransitionSettings currentTransitionSettings;

    public static bool IsTransitioning => instance != null && instance.isTransitioning;

    public static bool TryBeginDoorTransition(
        string sourceLevel,
        string sourceDoorId,
        string sourceDoorName,
        string targetLevel,
        string targetDoorId,
        PlayerController transitionPlayer = null)
    {
        var manager = GetOrCreate();
        return manager.TryBeginDoorTransitionInternal(
            sourceLevel,
            sourceDoorId,
            sourceDoorName,
            targetLevel,
            targetDoorId,
            transitionPlayer);
    }

    public static bool TryBeginMapTransition(SceneFlowTransitionRequest request, PlayerController transitionPlayer = null)
    {
        var catalog = SceneFlowCatalog.LoadDefault();
        if (catalog == null)
        {
            Debug.LogError("[SceneFlow] Missing default SceneFlowCatalog resource. Cannot start a map transition.");
            return false;
        }

        if (!catalog.TryGetMap(request.TargetMapId, out var targetMap))
        {
            Debug.LogError($"[SceneFlow] Unknown targetMapId '{request.TargetMapId}'.");
            return false;
        }

        var sourceScene = SceneManager.GetActiveScene();
        MapDefinition sourceMap = null;
        if (request.EntryReason != SceneFlowEntryReason.NewGame && !catalog.TryGetMapForScene(sourceScene, out sourceMap))
        {
            Debug.LogError($"[SceneFlow] Active scene '{sourceScene.path}' is not registered in SceneFlowCatalog.");
            return false;
        }

        if (!SceneFlowNavigation.TryValidateTransition(sourceMap, targetMap, request.EntryReason, out var validationError))
        {
            Debug.LogError($"[SceneFlow] {validationError}");
            return false;
        }

        var manager = GetOrCreate();
        return manager.TryBeginMapTransitionInternal(sourceScene, sourceMap, targetMap, request, transitionPlayer);
    }

    public static bool TryReturnToCurrentWorld()
    {
        var catalog = SceneFlowCatalog.LoadDefault();
        if (catalog == null || !catalog.TryGetMapForScene(SceneManager.GetActiveScene(), out var currentMap))
        {
            Debug.LogError("[SceneFlow] Cannot return to a world because the active scene is not registered in SceneFlowCatalog.");
            return false;
        }

        if (currentMap.MapType != MapType.Level || currentMap.WorldId <= 0)
        {
            Debug.LogError($"[SceneFlow] Level map '{currentMap.MapId}' has no valid worldId.");
            return false;
        }

        if (!catalog.TryGetWorld(currentMap.WorldId, out var worldMap))
        {
            Debug.LogError($"[SceneFlow] Level map '{currentMap.MapId}' references unknown worldId '{currentMap.WorldId}'.");
            return false;
        }

        return TryBeginMapTransition(new SceneFlowTransitionRequest(worldMap.MapId, SceneFlowEntryReason.SystemMenu));
    }

    public static bool TryBeginNewGameTransition()
    {
        var catalog = SceneFlowCatalog.LoadDefault();
        if (catalog == null || !catalog.TryGetMainEntry(out var startMap))
        {
            Debug.LogError("[SceneFlow] Cannot start a new game because SceneFlowCatalog has no configured new-game start map.");
            return false;
        }

        return TryBeginMapTransition(new SceneFlowTransitionRequest(startMap.MapId, SceneFlowEntryReason.NewGame));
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
        string targetDoorId,
        PlayerController transitionPlayer)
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

        var catalog = SceneFlowCatalog.LoadDefault();
        MapDefinition targetMap = null;
        if (catalog != null)
        {
            catalog.TryGetMapForScenePath(targetLevel, out targetMap);
        }
        return TryBeginTransitionInternal(targetLevel, () =>
            LevelTransitionContext.SetDoorEntry(sourceLevel, sourceDoorId, sourceDoorName, targetLevel, targetDoorId), transitionPlayer, targetMap);
    }

    private bool TryBeginMapTransitionInternal(
        Scene sourceScene,
        MapDefinition sourceMap,
        MapDefinition targetMap,
        SceneFlowTransitionRequest request,
        PlayerController transitionPlayer)
    {
        if (string.IsNullOrWhiteSpace(targetMap.ScenePath))
        {
            Debug.LogError($"[SceneFlow] Target map '{targetMap.MapId}' has an empty scene path.");
            return false;
        }

        if (SceneUtility.GetBuildIndexByScenePath(targetMap.ScenePath) < 0)
        {
            Debug.LogError($"[SceneFlow] Target scene '{targetMap.ScenePath}' for map '{targetMap.MapId}' is not present in Build Settings.");
            return false;
        }

        var contextReason = ToLegacyEntryReason(request.EntryReason);
        return TryBeginTransitionInternal(targetMap.ScenePath, () =>
            LevelTransitionContext.SetMapEntry(
                contextReason,
                sourceScene.path,
                sourceMap != null ? sourceMap.MapId : string.Empty,
                request.SourceDoorId,
                request.SourceDoorName,
                targetMap.ScenePath,
                targetMap.MapId,
                request.TargetDoorId,
                request.TargetSpawnPointId), transitionPlayer, targetMap);
    }

    private bool TryBeginTransitionInternal(
        string targetScenePath,
        System.Action setTransitionContext,
        PlayerController transitionPlayer = null,
        MapDefinition targetMap = null)
    {
        if (isTransitioning)
        {
            return false;
        }

        EnsureFadeOverlay();
        isTransitioning = true;
        targetBootstrapReady = false;
        expectedTargetScenePath = targetScenePath;
        this.transitionPlayer = transitionPlayer;
        pendingLevelTitleMap = targetMap != null && targetMap.MapType == MapType.Level ? targetMap : null;
        HideLevelTitlePresentation();
        setTransitionContext();
        StartCoroutine(TransitionRoutine(targetScenePath, transitionPlayer));
        return true;
    }

    private static LevelTransitionContext.EntryReason ToLegacyEntryReason(SceneFlowEntryReason entryReason)
    {
        return entryReason switch
        {
            SceneFlowEntryReason.Door => LevelTransitionContext.EntryReason.Door,
            SceneFlowEntryReason.SystemMenu => LevelTransitionContext.EntryReason.SystemMenu,
            SceneFlowEntryReason.NewGame => LevelTransitionContext.EntryReason.NewGame,
            _ => LevelTransitionContext.EntryReason.Portal
        };
    }

    private IEnumerator TransitionRoutine(string targetLevel, PlayerController transitionPlayer)
    {
        var settings = GetSettings();
        ApplySettings(settings);
        SetInputBlocker(true);

        if (transitionPlayer != null)
        {
            yield return transitionPlayer.PlayEnterDoorAnimation();
        }

        var loadOperation = SceneManager.LoadSceneAsync(targetLevel, LoadSceneMode.Single);
        if (loadOperation == null)
        {
            Debug.LogError($"[LevelTransition] Failed to create an async load operation for '{targetLevel}'.");
            LevelTransitionContext.Clear();
            yield return FadeTo(0f, GetFadeInDuration(settings), FadeEasing.EaseIn);
            CompleteTransition();
            yield break;
        }

        loadOperation.allowSceneActivation = false;
        // Fade the BGM out during the screen fade so the AudioSource is stopped at silence (a hard cut
        // at full volume is an audible click), and so it is already quiet when the scene unloads.
        BgmPcmVoicePlayer.FadeOutActiveForTransition(GetFadeOutDuration(settings));
        yield return FadeTo(1f, GetFadeOutDuration(settings));

        while (loadOperation.progress < 0.9f)
        {
            yield return null;
        }

        // Let the level's in-flight sounds (the door SFX, a cannon shot, ...) finish before the old
        // scene is torn down: the screen is already black, and cutting a one-shot mid-clip is an
        // audible click. Capped so a stuck sound can never block the transition.
        yield return WaitForLevelSoundsToFinish();

        loadOperation.allowSceneActivation = true;
        while (!loadOperation.isDone)
        {
            yield return null;
        }

        ShowLevelTitlePresentation(pendingLevelTitleMap, settings);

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

        yield return FadeTo(0f, GetFadeInDuration(settings), FadeEasing.EaseIn, UpdateLevelTitleBackgroundAlpha);
        if (pendingLevelTitleMap != null)
        {
            yield return FadeLevelTitleContent(settings);
        }
        CompleteTransition();
    }

    private enum FadeEasing
    {
        Linear,
        EaseIn,
    }

    /// <summary>
    /// Waits (bounded) for the active level's one-shot effects to finish. This runs while the screen
    /// is already black; without it the old scene is torn down mid-clip, which clicks.
    /// </summary>
    private static IEnumerator WaitForLevelSoundsToFinish()
    {
        if (!PcmAudioService.TryGetActive(out var service) || service == null)
        {
            yield break;
        }

        var deadline = Time.realtimeSinceStartup + MaxLevelSoundWaitSeconds;
        while (service.GetLongestSfxRemainingSeconds() > 0.05d && Time.realtimeSinceStartup < deadline)
        {
            yield return null;
        }
    }

    private IEnumerator FadeTo(
        float targetAlpha,
        float duration,
        FadeEasing easing = FadeEasing.Linear,
        System.Action<float> alphaChanged = null)
    {
        if (fadeCanvasGroup == null)
        {
            yield break;
        }

        var startAlpha = fadeCanvasGroup.alpha;
        if (duration <= 0.0001f)
        {
            fadeCanvasGroup.alpha = targetAlpha;
            alphaChanged?.Invoke(targetAlpha);
            yield break;
        }

        var elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            var progress = Mathf.Clamp01(elapsed / duration);
            if (easing == FadeEasing.EaseIn)
            {
                progress *= progress;
            }

            fadeCanvasGroup.alpha = Mathf.Lerp(startAlpha, targetAlpha, progress);
            alphaChanged?.Invoke(fadeCanvasGroup.alpha);
            yield return null;
        }

        fadeCanvasGroup.alpha = targetAlpha;
        alphaChanged?.Invoke(targetAlpha);
    }

    private void CompleteTransition()
    {
        if (transitionPlayer != null)
        {
            transitionPlayer.ReleaseEnterDoorAnimation();
        }

        isTransitioning = false;
        targetBootstrapReady = false;
        expectedTargetScenePath = string.Empty;
        transitionPlayer = null;
        pendingLevelTitleMap = null;
        SetInputBlocker(false);
    }

    private void EnsureFadeOverlay()
    {
        if (fadeCanvasGroup != null && fadeImage != null && levelTitleContentCanvasGroup != null)
        {
            return;
        }

        var canvasObject = new GameObject("FadeCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasObject.transform.SetParent(transform, false);

        var canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.overrideSorting = true;
        canvas.sortingOrder = short.MaxValue;

        var overlayObject = new GameObject("FadeOverlay", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(CanvasGroup));
        overlayObject.transform.SetParent(canvasObject.transform, false);
        StretchToParent((RectTransform)overlayObject.transform);

        fadeImage = overlayObject.GetComponent<Image>();
        fadeImage.raycastTarget = true;
        fadeCanvasGroup = overlayObject.GetComponent<CanvasGroup>();
        fadeCanvasGroup.alpha = 0f;

        var titleOverlayObject = new GameObject("LevelTitleOverlay", typeof(RectTransform));
        titleOverlayObject.transform.SetParent(canvasObject.transform, false);
        StretchToParent((RectTransform)titleOverlayObject.transform);

        var backgroundObject = new GameObject("IconBackground", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        backgroundObject.transform.SetParent(titleOverlayObject.transform, false);
        ConfigureCenteredRect((RectTransform)backgroundObject.transform, new Vector2(160f, 160f), new Vector2(0f, 54f));
        levelTitleBackgroundImage = backgroundObject.GetComponent<Image>();
        levelTitleBackgroundImage.color = Color.white;

        var contentObject = new GameObject("LevelTitleContent", typeof(RectTransform), typeof(CanvasGroup));
        contentObject.transform.SetParent(titleOverlayObject.transform, false);
        StretchToParent((RectTransform)contentObject.transform);
        levelTitleContentCanvasGroup = contentObject.GetComponent<CanvasGroup>();
        levelTitleContentCanvasGroup.alpha = 0f;
        levelTitleContentCanvasGroup.blocksRaycasts = false;
        levelTitleContentCanvasGroup.interactable = false;

        var iconObject = new GameObject("Icon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        iconObject.transform.SetParent(contentObject.transform, false);
        ConfigureCenteredRect((RectTransform)iconObject.transform, new Vector2(124f, 124f), new Vector2(0f, 54f));
        levelTitleIconImage = iconObject.GetComponent<Image>();
        levelTitleIconImage.preserveAspect = true;

        var titleObject = new GameObject("Title", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        titleObject.transform.SetParent(contentObject.transform, false);
        ConfigureCenteredRect((RectTransform)titleObject.transform, new Vector2(700f, 64f), new Vector2(0f, -68f));
        levelTitleText = titleObject.GetComponent<Text>();
        levelTitleText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        levelTitleText.fontSize = 30;
        levelTitleText.fontStyle = FontStyle.Bold;
        levelTitleText.alignment = TextAnchor.MiddleCenter;
        levelTitleText.color = Color.white;
        levelTitleText.horizontalOverflow = HorizontalWrapMode.Overflow;
        levelTitleText.verticalOverflow = VerticalWrapMode.Overflow;
        levelTitleOutline = titleObject.AddComponent<Outline>();

        HideLevelTitlePresentation();
    }

    private void ShowLevelTitlePresentation(MapDefinition targetMap, LevelTransitionSettings settings)
    {
        currentTransitionSettings = settings;
        if (targetMap == null || targetMap.MapType != MapType.Level || levelTitleContentCanvasGroup == null)
        {
            HideLevelTitlePresentation();
            return;
        }

        var hasIcon = targetMap.Icon != null;
        var hasTitle = !string.IsNullOrWhiteSpace(targetMap.Title);
        if (!hasIcon && !hasTitle)
        {
            HideLevelTitlePresentation();
            return;
        }

        levelTitleIconImage.sprite = targetMap.Icon;
        levelTitleIconImage.enabled = hasIcon;
        levelTitleText.text = targetMap.Title;
        levelTitleText.enabled = hasTitle;
        ApplyLevelTitleOutline(settings);
        levelTitleBackgroundImage.enabled = hasIcon;
        levelTitleContentCanvasGroup.alpha = 1f;
        levelTitleBackgroundShownAt = Time.unscaledTime;
        UpdateLevelTitleBackgroundAlpha(1f);
    }

    private void ApplyLevelTitleOutline(LevelTransitionSettings settings)
    {
        if (levelTitleOutline == null)
        {
            return;
        }

        var width = settings != null ? settings.LevelTitleOutlineWidth : 1.2f;
        levelTitleOutline.effectColor = settings != null
            ? settings.LevelTitleOutlineColor
            : new Color(0f, 0f, 0f, 0.9f);
        levelTitleOutline.effectDistance = new Vector2(width, -width);
        levelTitleOutline.useGraphicAlpha = true;
    }

    private void UpdateLevelTitleBackgroundAlpha(float maskAlpha)
    {
        if (levelTitleBackgroundImage == null || !levelTitleBackgroundImage.enabled)
        {
            return;
        }

        var backgroundDuration = currentTransitionSettings != null
            ? currentTransitionSettings.LevelTitleBackgroundFadeDuration
            : FallbackFadeDuration;
        var timeAlpha = backgroundDuration <= 0.0001f
            ? 0f
            : 1f - Mathf.Clamp01((Time.unscaledTime - levelTitleBackgroundShownAt) / backgroundDuration);
        var alphaCurve = currentTransitionSettings != null
            ? currentTransitionSettings.LevelTitleBackgroundAlphaByMaskAlpha
            : null;
        var maskRelationshipAlpha = alphaCurve != null
            ? alphaCurve.Evaluate(Mathf.Clamp01(maskAlpha))
            : Mathf.Clamp01(maskAlpha);
        var color = levelTitleBackgroundImage.color;
        color.a = Mathf.Clamp01(Mathf.Min(timeAlpha, maskRelationshipAlpha));
        levelTitleBackgroundImage.color = color;
    }

    private IEnumerator FadeLevelTitleContent(LevelTransitionSettings settings)
    {
        if (levelTitleContentCanvasGroup == null)
        {
            yield break;
        }

        var delay = settings != null ? settings.LevelTitleContentFadeDelay : 0f;
        if (delay > 0f)
        {
            yield return new WaitForSecondsRealtime(delay);
        }

        var duration = settings != null ? settings.LevelTitleContentFadeDuration : FallbackFadeDuration;
        if (duration <= 0.0001f)
        {
            levelTitleContentCanvasGroup.alpha = 0f;
            HideLevelTitlePresentation();
            yield break;
        }

        var elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            levelTitleContentCanvasGroup.alpha = 1f - Mathf.Clamp01(elapsed / duration);
            yield return null;
        }

        HideLevelTitlePresentation();
    }

    private void HideLevelTitlePresentation()
    {
        if (levelTitleContentCanvasGroup != null)
        {
            levelTitleContentCanvasGroup.alpha = 0f;
        }

        if (levelTitleBackgroundImage != null)
        {
            levelTitleBackgroundImage.enabled = false;
        }

        if (levelTitleIconImage != null)
        {
            levelTitleIconImage.sprite = null;
            levelTitleIconImage.enabled = false;
        }

        if (levelTitleText != null)
        {
            levelTitleText.text = string.Empty;
            levelTitleText.enabled = false;
        }
    }

    private static void StretchToParent(RectTransform transform)
    {
        transform.anchorMin = Vector2.zero;
        transform.anchorMax = Vector2.one;
        transform.offsetMin = Vector2.zero;
        transform.offsetMax = Vector2.zero;
    }

    private static void ConfigureCenteredRect(RectTransform transform, Vector2 size, Vector2 position)
    {
        transform.anchorMin = new Vector2(0.5f, 0.5f);
        transform.anchorMax = new Vector2(0.5f, 0.5f);
        transform.pivot = new Vector2(0.5f, 0.5f);
        transform.sizeDelta = size;
        transform.anchoredPosition = position;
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
