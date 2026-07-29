using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

[DefaultExecutionOrder(-500)]
public sealed class SystemMenuController : MonoBehaviour
{
    private const string DocumentResourcePath = "SystemMenu/SystemMenu";
    private const string PanelSettingsResourcePath = "SystemMenu/SystemMenuPanelSettings";
    private const int MaximumFragments = 60;

    private enum MenuState { Closed, Open, Busy }
    private enum ModalKind { None, Confirmation, Error }
    private enum MenuPage { Main, Fragments }

    private static SystemMenuController instance;
    private static PanelSettings runtimePanelSettings;

    private readonly List<Image> fragmentCells = new();
    private readonly List<Button> actionButtons = new();
    private readonly List<Action> actionHandlers = new();

    private UIDocument document;
    private VisualElement menuRoot;
    private VisualElement pausePanel;
    private VisualElement mainPage;
    private VisualElement fragmentsPage;
    private VisualElement modalLayer;
    private VisualElement modalPanel;
    private VisualElement fragmentGrid;
    private Label progressText;
    private Label emptyStateText;
    private Label modalText;
    private ScrollView fragmentScrollView;
    private Button returnWorldButton;
    private Button viewFragmentsButton;
    private Button backToMenuButton;
    private Button modalConfirmButton;
    private Button modalCancelButton;
    private Action confirmAction;
    private IDisposable pauseToken;
    private MenuState state;
    private ModalKind modalKind;
    private MenuPage currentPage;
    private CursorLockMode previousLockMode;
    private bool previousCursorVisible;
    private int focusedActionIndex;
    private int suppressOpenFrame = -1;
    private float lastMenuWidth = -1f;
    private float lastMenuHeight = -1f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void CreateGlobalInstance()
    {
        if (instance != null)
        {
            return;
        }

        var root = new GameObject("SystemMenu");
        DontDestroyOnLoad(root);
        instance = root.AddComponent<SystemMenuController>();
    }

    public static void EnsureExists()
    {
        if (instance == null)
        {
            CreateGlobalInstance();
        }
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        CreateDocument();
        SceneManager.activeSceneChanged += HandleSceneChanged;
    }

    private void Start()
    {
        BindUi();
        SetMenuVisible(false);
    }

    private void OnDestroy()
    {
        SceneManager.activeSceneChanged -= HandleSceneChanged;
        CloseMenu();
    }

    private void Update()
    {
        EnsureMenuSize();
        if (Keyboard.current == null || state == MenuState.Busy)
        {
            return;
        }

        if (Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            HandleEscapePressed();
            return;
        }

        if (state != MenuState.Open || modalKind != ModalKind.None)
        {
            return;
        }

        if (currentPage == MenuPage.Fragments)
        {
            if (Keyboard.current.enterKey.wasPressedThisFrame || Keyboard.current.spaceKey.wasPressedThisFrame)
            {
                ShowMainPage(true);
            }

            return;
        }

        if (Keyboard.current.wKey.wasPressedThisFrame || Keyboard.current.upArrowKey.wasPressedThisFrame)
        {
            FocusNextAction(-1);
        }
        else if (Keyboard.current.sKey.wasPressedThisFrame || Keyboard.current.downArrowKey.wasPressedThisFrame)
        {
            FocusNextAction(1);
        }
        else if (Keyboard.current.enterKey.wasPressedThisFrame || Keyboard.current.spaceKey.wasPressedThisFrame)
        {
            SubmitFocusedAction();
        }
    }

    private void HandleEscapePressed()
    {
        if (state == MenuState.Closed)
        {
            if (Time.frameCount != suppressOpenFrame && !LevelTransitionManager.IsTransitioning)
            {
                TryOpenMenu();
            }

            return;
        }

        if (modalKind == ModalKind.None && currentPage == MenuPage.Fragments)
        {
            ShowMainPage(true);
        }
        else if (modalKind == ModalKind.None)
        {
            CloseMenu();
        }
        else
        {
            CancelModal();
        }
    }

    private static PanelSettings GetOrCreatePanelSettings()
    {
        if (runtimePanelSettings != null)
        {
            return runtimePanelSettings;
        }

        runtimePanelSettings = Resources.Load<PanelSettings>(PanelSettingsResourcePath);
        if (runtimePanelSettings != null)
        {
            return runtimePanelSettings;
        }

        Debug.LogWarning($"[SystemMenu] Missing PanelSettings resource at Resources/{PanelSettingsResourcePath}; using a temporary fallback.");
        runtimePanelSettings = ScriptableObject.CreateInstance<PanelSettings>();
        runtimePanelSettings.name = "SystemMenuPanelSettings";
        runtimePanelSettings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
        runtimePanelSettings.referenceResolution = new Vector2Int(1280, 720);
        runtimePanelSettings.sortingOrder = short.MaxValue - 1;
        DontDestroyOnLoad(runtimePanelSettings);
        return runtimePanelSettings;
    }

    private void CreateDocument()
    {
        var visualTree = Resources.Load<VisualTreeAsset>(DocumentResourcePath);
        if (visualTree == null)
        {
            Debug.LogError($"[SystemMenu] Could not load UI document at Resources/{DocumentResourcePath}.");
            enabled = false;
            return;
        }

        document = gameObject.AddComponent<UIDocument>();
        document.panelSettings = GetOrCreatePanelSettings();
        visualTree.CloneTree(document.rootVisualElement);
    }

    private void BindUi()
    {
        if (document == null)
        {
            return;
        }

        menuRoot = document.rootVisualElement.Q<VisualElement>("SystemMenuRoot");
        pausePanel = menuRoot?.Q<VisualElement>("PausePanel");
        mainPage = menuRoot?.Q<VisualElement>("MainPage");
        fragmentsPage = menuRoot?.Q<VisualElement>("FragmentsPage");
        modalLayer = menuRoot?.Q<VisualElement>("ModalLayer");
        modalPanel = menuRoot?.Q<VisualElement>("ModalPanel");
        fragmentGrid = menuRoot?.Q<VisualElement>("FragmentGrid");
        progressText = menuRoot?.Q<Label>("FragmentProgress");
        emptyStateText = menuRoot?.Q<Label>("FragmentEmptyState");
        modalText = menuRoot?.Q<Label>("ModalMessage");
        fragmentScrollView = menuRoot?.Q<ScrollView>("FragmentScrollView");
        returnWorldButton = menuRoot?.Q<Button>("ReturnWorldButton");
        viewFragmentsButton = menuRoot?.Q<Button>("ViewFragmentsButton");
        backToMenuButton = menuRoot?.Q<Button>("BackToMenuButton");
        modalConfirmButton = menuRoot?.Q<Button>("ModalConfirmButton");
        modalCancelButton = menuRoot?.Q<Button>("ModalCancelButton");

        var continueButton = menuRoot?.Q<Button>("ContinueButton");
        var newGameButton = menuRoot?.Q<Button>("NewGameButton");
        var quitButton = menuRoot?.Q<Button>("QuitButton");
        if (menuRoot == null || pausePanel == null || mainPage == null || fragmentsPage == null || modalLayer == null ||
            modalPanel == null || fragmentGrid == null || progressText == null || emptyStateText == null ||
            modalText == null || fragmentScrollView == null || continueButton == null || returnWorldButton == null ||
            viewFragmentsButton == null || backToMenuButton == null || newGameButton == null || quitButton == null ||
            modalConfirmButton == null || modalCancelButton == null)
        {
            Debug.LogError("[SystemMenu] Required UI document elements are missing.");
            enabled = false;
            return;
        }

        CreateFragmentPool();
        RegisterActionButton(continueButton, CloseMenu);
        RegisterActionButton(viewFragmentsButton, ShowFragmentsPage);
        RegisterActionButton(returnWorldButton, ReturnToWorld);
        RegisterActionButton(newGameButton, StartNewGame);
        RegisterActionButton(quitButton, QuitGame);
        modalConfirmButton.clicked += ConfirmModal;
        modalCancelButton.clicked += CancelModal;
        backToMenuButton.clicked += () => ShowMainPage(true);
        modalLayer.RegisterCallback<ClickEvent>(HandleModalLayerClick);
        menuRoot.RegisterCallback<GeometryChangedEvent>(HandleGeometryChanged);
        EnsureMenuSize();
    }

    private void CreateFragmentPool()
    {
        for (var i = 0; i < MaximumFragments; i++)
        {
            var cell = new Image { name = $"FragmentCell{i + 1}", scaleMode = ScaleMode.ScaleToFit };
            cell.AddToClassList("fragment-cell");
            fragmentGrid.Add(cell);
            fragmentCells.Add(cell);
        }
    }

    private void RegisterActionButton(Button button, Action action)
    {
        var index = actionButtons.Count;
        actionButtons.Add(button);
        actionHandlers.Add(action);
        button.clicked += action;
        button.RegisterCallback<FocusEvent>(_ => focusedActionIndex = index);
    }

    private void HandleGeometryChanged(GeometryChangedEvent evt)
    {
        pausePanel.EnableInClassList("compact", evt.newRect.width < 800f);
    }

    private void EnsureMenuSize()
    {
        if (menuRoot == null || document == null)
        {
            return;
        }

        var documentBounds = document.rootVisualElement.worldBound;
        var width = !float.IsNaN(documentBounds.width) && documentBounds.width > 0f ? documentBounds.width : Screen.width;
        var height = !float.IsNaN(documentBounds.height) && documentBounds.height > 0f ? documentBounds.height : Screen.height;
        if (Mathf.Approximately(width, lastMenuWidth) && Mathf.Approximately(height, lastMenuHeight))
        {
            return;
        }

        lastMenuWidth = width;
        lastMenuHeight = height;
        menuRoot.style.position = Position.Absolute;
        menuRoot.style.left = 0f;
        menuRoot.style.top = 0f;
        menuRoot.style.width = width;
        menuRoot.style.height = height;
    }

    private void FocusNextAction(int direction)
    {
        if (actionButtons.Count == 0)
        {
            return;
        }

        for (var attempts = 0; attempts < actionButtons.Count; attempts++)
        {
            focusedActionIndex = (focusedActionIndex + direction + actionButtons.Count) % actionButtons.Count;
            var candidate = actionButtons[focusedActionIndex];
            if (candidate.enabledSelf)
            {
                candidate.Focus();
                return;
            }
        }
    }

    private void SubmitFocusedAction()
    {
        if (focusedActionIndex < 0 || focusedActionIndex >= actionButtons.Count ||
            !actionButtons[focusedActionIndex].enabledSelf)
        {
            return;
        }

        actionHandlers[focusedActionIndex].Invoke();
    }

    private void TryOpenMenu()
    {
        if (menuRoot == null)
        {
            return;
        }

        var catalog = SceneFlowCatalog.LoadDefault();
        if (catalog == null || !catalog.TryGetMapForScene(SceneManager.GetActiveScene(), out var map) ||
            (map.MapType != MapType.Level && map.MapType != MapType.World && map.MapType != MapType.MainEntry))
        {
            return;
        }

        previousCursorVisible = UnityEngine.Cursor.visible;
        previousLockMode = UnityEngine.Cursor.lockState;
        UnityEngine.Cursor.visible = true;
        UnityEngine.Cursor.lockState = CursorLockMode.None;
        pauseToken = GamePauseService.Acquire(GamePauseReason.SystemMenu);
        RefreshFragments();
        returnWorldButton.SetEnabled(map.MapType == MapType.Level);
        modalKind = ModalKind.None;
        ShowMainPage(false);
        SetModalVisible(false);
        SetMenuVisible(true);
        state = MenuState.Open;
        actionButtons[0].Focus();
    }

    private void CloseMenu()
    {
        if (state == MenuState.Closed)
        {
            return;
        }

        state = MenuState.Closed;
        currentPage = MenuPage.Main;
        modalKind = ModalKind.None;
        confirmAction = null;
        SetModalVisible(false);
        SetMenuVisible(false);
        pauseToken?.Dispose();
        pauseToken = null;
        UnityEngine.Cursor.visible = previousCursorVisible;
        UnityEngine.Cursor.lockState = previousLockMode;
        suppressOpenFrame = Time.frameCount;
    }

    private void SetMenuVisible(bool visible)
    {
        if (menuRoot != null)
        {
            menuRoot.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (visible)
            {
                ForcePanelLayout();
            }
        }
    }

    private void ForcePanelLayout()
    {
        var panel = document?.rootVisualElement.panel;
        panel?.GetType().GetMethod("ValidateLayout", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            ?.Invoke(panel, null);
    }

    private void SetModalVisible(bool visible)
    {
        if (modalLayer != null)
        {
            modalLayer.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }

    private void HandleSceneChanged(Scene _, Scene next)
    {
        if (state != MenuState.Closed)
        {
            CloseMenu();
        }
    }

    private void RefreshFragments()
    {
        var definitions = FragmentStateRepository.GetDefinitions();
        var progress = FragmentStateRepository.GetProgress();
        progressText.text = $"拼图：{progress.CollectedCount}/{progress.TotalCount}";
        emptyStateText.style.display = definitions.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
        for (var i = 0; i < fragmentCells.Count; i++)
        {
            var image = fragmentCells[i];
            if (i >= definitions.Count)
            {
                image.style.display = DisplayStyle.None;
                continue;
            }

            image.style.display = DisplayStyle.Flex;
            var definition = definitions[i];
            var isCollected = FragmentStateRepository.IsCollected(definition.FragmentId);
            // The menu intentionally inverts the configured collected/uncollected artwork.
            image.sprite = definition.GetSprite(!isCollected);
        }
    }

    private void ShowFragmentsPage()
    {
        if (state != MenuState.Open)
        {
            return;
        }

        currentPage = MenuPage.Fragments;
        RefreshFragments();
        fragmentScrollView.scrollOffset = Vector2.zero;
        mainPage.style.display = DisplayStyle.None;
        fragmentsPage.style.display = DisplayStyle.Flex;
        backToMenuButton.Focus();
        ForcePanelLayout();
    }

    private void ShowMainPage(bool focusFragmentsButton)
    {
        currentPage = MenuPage.Main;
        mainPage.style.display = DisplayStyle.Flex;
        fragmentsPage.style.display = DisplayStyle.None;
        if (!focusFragmentsButton || viewFragmentsButton == null)
        {
            return;
        }

        focusedActionIndex = actionButtons.IndexOf(viewFragmentsButton);
        viewFragmentsButton.Focus();
        ForcePanelLayout();
    }

    private void ReturnToWorld()
    {
        if (state != MenuState.Open)
        {
            return;
        }

        ShowConfirmation("返回当前世界？关卡内未持久化数据将被清除。", BeginReturnToWorld);
    }

    private void BeginReturnToWorld()
    {
        if (!LevelTransitionManager.TryReturnToCurrentWorld())
        {
            ShowError("无法返回当前世界（RETURN_WORLD_FAILED）");
            return;
        }

        BeginBusyOperation();
    }

    private void StartNewGame()
    {
        if (state != MenuState.Open)
        {
            return;
        }

        ShowConfirmation("开始新游戏将删除当前存档，且无法恢复。是否继续？", BeginNewGame);
    }

    private void BeginNewGame()
    {
        if (!GameSaveService.DeleteAndCreateNewGame(out var error))
        {
            ShowError($"新游戏创建失败（{error ?? "NEW_GAME_FAILED"}）");
            return;
        }

        BeginBusyOperation();
        if (!LevelTransitionManager.TryBeginNewGameTransition())
        {
            RestoreMenuAfterFailedOperation();
            ShowError("无法进入新游戏（NEW_GAME_TRANSITION_FAILED）");
        }
    }

    private void QuitGame()
    {
        if (state != MenuState.Open)
        {
            return;
        }

        ShowConfirmation("是否退出游戏？", BeginQuitGame);
    }

    private void BeginQuitGame()
    {
        if (!GameSaveService.FlushCurrentSlot(out var error))
        {
            ShowError($"存档失败，可重试或确认风险后退出（{error}）");
            return;
        }

        CloseMenu();
        Application.Quit();
    }

    private void BeginBusyOperation()
    {
        state = MenuState.Busy;
        SetModalVisible(false);
        SetMenuVisible(false);
        pauseToken?.Dispose();
        pauseToken = null;
    }

    private void RestoreMenuAfterFailedOperation()
    {
        pauseToken ??= GamePauseService.Acquire(GamePauseReason.SystemMenu);
        state = MenuState.Open;
        SetMenuVisible(true);
    }

    private void ShowConfirmation(string message, Action action)
    {
        confirmAction = action;
        modalKind = ModalKind.Confirmation;
        modalText.text = message;
        modalConfirmButton.style.display = DisplayStyle.Flex;
        modalCancelButton.text = "取消";
        SetModalVisible(true);
        modalCancelButton.Focus();
    }

    private void ShowError(string message)
    {
        if (state == MenuState.Busy)
        {
            RestoreMenuAfterFailedOperation();
        }

        confirmAction = null;
        modalKind = ModalKind.Error;
        modalText.text = message;
        modalConfirmButton.style.display = DisplayStyle.None;
        modalCancelButton.text = "返回菜单";
        SetModalVisible(true);
        modalCancelButton.Focus();
    }

    private void ConfirmModal()
    {
        if (modalKind != ModalKind.Confirmation)
        {
            return;
        }

        var action = confirmAction;
        confirmAction = null;
        modalKind = ModalKind.None;
        SetModalVisible(false);
        action?.Invoke();
    }

    private void CancelModal()
    {
        confirmAction = null;
        modalKind = ModalKind.None;
        SetModalVisible(false);
        if (state == MenuState.Open)
        {
            if (currentPage == MenuPage.Fragments)
            {
                backToMenuButton.Focus();
            }
            else
            {
                actionButtons[focusedActionIndex].Focus();
            }
        }
    }

    private void HandleModalLayerClick(ClickEvent evt)
    {
        if (evt.target == modalLayer)
        {
            CancelModal();
        }
    }
}
