using UnityEngine;

/// <summary>
/// Freezes the world once the dead player is about to fall out of the bottom of the screen.
/// The camera stops following on death (see CameraFollowPlayer2D / CameraRegionController),
/// and the player's body collider is switched off (see PlayerController), so the corpse keeps
/// falling and the moment it is about to leave the view is a stable trigger.
/// </summary>
[DefaultExecutionOrder(-950)]
[DisallowMultipleComponent]
public sealed class PlayerDeathWorldFreezeController : MonoBehaviour
{
    [SerializeField] private PlayerController player;

    [Tooltip("相机引用；留空时回退 Camera.main。")]
    [SerializeField] private Camera gameplayCamera;

    [Tooltip("玩家下边缘距屏幕下边缘的视口比例（0.02 = 屏高的 2%）以内时冻结。")]
    [SerializeField, Range(0f, 0.5f)] private float bottomEdgeMargin = 0.02f;

    private SpriteRenderer cachedSpriteRenderer;

    public float BottomEdgeMargin => bottomEdgeMargin;

    private void Awake()
    {
        TryResolvePlayer();
        ResolveCamera();
    }

    private void OnEnable()
    {
        TryResolvePlayer();
    }

    private void OnDisable()
    {
        ResetFreezeState();
    }

    private void OnDestroy()
    {
        ResetFreezeState();
    }

    private void OnValidate()
    {
        bottomEdgeMargin = Mathf.Clamp(bottomEdgeMargin, 0f, 0.5f);
    }

    private void Update()
    {
        var manager = TimeRewindManager.Instance;
        if (manager == null)
        {
            return;
        }

        if (!TryResolvePlayer())
        {
            ResetFreezeState();
            return;
        }

        if (!player.IsDead)
        {
            ResetFreezeState();
            return;
        }

        if (manager.IsRewinding || manager.IsDeathFreezeActive)
        {
            return;
        }

        if (IsPlayerBottomEdgeAboutToLeaveScreen())
        {
            manager.SetDeathFreezeActive(true);
        }
    }

    /// <summary>
    /// True when the player's bottom edge has come within <see cref="bottomEdgeMargin"/> of the
    /// bottom of the camera view (viewport units, so the check is resolution and aspect agnostic).
    /// </summary>
    public bool IsPlayerBottomEdgeAboutToLeaveScreen()
    {
        var camera = ResolveCamera();
        if (camera == null || player == null || !TryGetPlayerBottomY(out var bottomY))
        {
            return false;
        }

        var worldPoint = new Vector3(player.transform.position.x, bottomY, player.transform.position.z);
        var viewport = camera.WorldToViewportPoint(worldPoint);
        if (viewport.z < 0f)
        {
            // Behind the camera: the viewport maths is meaningless there.
            return false;
        }

        return viewport.y <= bottomEdgeMargin;
    }

    private Camera ResolveCamera()
    {
        if (gameplayCamera != null)
        {
            return gameplayCamera;
        }

        gameplayCamera = Camera.main;
        return gameplayCamera;
    }

    private bool TryGetPlayerBottomY(out float bottomY)
    {
        bottomY = 0f;
        if (player == null)
        {
            return false;
        }

        // Prefer the gameplay body collider; it stays readable after death disables it.
        foreach (var collider in player.GetComponentsInChildren<Collider2D>(true))
        {
            if (collider == null || !player.IsBodyCollider(collider))
            {
                continue;
            }

            var bounds = collider.bounds;
            if (bounds.size.y > 0.0001f)
            {
                bottomY = bounds.min.y;
                return true;
            }
        }

        if (cachedSpriteRenderer == null)
        {
            cachedSpriteRenderer = player.GetComponentInChildren<SpriteRenderer>(true);
        }

        if (cachedSpriteRenderer != null)
        {
            bottomY = cachedSpriteRenderer.bounds.min.y;
            return true;
        }

        bottomY = player.transform.position.y;
        return true;
    }

    private bool TryResolvePlayer()
    {
        if (player != null)
        {
            return true;
        }

        var playerObject = GameObject.Find("Player");
        if (playerObject != null)
        {
            player = playerObject.GetComponent<PlayerController>();
        }

        if (player == null)
        {
            player = FindFirstObjectByType<PlayerController>();
        }

        return player != null;
    }

    private void ResetFreezeState()
    {
        var manager = TimeRewindManager.Instance;
        if (manager != null)
        {
            manager.SetDeathFreezeActive(false);
        }
    }
}
