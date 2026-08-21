using UnityEngine;

[DisallowMultipleComponent]
public sealed class KC052CameraVerticalBoundaryDebugUI : MonoBehaviour
{
    [SerializeField] private Transform player;
    [SerializeField] private Camera targetCamera;
    [SerializeField] private CameraFollowPlayer2D cameraFollow;
    [SerializeField, Min(0.0001f)] private float tolerance = 0.01f;

    public void Configure(Transform valuePlayer, Camera valueCamera, CameraFollowPlayer2D valueCameraFollow)
    {
        player = valuePlayer;
        targetCamera = valueCamera;
        cameraFollow = valueCameraFollow;
    }

    private void OnGUI()
    {
        GUI.Box(new Rect(16f, 16f, 600f, 112f), "KC052 - Camera Vertical Boundary Follow");
        GUI.Label(new Rect(30f, 42f, 570f, 22f), "Hold A/D or ←/→ to move. Jump at a fixed X to confirm the bottom boundary stays unchanged.");

        if (player == null || targetCamera == null || cameraFollow == null
                           || !cameraFollow.TryGetVerticalBottomBoundary(player.position.x, out var expectedBottomY))
        {
            GUI.Label(new Rect(30f, 68f, 570f, 22f), "Camera vertical-boundary configuration is unavailable.");
            return;
        }

        var actualBottomY = targetCamera.transform.position.y - targetCamera.orthographicSize;
        var isMatch = Mathf.Abs(expectedBottomY - actualBottomY) <= tolerance;
        GUI.Label(
            new Rect(30f, 68f, 570f, 22f),
            $"Player X: {player.position.x:F2}   Expected bottom: {expectedBottomY:F2}   Actual bottom: {actualBottomY:F2}");
        GUI.Label(
            new Rect(30f, 92f, 570f, 22f),
            isMatch ? "Status: MATCH" : $"Status: MISMATCH (tolerance {tolerance:F3})");
    }
}
