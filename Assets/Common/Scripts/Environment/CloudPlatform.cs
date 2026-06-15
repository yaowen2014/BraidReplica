using UnityEngine;

[RequireComponent(typeof(Collider2D), typeof(Rigidbody2D))]
public sealed class CloudPlatform : MonoBehaviour, IRewindable, IMovingSupportSurface2D
{
    private struct Snapshot
    {
        public Vector3 Position;
        public Quaternion Rotation;
        public Vector2 LinearVelocity;
        public float AngularVelocity;
        public float GenerationElapsedSeconds;
        public float LifetimeElapsedSeconds;
        public bool IsLifecyclePresent;
        public bool Simulated;
    }

    [SerializeField] private Vector2 initialMoveDirection = Vector2.right;
    [SerializeField, Min(0.01f)] private float initialVisibleLength = 1f;
    [SerializeField, Min(0.01f)] private float fullVisibleLength = 3f;
    [SerializeField, Min(0.01f)] private float generationDurationSeconds = 0.4f;
    [SerializeField, Min(0f)] private float moveSpeed = 3f;
    [SerializeField, Min(0f)] private float lifetimeSeconds = 5f;
    [SerializeField] private bool destroyOnSolidObstacle = true;
    [SerializeField] private bool destroyOutOfBounds;
    [SerializeField] private float boundsMinX = -20f;
    [SerializeField] private float boundsMaxX = 20f;
    [SerializeField, Min(0.01f)] private float obstacleCheckDistance = 0.05f;
    [SerializeField] private SpriteRenderer spriteRenderer;
    [SerializeField] private EdgeCollider2D edgeCollider;

    private readonly RaycastHit2D[] obstacleHits = new RaycastHit2D[8];

    private Rigidbody2D body;
    private Collider2D bodyCollider;
    private RewindBuffer<Snapshot> buffer;
    private bool isSpawnedInTimeline = true;
    private bool isLifecyclePresent = true;
    private bool rewindEndSimulatedState;
    private bool referencesInitialized;
    private float generationElapsedSeconds;
    private float lifetimeElapsedSeconds;
    private Vector2 moveDirection = Vector2.right;

    public bool IsSpawnedInTimeline => isSpawnedInTimeline;
    public bool IsActiveInTimeline => isSpawnedInTimeline && isLifecyclePresent;
    public bool IsActiveSupportSurface => IsActiveInTimeline;
    public bool IsGenerating => IsActiveInTimeline && generationElapsedSeconds < generationDurationSeconds;
    public bool IsFullyGenerated => IsActiveInTimeline && !IsGenerating;
    public float CurrentVisibleLength => !IsActiveInTimeline
        ? 0f
        : Mathf.Lerp(initialVisibleLength, fullVisibleLength, GetGenerationProgress());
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

        if (manager != null && !manager.ShouldAdvanceWorldSimulation(this))
        {
            ApplyTimeControlPauseState();
            return;
        }

        if (!IsActiveInTimeline)
        {
            ApplyTimeControlPauseState();
            return;
        }

        if (!body.simulated)
        {
            ApplyRuntimeState();
        }

        AdvanceGeneration();
        ApplyVisualState();

        if (destroyOnSolidObstacle && WillHitSolidObstacle())
        {
            DeactivateLifecycle();
            return;
        }

        body.linearVelocity = CurrentVelocity;
        body.angularVelocity = 0f;

        if (!IsFullyGenerated)
        {
            return;
        }

        lifetimeElapsedSeconds += Time.fixedDeltaTime;
        if (lifetimeSeconds > 0f && lifetimeElapsedSeconds >= lifetimeSeconds)
        {
            DeactivateLifecycle();
            return;
        }

        if (destroyOutOfBounds && (transform.position.x < boundsMinX || transform.position.x > boundsMaxX))
        {
            DeactivateLifecycle();
            return;
        }

        body.linearVelocity = CurrentVelocity;
        body.angularVelocity = 0f;
    }

    public void Initialize(Vector2 direction, float speed, float lifetime)
    {
        EnsureReferences();
        moveDirection = direction.x < 0f ? Vector2.left : Vector2.right;
        moveSpeed = Mathf.Max(0f, speed);
        lifetimeSeconds = Mathf.Max(0f, lifetime);
        generationElapsedSeconds = 0f;
        lifetimeElapsedSeconds = 0f;
        isSpawnedInTimeline = true;
        isLifecyclePresent = true;
        body.linearVelocity = Vector2.zero;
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
            GenerationElapsedSeconds = generationElapsedSeconds,
            LifetimeElapsedSeconds = lifetimeElapsedSeconds,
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
        ApplyTimeControlPauseState();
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
        generationElapsedSeconds = snapshot.GenerationElapsedSeconds;
        lifetimeElapsedSeconds = snapshot.LifetimeElapsedSeconds;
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

        ApplyVisualState();

        var manager = TimeRewindManager.Instance;
        body.simulated = shouldBeActive &&
            rewindEndSimulatedState &&
            (manager == null || manager.ShouldAdvanceWorldSimulation(this));
    }

    private bool WillHitSolidObstacle()
    {
        if (bodyCollider == null || CurrentVisibleLength <= 0f)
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
            if (!IsSolidObstacle(hitCollider))
            {
                continue;
            }

            return true;
        }

        return false;
    }

    private void AdvanceGeneration()
    {
        if (IsFullyGenerated)
        {
            generationElapsedSeconds = generationDurationSeconds;
            return;
        }

        generationElapsedSeconds = Mathf.Min(
            generationDurationSeconds,
            generationElapsedSeconds + Time.fixedDeltaTime);
    }

    private void ApplyVisualState()
    {
        var visibleLength = CurrentVisibleLength;
        if (spriteRenderer != null)
        {
            spriteRenderer.drawMode = SpriteDrawMode.Tiled;
            spriteRenderer.size = new Vector2(Mathf.Max(0f, visibleLength), 1f);
            spriteRenderer.transform.localPosition = new Vector3(GetVisualCenterX(visibleLength), 0f, 0f);
        }

        if (edgeCollider != null)
        {
            edgeCollider.points = new[]
            {
                new Vector2(GetVisibleStartX(visibleLength), 0.5f),
                new Vector2(GetVisibleEndX(visibleLength), 0.5f)
            };
        }
    }

    private static bool IsSolidObstacle(Collider2D hitCollider)
    {
        if (hitCollider == null)
        {
            return false;
        }

        return hitCollider.GetComponentInParent<SolidObstacleMarker>() != null;
    }

    private int GetHorizontalSign()
    {
        return moveDirection.x < 0f ? -1 : 1;
    }

    private float GetGenerationProgress()
    {
        if (generationDurationSeconds <= 0f)
        {
            return 1f;
        }

        return Mathf.Clamp01(generationElapsedSeconds / generationDurationSeconds);
    }

    private float GetVisibleStartX(float visibleLength)
    {
        return GetHorizontalSign() > 0 ? -visibleLength : 0f;
    }

    private float GetVisibleEndX(float visibleLength)
    {
        return GetHorizontalSign() > 0 ? 0f : visibleLength;
    }

    private float GetVisualCenterX(float visibleLength)
    {
        return (GetVisibleStartX(visibleLength) + GetVisibleEndX(visibleLength)) * 0.5f;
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

        if (edgeCollider == null)
        {
            edgeCollider = GetComponent<EdgeCollider2D>();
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
        initialVisibleLength = Mathf.Max(0.01f, initialVisibleLength);
        fullVisibleLength = Mathf.Max(initialVisibleLength, fullVisibleLength);
        generationDurationSeconds = Mathf.Max(0.01f, generationDurationSeconds);
        moveSpeed = Mathf.Max(0f, moveSpeed);
        lifetimeSeconds = Mathf.Max(0f, lifetimeSeconds);
        obstacleCheckDistance = Mathf.Max(0.01f, obstacleCheckDistance);
        NormalizeDirection();
        ApplyVisualState();
    }
}
