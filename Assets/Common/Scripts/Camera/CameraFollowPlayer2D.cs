using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Camera))]
public sealed class CameraFollowPlayer2D : MonoBehaviour
{
    [SerializeField] private Transform target;
    [SerializeField] private float leftBoundaryX = -10f;
    [SerializeField] private float rightBoundaryX = 10f;

    private Camera cachedCamera;
    private float fixedY;
    private float fixedZ;
    private PlayerController targetPlayer;

    private void Awake()
    {
        cachedCamera = GetComponent<Camera>();
        fixedY = transform.position.y;
        fixedZ = transform.position.z;
    }

    private void LateUpdate()
    {
        if (target == null)
        {
            TryResolveTarget();
            if (target == null)
            {
                return;
            }
        }

        if (cachedCamera == null)
        {
            cachedCamera = GetComponent<Camera>();
        }

        if (targetPlayer == null || targetPlayer.transform != target)
        {
            targetPlayer = target != null ? target.GetComponent<PlayerController>() : null;
        }

        if (targetPlayer != null && targetPlayer.IsDead)
        {
            return;
        }

        var desiredX = target.position.x;
        var halfWidth = GetHalfViewWidth();
        var minCenterX = leftBoundaryX + halfWidth;
        var maxCenterX = rightBoundaryX - halfWidth;

        var nextX = minCenterX > maxCenterX
            ? (leftBoundaryX + rightBoundaryX) * 0.5f
            : Mathf.Clamp(desiredX, minCenterX, maxCenterX);

        transform.position = new Vector3(nextX, fixedY, fixedZ);
    }

    private void OnValidate()
    {
        if (rightBoundaryX < leftBoundaryX)
        {
            rightBoundaryX = leftBoundaryX;
        }
    }

    private void TryResolveTarget()
    {
        var player = GameObject.Find("Player");
        if (player != null)
        {
            target = player.transform;
        }
    }

    private float GetHalfViewWidth()
    {
        if (cachedCamera == null)
        {
            return 0f;
        }

        if (!cachedCamera.orthographic)
        {
            return 0f;
        }

        return cachedCamera.orthographicSize * cachedCamera.aspect;
    }
}
