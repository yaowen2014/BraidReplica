using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider2D), typeof(Rigidbody2D), typeof(SolidObstacleMarker))]
public sealed class SolidMovingPlatform : MonoBehaviour, IMovingSupportSurface2D
{
    public enum HorizontalDirection
    {
        Left = -1,
        Right = 1
    }

    [SerializeField] private float leftEndpointX = -4f;
    [SerializeField] private float rightEndpointX = 4f;
    [SerializeField, Min(0f)] private float moveSpeed = 2.5f;

    private Rigidbody2D body;
    private BoxCollider2D bodyCollider;
    private bool referencesInitialized;
    private bool isMoving;
    private HorizontalDirection targetDirection = HorizontalDirection.Right;
    private Vector2 currentVelocity;

    public bool IsActiveSupportSurface => enabled && isActiveAndEnabled && bodyCollider != null && bodyCollider.enabled;
    public Vector2 CurrentVelocity => IsActiveSupportSurface ? currentVelocity : Vector2.zero;
    public float LeftEndpointX => leftEndpointX;
    public float RightEndpointX => rightEndpointX;
    public float MoveSpeed => moveSpeed;
    public bool IsMoving => isMoving;
    public HorizontalDirection TargetDirection => targetDirection;

    private void Awake()
    {
        EnsureReferences();
        SnapIntoEndpointRange();
        ApplyStoppedState();
    }

    private void FixedUpdate()
    {
        EnsureReferences();
        var manager = TimeRewindManager.Instance;
        if (manager != null && manager.IsTimeControlActive)
        {
            ApplyStoppedState();
            return;
        }

        if (!isMoving || body == null)
        {
            ApplyStoppedState();
            return;
        }

        var currentPosition = body.position;
        var targetX = GetTargetX(targetDirection);
        var nextX = Mathf.MoveTowards(currentPosition.x, targetX, moveSpeed * Time.fixedDeltaTime);
        currentVelocity = new Vector2((nextX - currentPosition.x) / Time.fixedDeltaTime, 0f);
        body.MovePosition(new Vector2(nextX, currentPosition.y));

        if (Mathf.Abs(nextX - targetX) <= 0.0001f)
        {
            isMoving = false;
        }
    }

    public void MoveToLeftEndpoint()
    {
        SetTargetDirection(HorizontalDirection.Left);
    }

    public void MoveToRightEndpoint()
    {
        SetTargetDirection(HorizontalDirection.Right);
    }

    public void SetTargetDirection(HorizontalDirection direction)
    {
        EnsureReferences();
        targetDirection = direction;

        var currentX = body != null ? body.position.x : transform.position.x;
        var targetX = GetTargetX(direction);
        if (Mathf.Abs(currentX - targetX) <= 0.0001f)
        {
            SnapToX(targetX);
            ApplyStoppedState();
            return;
        }

        isMoving = true;
    }

    private void EnsureReferences()
    {
        if (referencesInitialized)
        {
            return;
        }

        body = GetComponent<Rigidbody2D>();
        bodyCollider = GetComponent<BoxCollider2D>();
        referencesInitialized = true;
    }

    private void SnapIntoEndpointRange()
    {
        var currentX = transform.position.x;
        var clampedX = Mathf.Clamp(currentX, leftEndpointX, rightEndpointX);
        if (Mathf.Abs(clampedX - currentX) > 0.0001f)
        {
            Debug.LogError(
                $"[SolidMovingPlatform] Platform '{name}' initial position x={currentX:F3} is outside the configured endpoint range " +
                $"[{leftEndpointX:F3}, {rightEndpointX:F3}]. Clamping to {clampedX:F3}.");
        }

        SnapToX(clampedX);
    }

    private void SnapToX(float targetX)
    {
        var position = new Vector2(targetX, transform.position.y);
        transform.position = position;
        if (body != null)
        {
            body.position = position;
        }
    }

    private void ApplyStoppedState()
    {
        currentVelocity = Vector2.zero;
        if (body != null)
        {
            body.linearVelocity = Vector2.zero;
            body.angularVelocity = 0f;
        }
    }

    private float GetTargetX(HorizontalDirection direction)
    {
        return direction == HorizontalDirection.Left ? leftEndpointX : rightEndpointX;
    }

    private void OnValidate()
    {
        if (rightEndpointX < leftEndpointX)
        {
            rightEndpointX = leftEndpointX;
        }

        moveSpeed = Mathf.Max(0f, moveSpeed);
    }
}
