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
    private PlayerController transitionPlayer;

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

        return TryBeginTransitionInternal(targetLevel, () =>
            LevelTransitionContext.SetDoorEntry(sourceLevel, sourceDoorId, sourceDoorName, targetLevel, targetDoorId), transitionPlayer);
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
                request.TargetSpawnPointId), transitionPlayer);
    }

    private bool TryBeginTransitionInternal(
        string targetScenePath,
        System.Action setTransitionContext,
        PlayerController transitionPlayer = null)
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
        if (transitionPlayer != null)
        {
            transitionPlayer.ReleaseEnterDoorAnimation();
        }

        isTransitioning = false;
        targetBootstrapReady = false;
        expectedTargetScenePath = string.Empty;
        transitionPlayer = null;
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
