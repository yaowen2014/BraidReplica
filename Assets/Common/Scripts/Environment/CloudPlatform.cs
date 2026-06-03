using UnityEngine;

[RequireComponent(typeof(Collider2D), typeof(Rigidbody2D))]
public sealed class CloudPlatform : MonoBehaviour, IRewindable
{
    private struct Snapshot
    {
        public Vector3 Position;
        public Quaternion Rotation;
        public Vector2 LinearVelocity;
        public float AngularVelocity;
        public float AgeSeconds;
        public bool IsLifecyclePresent;
        public bool Simulated;
    }

    [SerializeField] private Vector2 initialMoveDirection = Vector2.right;
    [SerializeField, Min(0f)] private float moveSpeed = 3f;
    [SerializeField, Min(0f)] private float lifetimeSeconds = 5f;
    [SerializeField] private bool destroyOnSolidObstacle = true;
    [SerializeField] private bool destroyOutOfBounds;
    [SerializeField] private float boundsMinX = -20f;
    [SerializeField] private float boundsMaxX = 20f;
    [SerializeField, Min(0.01f)] private float obstacleCheckDistance = 0.05f;
    [SerializeField] private SpriteRenderer spriteRenderer;

    private readonly RaycastHit2D[] obstacleHits = new RaycastHit2D[8];

    private Rigidbody2D body;
    private Collider2D bodyCollider;
    private RewindBuffer<Snapshot> buffer;
    private bool isSpawnedInTimeline = true;
    private bool isLifecyclePresent = true;
    private bool rewindEndSimulatedState;
    private bool referencesInitialized;
    private float ageSeconds;
    private Vector2 moveDirection = Vector2.right;

    public bool IsSpawnedInTimeline => isSpawnedInTimeline;
    public bool IsActiveInTimeline => isSpawnedInTimeline && isLifecyclePresent;
    public Vector2 CurrentVelocity => IsActiveInTimeline
        ? new Vector2(GetHorizontalSign() * moveSpeed, 0f)
        : Vector2.zero;

    private void Awake()
    {
        EnsureReferences();
        NormalizeDirection();
        EnsureBuffer();
        ApplyRuntimeState();
    }

    private void OnEnable()
    {
        EnsureReferences();
        var manager = TimeRewindManager.Instance;
        if (manager != null)
        {
            manager.Register(this);
            EnsureBuffer();
        }
    }

    private void OnDisable()
    {
        if (TimeRewindManager.Instance != null)
        {
            TimeRewindManager.Instance.Unregister(this);
        }
    }

    private void FixedUpdate()
    {
        EnsureReferences();
        var manager = TimeRewindManager.Instance;
        if (manager != null && manager.IsRewindingFor(this))
        {
            return;
        }

        if (!IsActiveInTimeline)
        {
            return;
        }

        if (destroyOnSolidObstacle && WillHitSolidObstacle())
        {
            DeactivateLifecycle();
            return;
        }

        ageSeconds += Time.fixedDeltaTime;
        if (lifetimeSeconds > 0f && ageSeconds >= lifetimeSeconds)
        {
            DeactivateLifecycle();
            return;
        }

        if (destroyOutOfBounds && (transform.position.x < boundsMinX || transform.position.x > boundsMaxX))
        {
            DeactivateLifecycle();
            return;
        }

        body.linearVelocity = new Vector2(GetHorizontalSign() * moveSpeed, 0f);
        body.angularVelocity = 0f;
    }

    public void Initialize(Vector2 direction, float speed, float lifetime)
    {
        EnsureReferences();
        moveDirection = direction.x < 0f ? Vector2.left : Vector2.right;
        moveSpeed = Mathf.Max(0f, speed);
        lifetimeSeconds = Mathf.Max(0f, lifetime);
        ageSeconds = 0f;
        isSpawnedInTimeline = true;
        isLifecyclePresent = true;
        body.linearVelocity = new Vector2(GetHorizontalSign() * moveSpeed, 0f);
        body.angularVelocity = 0f;
        ApplyRuntimeState();
    }

    public void SetTimelinePresence(bool shouldBePresent)
    {
        EnsureReferences();
        isSpawnedInTimeline = shouldBePresent;
        ApplyRuntimeState();
    }

    public void CaptureSnapshot()
    {
        EnsureReferences();
        EnsureBuffer();
        if (buffer == null)
        {
            return;
        }

        buffer.Push(new Snapshot
        {
            Position = transform.position,
            Rotation = transform.rotation,
            LinearVelocity = body.linearVelocity,
            AngularVelocity = body.angularVelocity,
            AgeSeconds = ageSeconds,
            IsLifecyclePresent = isLifecyclePresent,
            Simulated = body.simulated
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
        body.linearVelocity = Vector2.zero;
        body.angularVelocity = 0f;
        body.simulated = false;
    }

    public void OnRewindEnd()
    {
        EnsureReferences();
        ApplyRuntimeState();
    }

    private void ApplySnapshot(in Snapshot snapshot)
    {
        transform.SetPositionAndRotation(snapshot.Position, snapshot.Rotation);
        body.linearVelocity = snapshot.LinearVelocity;
        body.angularVelocity = snapshot.AngularVelocity;
        ageSeconds = snapshot.AgeSeconds;
        isLifecyclePresent = snapshot.IsLifecyclePresent;
        rewindEndSimulatedState = snapshot.Simulated;
        ApplyRuntimeState();
    }

    private void DeactivateLifecycle()
    {
        if (!isLifecyclePresent)
        {
            return;
        }

        isLifecyclePresent = false;
        ApplyRuntimeState();
    }

    private void ApplyRuntimeState()
    {
        if (body == null || bodyCollider == null)
        {
            return;
        }

        var shouldBeActive = IsActiveInTimeline;
        if (!shouldBeActive)
        {
            body.linearVelocity = Vector2.zero;
            body.angularVelocity = 0f;
        }

        bodyCollider.enabled = shouldBeActive;
        if (spriteRenderer != null)
        {
            spriteRenderer.enabled = shouldBeActive;
        }

        var manager = TimeRewindManager.Instance;
        body.simulated = shouldBeActive &&
            rewindEndSimulatedState &&
            (manager == null || !manager.IsTimeControlActive);
    }

    private bool WillHitSolidObstacle()
    {
        if (bodyCollider == null || moveSpeed <= 0f)
        {
            return false;
        }

        var filter = new ContactFilter2D
        {
            useTriggers = false
        };

        var hitCount = bodyCollider.Cast(new Vector2(GetHorizontalSign(), 0f), filter, obstacleHits, obstacleCheckDistance);
        for (var i = 0; i < hitCount; i++)
        {
            var hitCollider = obstacleHits[i].collider;
            if (ShouldIgnoreObstacle(hitCollider))
            {
                continue;
            }

            return true;
        }

        return false;
    }

    private static bool ShouldIgnoreObstacle(Collider2D hitCollider)
    {
        if (hitCollider == null)
        {
            return true;
        }

        if (hitCollider.GetComponentInParent<CloudPlatform>() != null)
        {
            return true;
        }

        if (hitCollider.GetComponentInParent<PlayerController>() != null)
        {
            return true;
        }

        if (hitCollider.GetComponentInParent<EnemyPatrol>() != null)
        {
            return true;
        }

        return false;
    }

    private int GetHorizontalSign()
    {
        return moveDirection.x < 0f ? -1 : 1;
    }

    private void NormalizeDirection()
    {
        moveDirection = initialMoveDirection.x < 0f ? Vector2.left : Vector2.right;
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

    private void EnsureReferences()
    {
        if (referencesInitialized)
        {
            return;
        }

        if (body == null)
        {
            body = GetComponent<Rigidbody2D>();
        }

        if (bodyCollider == null)
        {
            bodyCollider = GetComponent<Collider2D>();
        }

        if (spriteRenderer == null)
        {
            spriteRenderer = GetComponentInChildren<SpriteRenderer>(true);
        }

        if (body != null)
        {
            rewindEndSimulatedState = body.simulated;
        }

        referencesInitialized = true;
    }

    private void OnValidate()
    {
        moveSpeed = Mathf.Max(0f, moveSpeed);
        lifetimeSeconds = Mathf.Max(0f, lifetimeSeconds);
        obstacleCheckDistance = Mathf.Max(0.01f, obstacleCheckDistance);
        NormalizeDirection();
    }
}
