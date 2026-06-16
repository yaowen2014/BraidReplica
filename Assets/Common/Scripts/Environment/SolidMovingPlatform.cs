using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider2D), typeof(Rigidbody2D), typeof(SolidObstacleMarker))]
public sealed class SolidMovingPlatform : MonoBehaviour, IMovingSupportSurface2D, IRewindable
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

    private struct Snapshot
    {
        public Vector2 Position;
        public MovementDirection CurrentDirection;
        public Vector2 CurrentVelocity;
        public Vector2 BodyLinearVelocity;
        public float BodyAngularVelocity;
        public bool IsMoving;
        public bool BodySimulated;
        public bool ColliderEnabled;
    }

    private const float ObstacleCastPadding = 0.01f;

    [SerializeField] private MovementAxis movementAxis = MovementAxis.Horizontal;
    [SerializeField] private HorizontalDirection defaultHorizontalDirection = HorizontalDirection.Right;
    [SerializeField] private VerticalDirection defaultVerticalDirection = VerticalDirection.Up;
    [SerializeField, Min(0f)] private float moveSpeed = 2.5f;

    private RewindBuffer<Snapshot> buffer;
    private Rigidbody2D body;
    private BoxCollider2D bodyCollider;
    private readonly RaycastHit2D[] obstacleHits = new RaycastHit2D[8];
    private bool referencesInitialized;
    private bool isMoving;
    private bool registeredWithManager;
    private bool rewindEndSimulatedState;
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
        TryInitializeRewind();
        EnsureReferences();
        ResetToDefaultDirectionAndStart();
        SyncIgnoreTimeRewindBinding();
    }

    private void OnEnable()
    {
        TryInitializeRewind();
        ResetToDefaultDirectionAndStart();
        SyncIgnoreTimeRewindBinding();
    }

    private void OnDisable()
    {
        if (registeredWithManager && TimeRewindManager.Instance != null)
        {
            TimeRewindManager.Instance.Unregister(this);
        }

        registeredWithManager = false;
    }

    private void FixedUpdate()
    {
        TryInitializeRewind();
        EnsureReferences();
        var manager = TimeRewindManager.Instance;
        if (manager != null && !manager.ShouldAdvanceWorldSimulation(this))
        {
            ApplyTimeControlPauseState();
            return;
        }

        if (body != null && !body.simulated && rewindEndSimulatedState)
        {
            body.simulated = true;
        }

        if (!isMoving || body == null)
        {
            ApplyBodyStopState();
            return;
        }

        MoveInCurrentDirection();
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
        if (body != null)
        {
            rewindEndSimulatedState = body.simulated;
        }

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
        ApplyBodyStopState();
    }

    private void ApplyBodyStopState()
    {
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

    public void CaptureSnapshot()
    {
        TryInitializeRewind();
        EnsureReferences();
        if (buffer == null)
        {
            return;
        }

        buffer.Push(new Snapshot
        {
            Position = body != null ? body.position : (Vector2)transform.position,
            CurrentDirection = currentDirection,
            CurrentVelocity = currentVelocity,
            BodyLinearVelocity = body != null ? body.linearVelocity : Vector2.zero,
            BodyAngularVelocity = body != null ? body.angularVelocity : 0f,
            IsMoving = isMoving,
            BodySimulated = body != null && body.simulated,
            ColliderEnabled = bodyCollider != null && bodyCollider.enabled
        });
    }

    public void StepBackward()
    {
        EnsureReferences();
        if (buffer == null || !buffer.TryStepBackward(out var snapshot))
        {
            return;
        }

        ApplySnapshot(snapshot);
    }

    public void StepForward()
    {
        EnsureReferences();
        if (buffer == null || !buffer.TryStepForward(out var snapshot))
        {
            return;
        }

        ApplySnapshot(snapshot);
    }

    public void OnRewindStart()
    {
        EnsureReferences();
        ApplyTimeControlPauseState();
    }

    public void OnRewindEnd()
    {
        EnsureReferences();
        var manager = TimeRewindManager.Instance;
        if (body != null)
        {
            body.simulated = rewindEndSimulatedState &&
                bodyCollider != null &&
                bodyCollider.enabled &&
                (manager == null || manager.ShouldAdvanceWorldSimulation(this));
        }

        if (!isMoving)
        {
            ApplyBodyStopState();
        }
    }

    private void ApplySnapshot(in Snapshot snapshot)
    {
        var targetPosition = snapshot.Position;
        transform.position = targetPosition;
        currentDirection = NormalizeDirection(snapshot.CurrentDirection);
        currentVelocity = snapshot.CurrentVelocity;
        isMoving = snapshot.IsMoving;
        rewindEndSimulatedState = snapshot.BodySimulated;

        if (body != null)
        {
            body.position = targetPosition;
            body.linearVelocity = snapshot.BodyLinearVelocity;
            body.angularVelocity = snapshot.BodyAngularVelocity;
            body.simulated = false;
        }

        if (bodyCollider != null)
        {
            bodyCollider.enabled = snapshot.ColliderEnabled;
        }
    }

    private void ApplyTimeControlPauseState()
    {
        if (body == null)
        {
            return;
        }

        body.linearVelocity = Vector2.zero;
        body.angularVelocity = 0f;
        body.simulated = false;
    }

    private void EnsureBuffer()
    {
        if (buffer != null)
        {
            return;
        }

        var manager = TimeRewindManager.Instance;
        if (manager != null)
        {
            buffer = new RewindBuffer<Snapshot>(manager.BufferCapacity);
        }
    }

    private void TryInitializeRewind()
    {
        var manager = TimeRewindManager.Instance;
        if (manager == null)
        {
            return;
        }

        if (!registeredWithManager)
        {
            manager.Register(this);
            registeredWithManager = true;
        }

        EnsureBuffer();
    }

    private void SyncIgnoreTimeRewindBinding()
    {
        IgnoreTimeRewindInheritanceUtility.ApplyForMovingPlatform(this);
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
        SyncIgnoreTimeRewindBinding();

        if (!referencesInitialized)
        {
            return;
        }

        currentDirection = NormalizeDirection(currentDirection);
    }
}
