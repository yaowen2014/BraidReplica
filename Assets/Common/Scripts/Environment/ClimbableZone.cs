using UnityEngine;

[RequireComponent(typeof(BoxCollider2D))]
public sealed class ClimbableZone : MonoBehaviour
{
    public enum ClimbMovementMode
    {
        VerticalOnly,
        HorizontalAndVertical
    }

    public enum ClimbAttachMode
    {
        WhileInside,
        OnVerticalInput
    }

    [SerializeField] private ClimbMovementMode movementMode = ClimbMovementMode.VerticalOnly;
    [SerializeField] private ClimbAttachMode attachMode = ClimbAttachMode.OnVerticalInput;
    [SerializeField, Min(0.1f)] private float verticalClimbSpeed = 4f;
    [SerializeField, Min(0.1f)] private float horizontalClimbSpeed = 4f;
    [SerializeField, Min(0f)] private float detachHorizontalSpeed = 3f;

    private BoxCollider2D triggerCollider;

    public float DetachHorizontalSpeed => detachHorizontalSpeed;

    private void Awake()
    {
        EnsureTriggerCollider();
    }

    private void OnValidate()
    {
        EnsureTriggerCollider();
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        var player = other.GetComponent<PlayerController>();
        if (player != null)
        {
            LogClimbDebug(player, $"OnTriggerEnter playerBounds={other.bounds} zoneBounds={triggerCollider.bounds}");
            player.RegisterClimbZone(this);
        }
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        var player = other.GetComponent<PlayerController>();
        if (player != null)
        {
            LogClimbDebug(player, $"OnTriggerExit playerBounds={other.bounds} zoneBounds={triggerCollider.bounds}");
            player.UnregisterClimbZone(this);
        }
    }

    public bool ShouldAutoAttach(float horizontalInput, float verticalInput)
    {
        var result = attachMode switch
        {
            ClimbAttachMode.WhileInside => true,
            ClimbAttachMode.OnVerticalInput => Mathf.Abs(verticalInput) > 0.01f,
            _ => false
        };

        LogClimbDebug(
            $"ShouldAutoAttach attachMode={attachMode} h={horizontalInput:F2} v={verticalInput:F2} result={result}");
        return result;
    }

    public bool ShouldDetachFromHorizontalInput(float horizontalInput)
    {
        var result = movementMode == ClimbMovementMode.VerticalOnly && Mathf.Abs(horizontalInput) > 0.01f;
        LogClimbDebug(
            $"ShouldDetachFromHorizontalInput movementMode={movementMode} h={horizontalInput:F2} result={result}");
        return result;
    }

    public Vector2 GetClimbVelocity(float horizontalInput, float verticalInput)
    {
        var xVelocity = movementMode == ClimbMovementMode.HorizontalAndVertical
            ? horizontalInput * horizontalClimbSpeed
            : 0f;
        return new Vector2(xVelocity, verticalInput * verticalClimbSpeed);
    }

    public int GetBoundaryDetachDirection(Bounds playerBounds)
    {
        if (movementMode != ClimbMovementMode.HorizontalAndVertical || triggerCollider == null)
        {
            return 0;
        }

        var zoneBounds = triggerCollider.bounds;
        if (playerBounds.min.x < zoneBounds.min.x)
        {
            return -1;
        }

        if (playerBounds.max.x > zoneBounds.max.x)
        {
            return 1;
        }

        return 0;
    }

    private void EnsureTriggerCollider()
    {
        if (triggerCollider == null)
        {
            triggerCollider = GetComponent<BoxCollider2D>();
        }

        if (triggerCollider != null)
        {
            triggerCollider.isTrigger = true;
        }
    }

    private void LogClimbDebug(PlayerController player, string message)
    {
        if (player == null || !player.EnableClimbDebug)
        {
            return;
        }

        Debug.Log($"[ClimbDebug][Zone:{name}] {message}", this);
    }

    private void LogClimbDebug(string message)
    {
        var player = Object.FindFirstObjectByType<PlayerController>();
        if (player == null || !player.EnableClimbDebug)
        {
            return;
        }

        Debug.Log($"[ClimbDebug][Zone:{name}] {message}", this);
    }
}
