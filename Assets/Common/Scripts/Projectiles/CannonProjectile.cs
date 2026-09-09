using UnityEngine;
using UnityEngine.Rendering;

[RequireComponent(typeof(Collider2D), typeof(Rigidbody2D))]
public sealed class CannonProjectile : MonoBehaviour, IRewindable
{
    private struct Snapshot
    {
        public Vector3 Position;
        public Quaternion Rotation;
        public Vector2 LinearVelocity;
        public float AngularVelocity;
        public bool IsSpawnedInTimeline;
        public bool IsLifecyclePresent;
        public bool Simulated;
        public bool IsCannonEjecting;
        public bool IsBehindBarrelVisual;
        public float EjectionElapsedTime;
        public Vector2 EjectionStartPosition;
        public Vector2 EjectionDirection;
        public float EjectionDistance;
        public float EjectionDuration;
        public float EjectionVisualClearanceDistance;
    }

    [SerializeField] private Vector2 initialDirection = Vector2.right;
    [SerializeField, Min(0f)] private float moveSpeed = 8f;
    [SerializeField] private SpriteRenderer spriteRenderer;
    [SerializeField] private Collider2D bodyCollider;
    [SerializeField] private Rigidbody2D body;

    private RewindBuffer<Snapshot> buffer;
    private SpriteRenderer[] visualRenderers;
    private Transform ownerRoot;
    private Vector2 moveDirection = Vector2.right;
    private bool isSpawnedInTimeline = true;
    private bool isLifecyclePresent = true;
    private bool referencesInitialized;
    private bool registeredWithManager;
    private bool rewindEndSimulatedState = true;
    private bool isCannonEjecting;
    private bool isBehindBarrelVisual;
    private float ejectionElapsedTime;
    private Vector2 ejectionStartPosition;
    private Vector2 ejectionDirection = Vector2.right;
    private float ejectionDistance;
    private float ejectionDuration;
    private float ejectionVisualClearanceDistance;
    private SpriteRenderer ejectionBarrelRenderer;
    private SortingGroup ejectionCannonSortingGroup;
    private readonly CannonEjectionVisualState ejectionVisualState = new();

    public bool IsSpawnedInTimeline => isSpawnedInTimeline;
    public bool IsActiveInTimeline => isSpawnedInTimeline && isLifecyclePresent;
    public Vector2 CurrentVelocity => IsActiveInTimeline ? moveDirection * moveSpeed : Vector2.zero;

    private void Awake()
    {
        EnsureReferences();
        NormalizeDirection();
        TryInitializeRewind();
        ApplyRuntimeState();
    }

    private void OnEnable()
    {
        EnsureReferences();
        TryInitializeRewind();
        ApplyRuntimeState();
    }

    private void OnDisable()
    {
        if (registeredWithManager && TimeRewindManager.Instance != null)
        {
            TimeRewindManager.Instance.Unregister(this);
        }

        registeredWithManager = false;
    }

    private void OnValidate()
    {
        moveSpeed = Mathf.Max(0f, moveSpeed);
        EnsureReferences();
        NormalizeDirection();
    }

    private void FixedUpdate()
    {
        EnsureReferences();
        TryInitializeRewind();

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

        if (isCannonEjecting)
        {
            AdvanceCannonEjection(Time.fixedDeltaTime);
            return;
        }

        if (!body.simulated)
        {
            ApplyRuntimeState();
        }

        body.linearVelocity = CurrentVelocity;
        body.angularVelocity = 0f;
        UpdateCannonEjectionVisualClearance();
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (isCannonEjecting || !IsActiveInTimeline || other == null || other == bodyCollider || ShouldIgnoreCollider(other))
        {
            return;
        }

        var manager = TimeRewindManager.Instance;
        var shouldAdvanceProjectileSimulation = manager == null || manager.ShouldAdvanceWorldSimulation(this);

        if (TryGetProjectile(other, out var otherProjectile))
        {
            if (!shouldAdvanceProjectileSimulation)
            {
                return;
            }

            if (otherProjectile == this || !otherProjectile.IsActiveInTimeline)
            {
                return;
            }

            DeactivateLifecycle();
            otherProjectile.DeactivateLifecycle();
            return;
        }

        if (IsSolidObstacle(other))
        {
            if (!shouldAdvanceProjectileSimulation)
            {
                return;
            }

            DeactivateLifecycle();
            return;
        }

        if (TryGetEnemy(other, out var enemy) && !enemy.IsDead)
        {
            if (!ShouldDamageTarget(enemy))
            {
                return;
            }

            enemy.Die();
            return;
        }

        if (TryGetPlayer(other, out var player) && !player.IsDead)
        {
            if (!ShouldDamageTarget(player))
            {
                return;
            }

            player.Die();
        }
    }

    public void Initialize(Transform ownerTransform, Vector2 direction, float speed)
    {
        EnsureReferences();
        ClearCannonEjectionState();
        ownerRoot = ownerTransform;
        moveDirection = NormalizeDirection(direction);
        moveSpeed = Mathf.Max(0f, speed);
        isSpawnedInTimeline = true;
        isLifecyclePresent = true;
        body.linearVelocity = CurrentVelocity;
        body.angularVelocity = 0f;
        transform.rotation = GetRotationForDirection(moveDirection);
        IgnoreOwnerCollisions();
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
        TryInitializeRewind();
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
            IsSpawnedInTimeline = isSpawnedInTimeline,
            IsLifecyclePresent = isLifecyclePresent,
            Simulated = body.simulated,
            IsCannonEjecting = isCannonEjecting,
            IsBehindBarrelVisual = isBehindBarrelVisual,
            EjectionElapsedTime = ejectionElapsedTime,
            EjectionStartPosition = ejectionStartPosition,
            EjectionDirection = ejectionDirection,
            EjectionDistance = ejectionDistance,
            EjectionDuration = ejectionDuration,
            EjectionVisualClearanceDistance = ejectionVisualClearanceDistance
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
        ApplyRuntimeState();
    }

    public void BeginCannonLaunch(
        Transform ownerTransform,
        Transform muzzleTransform,
        Vector2 direction,
        float speed,
        CannonEjectionSettings settings)
    {
        EnsureReferences();
        settings.Validate();
        ClearCannonEjectionState();

        ownerRoot = ownerTransform;
        moveDirection = NormalizeDirection(direction);
        moveSpeed = Mathf.Max(0f, speed);
        isSpawnedInTimeline = true;
        isLifecyclePresent = true;
        transform.rotation = GetRotationForDirection(moveDirection);
        IgnoreOwnerCollisions();

        if (!settings.IsEnabled || muzzleTransform == null)
        {
            if (muzzleTransform != null)
            {
                transform.position = muzzleTransform.position;
            }

            ApplyRuntimeState();
            body.linearVelocity = CurrentVelocity;
            body.angularVelocity = 0f;
            return;
        }

        ejectionDirection = moveDirection;
        ejectionDistance = settings.distance;
        ejectionDuration = settings.duration;
        ejectionVisualClearanceDistance = settings.visualClearanceDistance;
        ejectionStartPosition = CannonEjectionUtility.GetStartPosition(muzzleTransform.position, ejectionDirection, settings);
        ejectionElapsedTime = 0f;
        ejectionBarrelRenderer = CannonEjectionUtility.FindBarrelRenderer(muzzleTransform);
        ejectionCannonSortingGroup = CannonEjectionUtility.FindCannonSortingGroup(muzzleTransform);
        isCannonEjecting = true;
        isBehindBarrelVisual = true;
        transform.position = ejectionStartPosition;
        body.position = ejectionStartPosition;
        body.linearVelocity = Vector2.zero;
        body.angularVelocity = 0f;
        body.simulated = false;
        bodyCollider.enabled = false;
        ejectionVisualState.PlaceBehindBarrel(transform, ejectionCannonSortingGroup, ejectionBarrelRenderer);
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
        isSpawnedInTimeline = snapshot.IsSpawnedInTimeline;
        isLifecyclePresent = snapshot.IsLifecyclePresent;
        rewindEndSimulatedState = snapshot.Simulated;
        isCannonEjecting = snapshot.IsCannonEjecting;
        isBehindBarrelVisual = snapshot.IsBehindBarrelVisual;
        ejectionElapsedTime = snapshot.EjectionElapsedTime;
        ejectionStartPosition = snapshot.EjectionStartPosition;
        ejectionDirection = NormalizeDirection(snapshot.EjectionDirection);
        ejectionDistance = snapshot.EjectionDistance;
        ejectionDuration = snapshot.EjectionDuration;
        ejectionVisualClearanceDistance = snapshot.EjectionVisualClearanceDistance;
        if (snapshot.LinearVelocity.sqrMagnitude > 0.0001f)
        {
            moveDirection = snapshot.LinearVelocity.normalized;
        }

        ApplyRuntimeState();
        ApplyCannonEjectionVisualState();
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
        var shouldFreezeInRewind = ShouldFreezeInRewind();
        if (!shouldBeActive || shouldFreezeInRewind || isCannonEjecting)
        {
            body.linearVelocity = Vector2.zero;
            body.angularVelocity = 0f;
        }

        bodyCollider.enabled = shouldBeActive && !isCannonEjecting;
        if (visualRenderers != null)
        {
            for (var i = 0; i < visualRenderers.Length; i++)
            {
                var renderer = visualRenderers[i];
                if (renderer != null)
                {
                    renderer.enabled = shouldBeActive;
                }
            }
        }

        var manager = TimeRewindManager.Instance;
        body.simulated = shouldBeActive &&
            !isCannonEjecting &&
            rewindEndSimulatedState &&
            (manager == null || !manager.IsDeathFreezeActive) &&
            (shouldFreezeInRewind || manager == null || manager.ShouldAdvanceWorldSimulation(this));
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

        if (buffer == null)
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

        body = body != null ? body : GetComponent<Rigidbody2D>();
        bodyCollider = bodyCollider != null ? bodyCollider : GetComponent<Collider2D>();
        spriteRenderer = spriteRenderer != null ? spriteRenderer : GetComponentInChildren<SpriteRenderer>();
        visualRenderers = GetComponentsInChildren<SpriteRenderer>(true);

        if (body != null)
        {
            rewindEndSimulatedState = body.simulated;
        }

        referencesInitialized = body != null && bodyCollider != null;
    }

    private void NormalizeDirection()
    {
        moveDirection = NormalizeDirection(initialDirection);
    }

    private static Vector2 NormalizeDirection(Vector2 direction)
    {
        return direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector2.right;
    }

    private void IgnoreOwnerCollisions()
    {
        if (bodyCollider == null || ownerRoot == null)
        {
            return;
        }

        var ownerColliders = ownerRoot.GetComponentsInChildren<Collider2D>(true);
        for (var i = 0; i < ownerColliders.Length; i++)
        {
            var ownerCollider = ownerColliders[i];
            if (ownerCollider != null)
            {
                Physics2D.IgnoreCollision(bodyCollider, ownerCollider, true);
            }
        }
    }

    private void AdvanceCannonEjection(float deltaTime)
    {
        ejectionElapsedTime = Mathf.Min(ejectionDuration, ejectionElapsedTime + Mathf.Max(0f, deltaTime));
        var ejectionPosition = CannonEjectionUtility.EvaluatePosition(
            ejectionStartPosition,
            ejectionDirection,
            ejectionDistance,
            ejectionDuration,
            ejectionElapsedTime,
            moveSpeed);
        transform.position = ejectionPosition;
        body.position = ejectionPosition;

        if (ejectionElapsedTime + 0.0001f < ejectionDuration)
        {
            return;
        }

        var muzzlePosition = ejectionStartPosition + ejectionDirection * ejectionDistance;
        transform.position = muzzlePosition;
        body.position = muzzlePosition;
        isCannonEjecting = false;
        rewindEndSimulatedState = true;
        ApplyRuntimeState();
        body.linearVelocity = CurrentVelocity;
        body.angularVelocity = 0f;
    }

    private void UpdateCannonEjectionVisualClearance()
    {
        if (!isBehindBarrelVisual || isCannonEjecting)
        {
            return;
        }

        var muzzlePosition = ejectionStartPosition + ejectionDirection * ejectionDistance;
        var distanceBeyondMuzzle = Vector2.Dot((Vector2)transform.position - muzzlePosition, ejectionDirection);
        if (distanceBeyondMuzzle + 0.0001f < ejectionVisualClearanceDistance)
        {
            return;
        }

        isBehindBarrelVisual = false;
        ejectionVisualState.RestoreOriginalSorting();
    }

    private void ApplyCannonEjectionVisualState()
    {
        if (isBehindBarrelVisual)
        {
            ejectionVisualState.PlaceBehindBarrel(transform, ejectionCannonSortingGroup, ejectionBarrelRenderer);
        }
        else
        {
            ejectionVisualState.RestoreOriginalSorting();
        }
    }

    private void ClearCannonEjectionState()
    {
        isCannonEjecting = false;
        isBehindBarrelVisual = false;
        ejectionElapsedTime = 0f;
        ejectionDistance = 0f;
        ejectionDuration = 0f;
        ejectionVisualClearanceDistance = 0f;
        ejectionVisualState.RestoreOriginalSorting();
    }

    private bool ShouldIgnoreCollider(Collider2D other)
    {
        return ownerRoot != null && other.transform.IsChildOf(ownerRoot);
    }

    private bool ShouldFreezeInRewind()
    {
        var manager = TimeRewindManager.Instance;
        return manager != null && manager.IsRewindingFor(this);
    }

    private static bool ShouldDamageTarget(Component target)
    {
        var manager = TimeRewindManager.Instance;
        return manager == null || manager.ShouldAdvanceWorldSimulation(target);
    }

    private static bool TryGetEnemy(Collider2D other, out CommonEnemyBehaviour enemy)
    {
        return CommonEnemyResolver.TryResolve(other, out enemy);
    }

    private static bool TryGetPlayer(Collider2D other, out PlayerController player)
    {
        player = other.GetComponent<PlayerController>() ?? other.GetComponentInParent<PlayerController>();
        return player != null && player.IsBodyCollider(other);
    }

    private static bool TryGetProjectile(Collider2D other, out CannonProjectile projectile)
    {
        projectile = other.GetComponent<CannonProjectile>() ?? other.GetComponentInParent<CannonProjectile>();
        return projectile != null;
    }

    private static bool IsSolidObstacle(Collider2D other)
    {
        return other.GetComponentInParent<SolidObstacleMarker>() != null;
    }

    private static Quaternion GetRotationForDirection(Vector2 direction)
    {
        var angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
        return Quaternion.Euler(0f, 0f, angle);
    }
}
