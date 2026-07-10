using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class KC040RuntimeTestCasePanel : MonoBehaviour
{
    [Header("Runtime UI")]
    [SerializeField] private TestRunner2D runner;
    [SerializeField] private Vector2 panelAnchoredPosition = new(-20f, -20f);
    [SerializeField, Min(240f)] private float panelWidth = 430f;

    private Canvas runtimeCanvas;
    private Font runtimeFont;
    private Dropdown caseDropdown;

    private void Awake()
    {
        ResolveRunner();
    }

    private void Start()
    {
        if (!Application.isPlaying)
        {
            return;
        }

        BuildUi();
        RefreshSelection();
    }

    private void ResolveRunner()
    {
        if (runner == null)
        {
            runner = GetComponent<TestRunner2D>();
        }
    }

    private void BuildUi()
    {
        if (runtimeCanvas != null || runner == null)
        {
            return;
        }

        runtimeFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        EnsureEventSystem();

        var canvasObject = new GameObject("KC040_RuntimeDebugCanvas", typeof(RectTransform));
        canvasObject.transform.SetParent(transform, false);

        runtimeCanvas = canvasObject.AddComponent<Canvas>();
        runtimeCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        runtimeCanvas.sortingOrder = short.MaxValue - 8;

        canvasObject.AddComponent<CanvasScaler>();
        canvasObject.AddComponent<GraphicRaycaster>();

        var panelRoot = CreatePanelRoot(canvasObject.transform);
        CreateTitle(panelRoot, "KC040 Test Cases");

        caseDropdown = CreateDropdown(panelRoot);

        var buttonRow = CreateButtonRow(panelRoot);
        CreateButton(buttonRow, "开始运行", HandleStartRunClicked);
        CreateButton(buttonRow, "重新运行", HandleRestartClicked);
    }

    private RectTransform CreatePanelRoot(Transform parent)
    {
        var panelObject = new GameObject("Panel", typeof(RectTransform));
        panelObject.transform.SetParent(parent, false);

        var panelRect = panelObject.GetComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(1f, 1f);
        panelRect.anchorMax = new Vector2(1f, 1f);
        panelRect.pivot = new Vector2(1f, 1f);
        panelRect.anchoredPosition = panelAnchoredPosition;
        panelRect.sizeDelta = new Vector2(panelWidth, 0f);

        var panelImage = panelObject.AddComponent<Image>();
        panelImage.color = new Color(0.08f, 0.1f, 0.13f, 0.88f);

        var layout = panelObject.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(14, 14, 14, 14);
        layout.spacing = 10f;
        layout.childAlignment = TextAnchor.UpperLeft;
        layout.childControlWidth = true;
        layout.childControlHeight = false;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;

        var fitter = panelObject.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        return panelRect;
    }

    private void CreateTitle(Transform parent, string title)
    {
        var titleObject = CreateTextObject("Title", parent, title, 18, FontStyle.Bold, TextAnchor.MiddleLeft);
        var layoutElement = titleObject.gameObject.AddComponent<LayoutElement>();
        layoutElement.minHeight = 26f;
    }

    private Dropdown CreateDropdown(Transform parent)
    {
        var dropdownObject = new GameObject("TestCaseDropdown", typeof(RectTransform));
        dropdownObject.transform.SetParent(parent, false);
        dropdownObject.AddComponent<LayoutElement>().preferredHeight = 36f;

        var background = dropdownObject.AddComponent<Image>();
        background.color = new Color(0.16f, 0.2f, 0.25f, 0.95f);

        // This canvas initializes the dynamically created Dropdown correctly,
        // but does not participate in the popup's screen-boundary calculation.
        var dropdownCanvas = dropdownObject.AddComponent<Canvas>();
        dropdownCanvas.overrideSorting = false;
        dropdownObject.AddComponent<GraphicRaycaster>();

        var dropdown = dropdownObject.AddComponent<Dropdown>();
        dropdown.targetGraphic = background;

        var captionRect = CreateTextObject("Label", dropdownObject.transform, string.Empty, 14, FontStyle.Normal, TextAnchor.MiddleLeft);
        captionRect.anchorMin = Vector2.zero;
        captionRect.anchorMax = Vector2.one;
        captionRect.offsetMin = new Vector2(12f, 4f);
        captionRect.offsetMax = new Vector2(-36f, -4f);
        var captionText = captionRect.GetComponent<Text>();
        captionText.horizontalOverflow = HorizontalWrapMode.Overflow;
        captionText.verticalOverflow = VerticalWrapMode.Truncate;
        dropdown.captionText = captionText;

        var arrowRect = CreateTextObject("Arrow", dropdownObject.transform, "v", 14, FontStyle.Bold, TextAnchor.MiddleCenter);
        arrowRect.anchorMin = new Vector2(1f, 0f);
        arrowRect.anchorMax = Vector2.one;
        arrowRect.pivot = new Vector2(1f, 0.5f);
        arrowRect.sizeDelta = new Vector2(32f, 0f);

        BuildDropdownTemplate(dropdownObject.transform, dropdown);

        dropdown.ClearOptions();
        for (var i = 0; i < runner.GetTestCaseCount(); i++)
        {
            dropdown.options.Add(new Dropdown.OptionData(runner.GetTestCaseName(i)));
        }

        dropdown.value = runner.GetSelectedTestIndex();
        dropdown.RefreshShownValue();
        dropdown.onValueChanged.AddListener(HandleDropdownValueChanged);
        return dropdown;
    }

    private void BuildDropdownTemplate(Transform parent, Dropdown dropdown)
    {
        var templateObject = new GameObject("Template", typeof(RectTransform));
        templateObject.transform.SetParent(parent, false);
        var templateRect = templateObject.GetComponent<RectTransform>();
        templateRect.anchorMin = new Vector2(0f, 0f);
        templateRect.anchorMax = new Vector2(1f, 0f);
        templateRect.pivot = new Vector2(0.5f, 1f);
        templateRect.anchoredPosition = new Vector2(0f, -2f);
        // Keep the popup compact; the ScrollRect handles the remaining options.
        templateRect.sizeDelta = new Vector2(0f, 200f);
        templateObject.AddComponent<Image>().color = new Color(0.1f, 0.13f, 0.17f, 0.98f);

        // UGUI otherwise assigns the popup template its default order (30000),
        // which is below this panel's high-order runtime canvas.
        var templateCanvas = templateObject.AddComponent<Canvas>();
        templateCanvas.overrideSorting = true;
        templateCanvas.sortingOrder = runtimeCanvas.sortingOrder + 2;
        templateObject.AddComponent<GraphicRaycaster>();
        templateObject.AddComponent<CanvasGroup>();

        var scrollRect = templateObject.AddComponent<ScrollRect>();
        scrollRect.horizontal = false;
        scrollRect.vertical = true;
        scrollRect.movementType = ScrollRect.MovementType.Clamped;

        var viewportObject = new GameObject("Viewport", typeof(RectTransform));
        viewportObject.transform.SetParent(templateObject.transform, false);
        var viewportRect = viewportObject.GetComponent<RectTransform>();
        StretchToParent(viewportRect);
        viewportObject.AddComponent<Image>().color = new Color(1f, 1f, 1f, 0.01f);
        viewportObject.AddComponent<Mask>().showMaskGraphic = false;

        var contentObject = new GameObject("Content", typeof(RectTransform));
        contentObject.transform.SetParent(viewportObject.transform, false);
        var contentRect = contentObject.GetComponent<RectTransform>();
        contentRect.anchorMin = new Vector2(0f, 1f);
        contentRect.anchorMax = Vector2.one;
        contentRect.pivot = new Vector2(0.5f, 1f);
        contentRect.sizeDelta = Vector2.zero;
        var contentLayout = contentObject.AddComponent<VerticalLayoutGroup>();
        contentLayout.childControlWidth = true;
        contentLayout.childControlHeight = true;
        contentLayout.childForceExpandWidth = true;
        contentLayout.childForceExpandHeight = false;
        contentObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var itemObject = new GameObject("Item", typeof(RectTransform));
        itemObject.transform.SetParent(contentObject.transform, false);
        itemObject.AddComponent<LayoutElement>().preferredHeight = 30f;
        var itemBackground = itemObject.AddComponent<Image>();
        itemBackground.color = new Color(0.16f, 0.2f, 0.25f, 1f);
        var itemToggle = itemObject.AddComponent<Toggle>();
        itemToggle.targetGraphic = itemBackground;

        var itemLabelRect = CreateTextObject("Item Label", itemObject.transform, "Option", 14, FontStyle.Normal, TextAnchor.MiddleLeft);
        itemLabelRect.anchorMin = Vector2.zero;
        itemLabelRect.anchorMax = Vector2.one;
        itemLabelRect.offsetMin = new Vector2(12f, 3f);
        itemLabelRect.offsetMax = new Vector2(-8f, -3f);
        var itemLabel = itemLabelRect.GetComponent<Text>();
        itemLabel.horizontalOverflow = HorizontalWrapMode.Overflow;
        itemLabel.verticalOverflow = VerticalWrapMode.Truncate;

        scrollRect.viewport = viewportRect;
        scrollRect.content = contentRect;
        dropdown.template = templateRect;
        dropdown.itemText = itemLabel;
        templateObject.SetActive(false);
    }

    private RectTransform CreateButtonRow(Transform parent)
    {
        var rowObject = new GameObject("Buttons", typeof(RectTransform));
        rowObject.transform.SetParent(parent, false);

        var rowRect = rowObject.GetComponent<RectTransform>();
        rowRect.sizeDelta = new Vector2(0f, 34f);

        var layoutElement = rowObject.AddComponent<LayoutElement>();
        layoutElement.minHeight = 34f;

        var layout = rowObject.AddComponent<HorizontalLayoutGroup>();
        layout.spacing = 10f;
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = true;

        return rowRect;
    }

    private void CreateButton(Transform parent, string label, UnityEngine.Events.UnityAction onClick)
    {
        var buttonObject = new GameObject(label, typeof(RectTransform));
        buttonObject.transform.SetParent(parent, false);

        var layoutElement = buttonObject.AddComponent<LayoutElement>();
        layoutElement.minHeight = 34f;
        layoutElement.flexibleWidth = 1f;

        var background = buttonObject.AddComponent<Image>();
        background.color = new Color(0.18f, 0.42f, 0.62f, 1f);

        var button = buttonObject.AddComponent<Button>();
        var colors = button.colors;
        colors.normalColor = new Color(0.18f, 0.42f, 0.62f, 1f);
        colors.highlightedColor = new Color(0.22f, 0.5f, 0.72f, 1f);
        colors.pressedColor = new Color(0.14f, 0.34f, 0.52f, 1f);
        colors.selectedColor = colors.highlightedColor;
        colors.disabledColor = new Color(0.18f, 0.42f, 0.62f, 0.45f);
        button.colors = colors;
        button.targetGraphic = background;
        button.onClick.AddListener(onClick);

        var textObject = CreateTextObject("Label", buttonObject.transform, label, 14, FontStyle.Bold, TextAnchor.MiddleCenter);
        StretchToParent(textObject);
    }

    private RectTransform CreateTextObject(
        string name,
        Transform parent,
        string textValue,
        int fontSize,
        FontStyle fontStyle,
        TextAnchor anchor)
    {
        var textObject = new GameObject(name, typeof(RectTransform));
        textObject.transform.SetParent(parent, false);

        var textRect = textObject.GetComponent<RectTransform>();
        textRect.sizeDelta = Vector2.zero;

        var text = textObject.AddComponent<Text>();
        text.font = runtimeFont;
        text.fontSize = fontSize;
        text.fontStyle = fontStyle;
        text.text = textValue;
        text.alignment = anchor;
        text.color = Color.white;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;

        return textRect;
    }

    private void HandleDropdownValueChanged(int index)
    {
        if (runner == null)
        {
            return;
        }

        runner.SetSelectedTestIndex(index);
        runner.ResetState();
    }

    private void HandleStartRunClicked()
    {
        runner?.StartSelectedTest();
    }

    private void HandleRestartClicked()
    {
        runner?.RestartSelectedTest();
    }

    private void RefreshSelection()
    {
        if (runner == null || caseDropdown == null)
        {
            return;
        }

        caseDropdown.SetValueWithoutNotify(runner.GetSelectedTestIndex());
        caseDropdown.RefreshShownValue();
    }

    private static void EnsureEventSystem()
    {
        var eventSystem = Object.FindObjectOfType<EventSystem>();
        if (eventSystem == null)
        {
            var eventSystemObject = new GameObject("EventSystem");
            eventSystem = eventSystemObject.AddComponent<EventSystem>();
        }

        var legacyInputModule = eventSystem.GetComponent<StandaloneInputModule>();
        if (legacyInputModule != null)
        {
            Object.Destroy(legacyInputModule);
        }

        var inputModule = eventSystem.GetComponent<InputSystemUIInputModule>();
        if (inputModule == null)
        {
            inputModule = eventSystem.gameObject.AddComponent<InputSystemUIInputModule>();
            inputModule.AssignDefaultActions();
        }
    }

    private static void StretchToParent(RectTransform rectTransform)
    {
        rectTransform.anchorMin = Vector2.zero;
        rectTransform.anchorMax = Vector2.one;
        rectTransform.pivot = new Vector2(0.5f, 0.5f);
        rectTransform.offsetMin = Vector2.zero;
        rectTransform.offsetMax = Vector2.zero;
        rectTransform.anchoredPosition = Vector2.zero;
    }
}
