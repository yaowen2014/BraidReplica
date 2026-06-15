using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider2D), typeof(Rigidbody2D), typeof(SolidObstacleMarker))]
public sealed class SolidMovingPlatform : MonoBehaviour, IMovingSupportSurface2D
{
    public enum MovementAxis
    {
        Horizontal = 0,
        Vertical = 1
    }

    public enum HorizontalDirection
    {
        Left = -1,
        Right = 1
    }

    public enum VerticalDirection
    {
        Down = -1,
        Up = 1
    }

    public enum MovementDirection
    {
        Left = 0,
        Right = 1,
        Down = 2,
        Up = 3
    }

    private const float ObstacleCastPadding = 0.01f;

    [SerializeField] private MovementAxis movementAxis = MovementAxis.Horizontal;
    [SerializeField] private HorizontalDirection defaultHorizontalDirection = HorizontalDirection.Right;
    [SerializeField] private VerticalDirection defaultVerticalDirection = VerticalDirection.Up;
    [SerializeField, Min(0f)] private float moveSpeed = 2.5f;

    private Rigidbody2D body;
    private BoxCollider2D bodyCollider;
    private readonly RaycastHit2D[] obstacleHits = new RaycastHit2D[8];
    private bool referencesInitialized;
    private bool isMoving;
    private MovementDirection currentDirection;
    private Vector2 currentVelocity;

    public bool IsActiveSupportSurface => enabled && isActiveAndEnabled && bodyCollider != null && bodyCollider.enabled;
    public Vector2 CurrentVelocity => IsActiveSupportSurface ? currentVelocity : Vector2.zero;
    public MovementAxis Axis => movementAxis;
    public float MoveSpeed => moveSpeed;
    public bool IsMoving => isMoving;
    public HorizontalDirection DefaultHorizontalDirection => defaultHorizontalDirection;
    public VerticalDirection DefaultVerticalDirection => defaultVerticalDirection;
    public MovementDirection CurrentDirection => currentDirection;

    private void Awake()
    {
        EnsureReferences();
        ResetToDefaultDirectionAndStart();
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

        MoveInCurrentDirection();
    }

    private void OnEnable()
    {
        ResetToDefaultDirectionAndStart();
    }

    public void SetDirection(MovementDirection direction)
    {
        EnsureReferences();
        currentDirection = NormalizeDirection(direction);
        isMoving = true;
    }

    public void ReverseDirection()
    {
        SetDirection(GetOppositeDirection(currentDirection));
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

    private void ResetToDefaultDirectionAndStart()
    {
        EnsureReferences();
        currentDirection = GetConfiguredDefaultDirection();
        isMoving = true;
        currentVelocity = Vector2.zero;
    }

    private void ApplyStoppedState()
    {
        isMoving = false;
        currentVelocity = Vector2.zero;
        if (body != null)
        {
            body.linearVelocity = Vector2.zero;
            body.angularVelocity = 0f;
        }
    }

    private void MoveInCurrentDirection()
    {
        var direction = GetDirectionVector(currentDirection);
        var stepDistance = moveSpeed * Time.fixedDeltaTime;
        if (stepDistance <= 0f)
        {
            ApplyStoppedState();
            return;
        }

        var moveDistance = GetAvailableMoveDistance(direction, stepDistance);
        var currentPosition = body.position;
        var nextPosition = currentPosition + direction * moveDistance;
        currentVelocity = (nextPosition - currentPosition) / Time.fixedDeltaTime;
        body.MovePosition(nextPosition);

        if (moveDistance < stepDistance - 0.0001f)
        {
            ApplyStoppedState();
        }
    }

    private float GetAvailableMoveDistance(Vector2 direction, float requestedDistance)
    {
        if (bodyCollider == null)
        {
            return 0f;
        }

        var filter = new ContactFilter2D
        {
            useTriggers = false
        };

        var hitCount = bodyCollider.Cast(direction, filter, obstacleHits, requestedDistance + ObstacleCastPadding);
        var nearestDistance = requestedDistance;
        for (var i = 0; i < hitCount; i++)
        {
            var hit = obstacleHits[i];
            if (!IsBlockingObstacle(hit.collider))
            {
                continue;
            }

            nearestDistance = Mathf.Min(nearestDistance, Mathf.Max(0f, hit.distance - ObstacleCastPadding));
        }

        return nearestDistance;
    }

    private bool IsBlockingObstacle(Collider2D hitCollider)
    {
        if (hitCollider == null)
        {
            return false;
        }

        if (hitCollider.transform == transform || hitCollider.transform.IsChildOf(transform))
        {
            return false;
        }

        return hitCollider.GetComponentInParent<SolidObstacleMarker>() != null;
    }

    private MovementDirection NormalizeDirection(MovementDirection direction)
    {
        return movementAxis == MovementAxis.Horizontal
            ? (direction == MovementDirection.Left ? MovementDirection.Left : MovementDirection.Right)
            : (direction == MovementDirection.Down ? MovementDirection.Down : MovementDirection.Up);
    }

    private MovementDirection GetConfiguredDefaultDirection()
    {
        return movementAxis == MovementAxis.Horizontal
            ? (defaultHorizontalDirection == HorizontalDirection.Left ? MovementDirection.Left : MovementDirection.Right)
            : (defaultVerticalDirection == VerticalDirection.Down ? MovementDirection.Down : MovementDirection.Up);
    }

    private static MovementDirection GetOppositeDirection(MovementDirection direction)
    {
        return direction switch
        {
            MovementDirection.Left => MovementDirection.Right,
            MovementDirection.Right => MovementDirection.Left,
            MovementDirection.Down => MovementDirection.Up,
            _ => MovementDirection.Down
        };
    }

    private static Vector2 GetDirectionVector(MovementDirection direction)
    {
        return direction switch
        {
            MovementDirection.Left => Vector2.left,
            MovementDirection.Right => Vector2.right,
            MovementDirection.Down => Vector2.down,
            _ => Vector2.up
        };
    }

    private void OnValidate()
    {
        moveSpeed = Mathf.Max(0f, moveSpeed);

        if (!referencesInitialized)
        {
            return;
        }

        currentDirection = NormalizeDirection(currentDirection);
    }
}
