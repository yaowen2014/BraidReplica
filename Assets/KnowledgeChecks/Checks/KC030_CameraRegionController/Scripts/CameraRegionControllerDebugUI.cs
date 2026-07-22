using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
[DefaultExecutionOrder(1000)]
public sealed class CameraRegionControllerDebugUI : MonoBehaviour
{
    private const float MarkerEdgePadding = 32f;

    [SerializeField] private CameraRegionController controller;
    [SerializeField] private Text stateText;
    [SerializeField] private RectTransform canvasRect;
    [SerializeField] private RectTransform transitionTargetMarker;
    [SerializeField] private Text transitionTargetLabel;

    private Camera debugCamera;

    public void Configure(
        CameraRegionController valueController,
        Text valueStateText,
        RectTransform valueCanvasRect,
        RectTransform valueTransitionTargetMarker,
        Text valueTransitionTargetLabel)
    {
        controller = valueController;
        stateText = valueStateText;
        canvasRect = valueCanvasRect;
        transitionTargetMarker = valueTransitionTargetMarker;
        transitionTargetLabel = valueTransitionTargetLabel;
        debugCamera = controller != null ? controller.GetComponent<Camera>() : null;
        RefreshStateText();
        RefreshTransitionTargetMarker();
    }

    private void LateUpdate()
    {
        RefreshStateText();
        RefreshTransitionTargetMarker();
    }

    private void RefreshStateText()
    {
        if (stateText == null)
        {
            return;
        }

        if (controller == null)
        {
            controller = Camera.main != null
                ? Camera.main.GetComponent<CameraRegionController>()
                : null;
        }

        stateText.text = controller != null
            ? $"Camera State: {controller.CurrentState}"
            : "Camera State: Unavailable";
    }

    private void RefreshTransitionTargetMarker()
    {
        if (transitionTargetMarker == null)
        {
            return;
        }

        var shouldShow = controller != null
                         && controller.CurrentState == CameraRegionControllerState.PanToRegion;
        transitionTargetMarker.gameObject.SetActive(shouldShow);
        if (!shouldShow)
        {
            return;
        }

        if (debugCamera == null)
        {
            debugCamera = controller.GetComponent<Camera>();
        }

        if (debugCamera == null || canvasRect == null)
        {
            transitionTargetMarker.gameObject.SetActive(false);
            return;
        }

        var targetWorldPosition = new Vector3(
            controller.CurrentTransitionTargetX,
            debugCamera.transform.position.y,
            0f);
        var screenPoint = debugCamera.WorldToScreenPoint(targetWorldPosition);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(
            canvasRect,
            screenPoint,
            null,
            out var localPoint);

        var halfCanvasWidth = canvasRect.rect.width * 0.5f;
        var isOffscreenLeft = screenPoint.x < 0f;
        var isOffscreenRight = screenPoint.x > Screen.width;
        var markerX = Mathf.Clamp(
            localPoint.x,
            -halfCanvasWidth + MarkerEdgePadding,
            halfCanvasWidth - MarkerEdgePadding);
        transitionTargetMarker.anchoredPosition = new Vector2(markerX, 0f);

        if (transitionTargetLabel == null)
        {
            return;
        }

        transitionTargetLabel.text = isOffscreenLeft
            ? $"< Target Camera X: {controller.CurrentTransitionTargetX:F2}"
            : isOffscreenRight
                ? $"Target Camera X: {controller.CurrentTransitionTargetX:F2} >"
                : $"Target Camera X: {controller.CurrentTransitionTargetX:F2}";

        var labelRect = transitionTargetLabel.rectTransform;
        var placeLabelOnRight = markerX < 0f;
        labelRect.anchorMin = placeLabelOnRight ? new Vector2(1f, 1f) : new Vector2(0f, 1f);
        labelRect.anchorMax = labelRect.anchorMin;
        labelRect.pivot = placeLabelOnRight ? new Vector2(0f, 1f) : new Vector2(1f, 1f);
        labelRect.anchoredPosition = placeLabelOnRight
            ? new Vector2(8f, -12f)
            : new Vector2(-8f, -12f);
    }
}
