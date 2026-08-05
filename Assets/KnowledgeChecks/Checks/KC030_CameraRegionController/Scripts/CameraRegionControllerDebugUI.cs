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
    [SerializeField] private RectTransform transitionTargetHorizontalMarker;
    [SerializeField] private Text transitionTargetLabel;
    [SerializeField] private Text transitionTargetYLabel;

    private Camera debugCamera;

    public void Configure(
        CameraRegionController valueController,
        Text valueStateText,
        RectTransform valueCanvasRect,
        RectTransform valueTransitionTargetMarker,
        RectTransform valueTransitionTargetHorizontalMarker,
        Text valueTransitionTargetLabel,
        Text valueTransitionTargetYLabel)
    {
        controller = valueController;
        stateText = valueStateText;
        canvasRect = valueCanvasRect;
        transitionTargetMarker = valueTransitionTargetMarker;
        transitionTargetHorizontalMarker = valueTransitionTargetHorizontalMarker;
        transitionTargetLabel = valueTransitionTargetLabel;
        transitionTargetYLabel = valueTransitionTargetYLabel;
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
        if (transitionTargetMarker == null || transitionTargetHorizontalMarker == null)
        {
            return;
        }

        var shouldShow = controller != null
                         && controller.CurrentState == CameraRegionControllerState.PanToTarget;
        transitionTargetMarker.gameObject.SetActive(shouldShow);
        transitionTargetHorizontalMarker.gameObject.SetActive(shouldShow);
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
            transitionTargetHorizontalMarker.gameObject.SetActive(false);
            return;
        }

        var targetWorldPosition = new Vector3(
            controller.CurrentTransitionTargetX,
            controller.CurrentTransitionTargetY,
            0f);
        var screenPoint = debugCamera.WorldToScreenPoint(targetWorldPosition);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(
            canvasRect,
            screenPoint,
            null,
            out var localPoint);

        var halfCanvasWidth = canvasRect.rect.width * 0.5f;
        var halfCanvasHeight = canvasRect.rect.height * 0.5f;
        var isOffscreenLeft = screenPoint.x < 0f;
        var isOffscreenRight = screenPoint.x > Screen.width;
        var isOffscreenBottom = screenPoint.y < 0f;
        var isOffscreenTop = screenPoint.y > Screen.height;
        var markerX = Mathf.Clamp(
            localPoint.x,
            -halfCanvasWidth + MarkerEdgePadding,
            halfCanvasWidth - MarkerEdgePadding);
        transitionTargetMarker.anchoredPosition = new Vector2(markerX, 0f);
        var markerY = Mathf.Clamp(
            localPoint.y,
            -halfCanvasHeight + MarkerEdgePadding,
            halfCanvasHeight - MarkerEdgePadding);
        transitionTargetHorizontalMarker.anchoredPosition = new Vector2(0f, markerY);

        if (transitionTargetLabel == null)
        {
            return;
        }

        transitionTargetLabel.text = isOffscreenLeft
            ? $"< Target Camera: ({controller.CurrentTransitionTargetX:F2}, {controller.CurrentTransitionTargetY:F2})"
            : isOffscreenRight
                ? $"Target Camera: ({controller.CurrentTransitionTargetX:F2}, {controller.CurrentTransitionTargetY:F2}) >"
                : $"Target Camera: ({controller.CurrentTransitionTargetX:F2}, {controller.CurrentTransitionTargetY:F2})";

        var labelRect = transitionTargetLabel.rectTransform;
        var placeLabelOnRight = markerX < 0f;
        labelRect.anchorMin = placeLabelOnRight ? new Vector2(1f, 1f) : new Vector2(0f, 1f);
        labelRect.anchorMax = labelRect.anchorMin;
        labelRect.pivot = placeLabelOnRight ? new Vector2(0f, 1f) : new Vector2(1f, 1f);
        labelRect.anchoredPosition = placeLabelOnRight
            ? new Vector2(8f, -12f)
            : new Vector2(-8f, -12f);

        if (transitionTargetYLabel == null)
        {
            return;
        }

        transitionTargetYLabel.text = isOffscreenBottom
            ? $"v Target Y: {controller.CurrentTransitionTargetY:F2}"
            : isOffscreenTop
                ? $"Target Y: {controller.CurrentTransitionTargetY:F2} ^"
                : $"Target Y: {controller.CurrentTransitionTargetY:F2}";
        var yLabelRect = transitionTargetYLabel.rectTransform;
        var placeLabelAbove = markerY < 0f;
        yLabelRect.anchorMin = placeLabelAbove ? new Vector2(1f, 0f) : new Vector2(1f, 1f);
        yLabelRect.anchorMax = yLabelRect.anchorMin;
        yLabelRect.pivot = placeLabelAbove ? new Vector2(1f, 0f) : new Vector2(1f, 1f);
        yLabelRect.anchoredPosition = placeLabelAbove
            ? new Vector2(-12f, 8f)
            : new Vector2(-12f, -8f);
    }
}
