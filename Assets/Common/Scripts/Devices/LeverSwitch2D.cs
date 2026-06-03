using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
[RequireComponent(typeof(Collider2D))]
public sealed class LeverSwitch2D : MonoBehaviour
{
    public enum LeverDirection
    {
        Left = -1,
        Right = 1
    }

    private const Key InteractionKey = Key.W;

    [SerializeField] private LeverDirection defaultDirection = LeverDirection.Left;
    [SerializeField] private SolidMovingPlatform boundPlatform;
    [SerializeField] private SpriteRenderer spriteRenderer;

    private Collider2D triggerCollider;
    private PlayerController overlappingPlayer;
    private LeverDirection currentDirection;
    private bool missingPlatformLogged;

    public LeverDirection CurrentDirection => currentDirection;

    private void Awake()
    {
        triggerCollider = GetComponent<Collider2D>();
        if (triggerCollider != null)
        {
            triggerCollider.isTrigger = true;
        }

        currentDirection = defaultDirection;
        ApplyVisualState();
    }

    private void OnEnable()
    {
        currentDirection = defaultDirection;
        ApplyVisualState();
    }

    private void Update()
    {
        if (overlappingPlayer == null)
        {
            return;
        }

        var manager = TimeRewindManager.Instance;
        if (manager != null && manager.IsTimeControlActive)
        {
            return;
        }

        var keyboard = Keyboard.current;
        if (keyboard?[InteractionKey]?.wasPressedThisFrame ?? false)
        {
            ToggleDirection();
        }
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        var player = other.GetComponent<PlayerController>();
        if (player != null)
        {
            overlappingPlayer = player;
        }
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        if (overlappingPlayer == null)
        {
            return;
        }

        var player = other.GetComponent<PlayerController>();
        if (player == overlappingPlayer)
        {
            overlappingPlayer = null;
        }
    }

    private void Reset()
    {
        var collider2D = GetComponent<Collider2D>();
        if (collider2D != null)
        {
            collider2D.isTrigger = true;
        }
    }

    private void ToggleDirection()
    {
        currentDirection = currentDirection == LeverDirection.Left ? LeverDirection.Right : LeverDirection.Left;
        ApplyVisualState();
        DispatchDirectionToPlatform();
    }

    private void DispatchDirectionToPlatform()
    {
        if (boundPlatform == null)
        {
            if (!missingPlatformLogged)
            {
                Debug.LogError($"[LeverSwitch2D] Lever '{name}' is missing a bound platform.");
                missingPlatformLogged = true;
            }

            return;
        }

        missingPlatformLogged = false;
        if (currentDirection == LeverDirection.Left)
        {
            boundPlatform.MoveToLeftEndpoint();
            return;
        }

        boundPlatform.MoveToRightEndpoint();
    }

    private void ApplyVisualState()
    {
        if (spriteRenderer == null)
        {
            return;
        }

        spriteRenderer.flipX = currentDirection == LeverDirection.Left;
    }
}
