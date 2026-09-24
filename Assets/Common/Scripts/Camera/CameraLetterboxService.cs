using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Keeps the rendered game inside a fixed design-aspect frame on every display aspect ratio, so the
/// visible world range stays constant instead of being cropped horizontally on narrow screens (see
/// Issue #235). The entry screens and level layouts are authored for a 16:9 screen, where the visible
/// range is exactly 16.64 x 9.36 world units; on a narrower display the frame is letterboxed with
/// black bars and the visible world range stays the same.
/// <para>
/// The frame is applied to every enabled scene camera in the scenes registered by
/// <see cref="SceneFlowCatalog"/>; knowledge-check scenes and any other scene keep their full-screen
/// viewport untouched. Cameras with a non-full-screen rect of their own are managed as well, and their
/// original rect is restored as soon as the frame is not active.
/// </para>
/// </summary>
[DefaultExecutionOrder(-900)]
[DisallowMultipleComponent]
public sealed class CameraLetterboxService : MonoBehaviour
{
    /// <summary>Aspect differences this small are treated as an exact match, so 16:9 displays never get a rounding artefact bar.</summary>
    private const float AspectTolerance = 0.001f;

    private const string BarCameraName = "LetterboxBarCamera";

    private const float BarCameraDepth = -100f;

    private static readonly Rect FullScreenRect = new Rect(0f, 0f, 1f, 1f);

    private static CameraLetterboxService instance;

    // Defaults; CameraLetterboxSettings in Resources owns the real values at runtime. These are not
    // serialized because the service instance is created in code, so Inspector edits would be ignored.
    private float designAspect = 16f / 9f;
    private bool letterboxEnabled = true;
    private Color barColor = Color.black;

    private readonly List<Camera> managedCameras = new List<Camera>();
    private readonly List<Rect> originalCameraRects = new List<Rect>();
    private readonly List<Camera> scanBuffer = new List<Camera>();

    private Camera barCamera;
    private CameraLetterboxSettings settings;
    private SceneFlowCatalog catalog;
    private bool sceneIsGameMap;
    private bool camerasDirty = true;
    private bool frameDirty = true;
    private int cachedScreenWidth = -1;
    private int cachedScreenHeight = -1;
    private int cachedCameraCount = -1;
    private Rect activeFrameRect = FullScreenRect;

    public static CameraLetterboxService Instance => instance;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void CreateGlobalInstance()
    {
        if (instance != null)
        {
            return;
        }

        var root = new GameObject(nameof(CameraLetterboxService));
        DontDestroyOnLoad(root);
        instance = root.AddComponent<CameraLetterboxService>();
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        ApplySettings(CameraLetterboxSettings.LoadDefault());
        catalog = SceneFlowCatalog.LoadDefault();
        if (catalog == null)
        {
            Debug.LogError(
                $"[Letterbox] Missing {nameof(SceneFlowCatalog)} resource; the fixed design-aspect frame cannot tell which scenes it applies to.",
                this);
        }

        CreateBarCamera();
        SceneManager.sceneLoaded += HandleSceneLoaded;
        RefreshSceneApplicability();
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        if (instance == this)
        {
            instance = null;
        }
    }

    /// <summary>
    /// Turns the fixed frame on or off at runtime. Off restores every managed camera's original
    /// full-screen rect, which is the one-step rollback for this feature.
    /// </summary>
    public void SetLetterboxEnabled(bool enabled)
    {
        if (letterboxEnabled == enabled)
        {
            return;
        }

        letterboxEnabled = enabled;
        frameDirty = true;
    }

    private void LateUpdate()
    {
        if (Screen.width != cachedScreenWidth ||
            Screen.height != cachedScreenHeight ||
            Camera.allCamerasCount != cachedCameraCount)
        {
            camerasDirty = true;
        }

        if (camerasDirty)
        {
            RefreshManagedCameras();
        }

        if (frameDirty)
        {
            ApplyFrame();
        }
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        RefreshSceneApplicability();
        camerasDirty = true;
    }

    private void ApplySettings(CameraLetterboxSettings loadedSettings)
    {
        settings = loadedSettings;
        if (settings == null)
        {
            return;
        }

        letterboxEnabled = settings.LetterboxEnabled;
        designAspect = settings.DesignAspect;
        barColor = settings.BarColor;
    }

    /// <summary>
    /// Only the scenes registered by <see cref="SceneFlowCatalog"/> get the fixed frame; knowledge-check
    /// labs and every other scene keep their full-screen viewport so their panels and screenshots are
    /// unaffected.
    /// </summary>
    private void RefreshSceneApplicability()
    {
        var scene = SceneManager.GetActiveScene();
        sceneIsGameMap = catalog != null &&
                         !string.IsNullOrEmpty(scene.path) &&
                         catalog.TryGetMapForScenePath(scene.path, out _);
    }

    private void RefreshManagedCameras()
    {
        camerasDirty = false;
        frameDirty = true;
        cachedScreenWidth = Screen.width;
        cachedScreenHeight = Screen.height;

        // Camera.allCameras allocates, so it is only queried when the enabled camera set changed.
        var cameras = Camera.allCameras;
        scanBuffer.Clear();
        for (var i = 0; i < cameras.Length; i++)
        {
            var camera = cameras[i];
            if (camera == null || camera == barCamera || camera.targetTexture != null)
            {
                continue;
            }

            scanBuffer.Add(camera);
        }

        for (var i = managedCameras.Count - 1; i >= 0; i--)
        {
            if (managedCameras[i] == null)
            {
                managedCameras.RemoveAt(i);
                originalCameraRects.RemoveAt(i);
            }
        }

        for (var i = 0; i < scanBuffer.Count; i++)
        {
            var camera = scanBuffer[i];
            if (managedCameras.Contains(camera))
            {
                continue;
            }

            managedCameras.Add(camera);
            originalCameraRects.Add(camera.rect);

            if (camera.rect != FullScreenRect)
            {
                Debug.LogWarning(
                    $"[Letterbox] Camera '{camera.name}' starts with a custom rect {camera.rect}; it is driven by the fixed design-aspect frame while that frame is active and restored afterwards.",
                    camera);
            }
        }

        cachedCameraCount = Camera.allCamerasCount;
    }

    private void ApplyFrame()
    {
        frameDirty = false;

        var frameActive = letterboxEnabled && sceneIsGameMap;
        activeFrameRect = frameActive ? ComputeFrameRect() : FullScreenRect;

        for (var i = 0; i < managedCameras.Count; i++)
        {
            var camera = managedCameras[i];
            if (camera == null)
            {
                continue;
            }

            var rect = frameActive ? activeFrameRect : originalCameraRects[i];
            if (camera.rect != rect)
            {
                camera.rect = rect;
            }
        }

        if (barCamera != null && barCamera.gameObject.activeSelf != frameActive)
        {
            barCamera.gameObject.SetActive(frameActive);
        }

        // Toggling the bar camera changes the enabled camera count; keep it in sync so the next frame
        // does not rescan for nothing.
        cachedCameraCount = Camera.allCamerasCount;
    }

    /// <summary>
    /// The centered region of the screen whose aspect matches <see cref="designAspect"/>: full width with
    /// top/bottom bars on narrower displays, full height with side bars on wider ones.
    /// </summary>
    private Rect ComputeFrameRect()
    {
        var screenWidth = Screen.width;
        var screenHeight = Screen.height;
        if (designAspect <= 0f || screenWidth <= 0 || screenHeight <= 0)
        {
            return FullScreenRect;
        }

        var windowAspect = (float)screenWidth / screenHeight;
        if (Mathf.Abs(windowAspect - designAspect) <= AspectTolerance)
        {
            return FullScreenRect;
        }

        if (windowAspect > designAspect)
        {
            var width = designAspect / windowAspect;
            return new Rect((1f - width) * 0.5f, 0f, width, 1f);
        }

        var height = windowAspect / designAspect;
        return new Rect(0f, (1f - height) * 0.5f, 1f, height);
    }

    /// <summary>
    /// A full-screen camera that clears the bars outside the frame. A camera only clears its own viewport
    /// rect, so without this the bars would keep the previous frame's content.
    /// </summary>
    private void CreateBarCamera()
    {
        var barObject = new GameObject(BarCameraName);
        barObject.transform.SetParent(transform, false);

        barCamera = barObject.AddComponent<Camera>();
        barCamera.clearFlags = CameraClearFlags.SolidColor;
        barCamera.backgroundColor = barColor;
        barCamera.cullingMask = 0;
        barCamera.depth = BarCameraDepth;
        barCamera.rect = FullScreenRect;
        barCamera.orthographic = true;
        barCamera.orthographicSize = 1f;
        barCamera.nearClipPlane = 0.1f;
        barCamera.farClipPlane = 1f;
        barCamera.allowHDR = false;
        barCamera.allowMSAA = false;
        barCamera.useOcclusionCulling = false;

        barObject.SetActive(false);
    }
}
