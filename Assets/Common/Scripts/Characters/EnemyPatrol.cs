using UnityEngine;

[RequireComponent(typeof(Collider2D), typeof(Rigidbody2D))]
public sealed class EnemyPatrol : CommonEnemyBehaviour, IRewindable
{
    public enum HorizontalDirection
    {
        Left = -1,
        Right = 1
    }

    public enum PlatformEdgeBehavior
    {
        WalkOff = 0,
        TurnBack = 1
    }

    private struct Snapshot
    {
        public Vector3 Position;
        public Quaternion Rotation;
        public Vector2 LinearVelocity;
        public float AngularVelocity;
        public float GravityScale;
        public HorizontalDirection FacingDirection;
        public bool IsPresentInTimeline;
        public bool IsDead;
        public bool IsGroundedForAnimation;
        public bool IsDeathFlightActive;
        public bool IsDeathVisualActive;
        public bool Simulated;
        public bool ColliderEnabled;
        public bool SpriteVisible;
    }

    [SerializeField] private float moveSpeed = 2.5f;
    [SerializeField] private float groundCheckDistance = 0.12f;
    [SerializeField] private float obstacleCheckDistance = 0.08f;
    [SerializeField] private float verticalConnectivityTolerance = 4f;
    [SerializeField] private float verticalConnectivityProbeInset = 0.05f;
    [SerializeField, Min(0f)] private float deathLaunchHorizontalSpeed = 2f;
    [SerializeField, Min(0f)] private float deathLaunchVerticalSpeed = 4.5f;
    [SerializeField, Min(0f)] private float deathDespawnViewportMargin = 1.5f;
    [SerializeField] private PlatformEdgeBehavior platformEdgeBehavior = PlatformEdgeBehavior.WalkOff;
    [SerializeField] private HorizontalDirection facingDirection = HorizontalDirection.Left;
    [SerializeField] private SpriteRenderer spriteRenderer;
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip[] deathClips;

    private readonly RaycastHit2D[] groundHits = new RaycastHit2D[4];
    private readonly RaycastHit2D[] obstacleHits = new RaycastHit2D[4];
    private readonly RaycastHit2D[] supportHits = new RaycastHit2D[8];
    private RewindBuffer<Snapshot> buffer;
    private Rigidbody2D body;
    private Collider2D bodyCollider;
    private float defaultGravityScale;
    private bool deathFlightActive;
    private bool deathVisualActive;
    private bool isGroundedForAnimation;
    private PlatformRider2D platformRider;
    private bool isPresentInTimeline = true;
    // CannonSpawner owns this gate, so an enemy snapshot must not restore it.
    private bool isSpawnedInTimeline = true;
    private bool rewindEndSimulatedState;
    private bool referencesInitialized;
    private bool hadGroundMovementSupportLastFrame;

    private bool isDead;

    public override bool IsDead => isDead;
    public bool IsPresentInTimeline => isPresentInTimeline && isSpawnedInTimeline;
    public bool IsSpawnedInTimeline => isSpawnedInTimeline;
    public bool IsGroundedForAnimation => isGroundedForAnimation;
    public HorizontalDirection FacingDirection => facingDirection;

    public override bool MatchesInteractionCollider(Collider2D collider)
    {
        EnsureReferences();
        return collider != null && collider == bodyCollider;
    }

    private void Awake()
    {
        EnsureReferences();
        ApplyFacingVisual();
        EnsureBuffer();
    }

    private void OnEnable()
    {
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
        if (manager != null && !manager.ShouldAdvanceWorldSimulation(this))
        {
            ApplyTimeControlPauseState();
            return;
        }

        if (!IsPresentInTimeline)
        {
            ApplyTimeControlPauseState();
            return;
        }

        if (!body.simulated)
        {
            body.simulated = rewindEndSimulatedState;
        }

        if (IsDead)
        {
            isGroundedForAnimation = false;
            UpdateDeathFlightState();
            hadGroundMovementSupportLastFrame = false;
            return;
        }

        var hasGroundMovementSupport = HasGroundMovementSupport();
        isGroundedForAnimation = hasGroundMovementSupport;
        var velocity = body.linearVelocity;
        if (hasGroundMovementSupport)
        {
            var traversedConnectedStepAhead = false;
            if (IsBlockedAhead())
            {
                traversedConnectedStepAhead = TryTraverseConnectedStepAhead();
                if (!traversedConnectedStepAhead)
                {
                    SetFacingDirection(new Vector2(-GetFacingSign(), 0f));
                }
            }

            if (!traversedConnectedStepAhead &&
                platformEdgeBehavior == PlatformEdgeBehavior.TurnBack &&
                !HasConnectedGroundAhead())
            {
                SetFacingDirection(new Vector2(-GetFacingSign(), 0f));
            }

            velocity.x = moveSpeed * GetFacingSign() + GetPlatformCompensationVelocityX();
        }

        body.linearVelocity = velocity;
        hadGroundMovementSupportLastFrame = hasGroundMovementSupport;
    }

    public void SetFacingDirection(Vector2 direction)
    {
        EnsureReferences();
        if (direction.x > 0.001f)
        {
            facingDirection = HorizontalDirection.Right;
        }
        else if (direction.x < -0.001f)
        {
            facingDirection = HorizontalDirection.Left;
        }

        ApplyFacingVisual();
    }

    public void Launch(Vector2 direction, float initialSpeed)
    {
        EnsureReferences();
        isPresentInTimeline = true;
        deathFlightActive = false;
        deathVisualActive = false;
        isGroundedForAnimation = false;
        SetSpawnedInTimeline(true);
        var launchDirection = direction.sqrMagnitude > 0.0001f
            ? direction.normalized
            : new Vector2(GetFacingSign(), 0f);

        SetFacingDirection(launchDirection);

        body.linearVelocity = launchDirection * initialSpeed;
        body.angularVelocity = 0f;
        body.gravityScale = defaultGravityScale;
        body.simulated = true;
        rewindEndSimulatedState = true;
        hadGroundMovementSupportLastFrame = false;
    }

    public void SetSpawnedInTimeline(bool shouldBePresent)
    {
        EnsureReferences();
        isSpawnedInTimeline = shouldBePresent;

        ApplySpawnTimelinePresence();
    }

    private void ApplySpawnTimelinePresence()
    {
        var shouldBePresent = IsPresentInTimeline;

        if (!shouldBePresent)
        {
            body.linearVelocity = Vector2.zero;
            body.angularVelocity = 0f;
        }

        if (bodyCollider != null)
        {
            bodyCollider.enabled = shouldBePresent && !IsDead;
        }

        if (spriteRenderer != null)
        {
            spriteRenderer.enabled = shouldBePresent && (!IsDead || deathVisualActive);
        }

        var manager = TimeRewindManager.Instance;
        var shouldSimulate = shouldBePresent &&
            rewindEndSimulatedState &&
            (!IsDead || deathFlightActive) &&
            (manager == null || manager.ShouldAdvanceWorldSimulation(this));
        body.simulated = shouldSimulate;
    }

    public override void Die()
    {
        EnsureReferences();
        if (!Application.isPlaying)
        {
            Debug.LogWarning($"Ignored {nameof(EnemyPatrol)}.{nameof(Die)} on '{name}' outside Play Mode.", this);
            return;
        }

        if (IsDead)
        {
            return;
        }

        isDead = true;
        deathFlightActive = true;
        deathVisualActive = true;
        isGroundedForAnimation = false;
        PlayRandomDeathClip();
        body.linearVelocity = new Vector2(GetFacingSign() * deathLaunchHorizontalSpeed, deathLaunchVerticalSpeed);
        body.angularVelocity = 0f;
        body.gravityScale = defaultGravityScale;
        body.simulated = true;
        rewindEndSimulatedState = true;
        body.WakeUp();

        if (bodyCollider != null)
        {
            bodyCollider.enabled = false;
        }

        if (spriteRenderer != null)
        {
            spriteRenderer.enabled = true;
        }

        var enemyKeyState = GetComponent<EnemyKeyState>();
        if (enemyKeyState != null)
        {
            enemyKeyState.DropHeldKey(transform.position);
        }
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
            GravityScale = body.gravityScale,
            FacingDirection = facingDirection,
            IsPresentInTimeline = isPresentInTimeline,
            IsDead = IsDead,
            IsGroundedForAnimation = isGroundedForAnimation,
            IsDeathFlightActive = deathFlightActive,
            IsDeathVisualActive = deathVisualActive,
            Simulated = body.simulated,
            ColliderEnabled = bodyCollider != null && bodyCollider.enabled,
            SpriteVisible = spriteRenderer != null && spriteRenderer.enabled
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

    private void ApplySnapshot(in Snapshot snapshot)
    {
        transform.position = snapshot.Position;
        transform.rotation = snapshot.Rotation;
        body.linearVelocity = snapshot.LinearVelocity;
        body.angularVelocity = snapshot.AngularVelocity;
        body.gravityScale = snapshot.GravityScale;
        facingDirection = snapshot.FacingDirection;
        isPresentInTimeline = snapshot.IsPresentInTimeline;
        isDead = snapshot.IsDead;
        isGroundedForAnimation = snapshot.IsGroundedForAnimation;
        deathFlightActive = snapshot.IsDeathFlightActive;
        deathVisualActive = snapshot.IsDeathVisualActive;
        rewindEndSimulatedState = snapshot.Simulated;
        body.simulated = false;
        hadGroundMovementSupportLastFrame = snapshot.IsGroundedForAnimation;
        ApplyFacingVisual();

        if (bodyCollider != null)
        {
            bodyCollider.enabled = isSpawnedInTimeline && snapshot.ColliderEnabled;
        }

        if (spriteRenderer != null)
        {
            spriteRenderer.enabled = isSpawnedInTimeline && snapshot.SpriteVisible;
        }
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
        body.simulated = rewindEndSimulatedState &&
            IsPresentInTimeline &&
            (!IsDead || deathFlightActive) &&
            (manager == null || manager.ShouldAdvanceWorldSimulation(this));
        hadGroundMovementSupportLastFrame = false;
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
        isGroundedForAnimation = false;
        hadGroundMovementSupportLastFrame = false;
    }

    private void UpdateDeathFlightState()
    {
        if (!deathFlightActive || spriteRenderer == null)
        {
            return;
        }

        var activeCamera = Camera.main;
        if (activeCamera == null || !activeCamera.orthographic)
        {
            return;
        }

        var bounds = spriteRenderer.bounds;
        var cameraPosition = activeCamera.transform.position;
        var halfHeight = activeCamera.orthographicSize;
        var halfWidth = halfHeight * activeCamera.aspect;
        var leftLimit = cameraPosition.x - halfWidth - deathDespawnViewportMargin;
        var rightLimit = cameraPosition.x + halfWidth + deathDespawnViewportMargin;
        var bottomLimit = cameraPosition.y - halfHeight - deathDespawnViewportMargin;

        if (bounds.max.y < bottomLimit || bounds.max.x < leftLimit || bounds.min.x > rightLimit)
        {
            deathFlightActive = false;
            deathVisualActive = false;
            isPresentInTimeline = false;
            ApplySpawnTimelinePresence();
        }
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

    private bool HasGroundMovementSupport()
    {
        return GroundConnectivity2D.HasContinuousGroundSupport(
            body,
            bodyCollider,
            groundCheckDistance,
            verticalConnectivityTolerance,
            verticalConnectivityProbeInset,
            hadGroundMovementSupportLastFrame,
            GetFacingSign(),
            obstacleCheckDistance,
            groundHits,
            supportHits,
            ShouldIgnoreGroundHit);
    }

    private bool HasConnectedGroundAhead()
    {
        return GroundConnectivity2D.HasConnectedGroundAhead(
            bodyCollider,
            groundCheckDistance,
            verticalConnectivityTolerance,
            verticalConnectivityProbeInset,
            GetFacingSign(),
            obstacleCheckDistance,
            supportHits,
            ShouldIgnoreGroundHit);
    }

    private bool TryTraverseConnectedStepAhead()
    {
        var traversed = GroundConnectivity2D.TryTraverseConnectedStepAhead(
            body,
            bodyCollider,
            groundCheckDistance,
            verticalConnectivityTolerance,
            verticalConnectivityProbeInset,
            GetFacingSign(),
            obstacleCheckDistance,
            supportHits,
            ShouldIgnoreGroundHit);
        if (traversed)
        {
            hadGroundMovementSupportLastFrame = true;
        }

        return traversed;
    }

    private bool IsGrounded()
    {
        return GroundConnectivity2D.IsGrounded(bodyCollider, groundCheckDistance, groundHits, ShouldIgnoreGroundHit);
    }

    private bool IsBlockedAhead()
    {
        if (bodyCollider == null)
        {
            return false;
        }

        var filter = new ContactFilter2D
        {
            useTriggers = false
        };

        var hitCount = bodyCollider.Cast(new Vector2(GetFacingSign(), 0f), filter, obstacleHits, obstacleCheckDistance);
        for (var i = 0; i < hitCount; i++)
        {
            var hit = obstacleHits[i];
            var hitCollider = hit.collider;
            if (hitCollider == null)
            {
                continue;
            }

            if (hitCollider.GetComponent<PlayerController>() != null)
            {
                continue;
            }

            if (CommonEnemyResolver.TryResolve(hitCollider, out _))
            {
                continue;
            }

            if (MovingSupportSurface2DResolver.TryResolve(hitCollider, out _))
            {
                continue;
            }

            if (hitCollider.GetComponent<KeyPickup>() != null || hitCollider.GetComponentInParent<KeyPickup>() != null)
            {
                continue;
            }

            if (Mathf.Abs(hit.normal.x) > 0.2f)
            {
                return true;
            }
        }

        return false;
    }

    private bool ShouldIgnoreGroundHit(Collider2D hitCollider)
    {
        if (hitCollider == null)
        {
            return true;
        }

        if (hitCollider == bodyCollider)
        {
            return true;
        }

        return CommonEnemyResolver.TryResolve(hitCollider, out _);
    }

    private int GetFacingSign()
    {
        return facingDirection == HorizontalDirection.Right ? 1 : -1;
    }

    private void ApplyFacingVisual()
    {
        if (spriteRenderer != null)
        {
            spriteRenderer.flipX = facingDirection == HorizontalDirection.Left;
        }
    }

    private void PlayRandomDeathClip()
    {
        if (audioSource == null || deathClips == null || deathClips.Length == 0)
        {
            return;
        }

        var availableClipCount = 0;
        for (var i = 0; i < deathClips.Length; i++)
        {
            if (deathClips[i] != null)
            {
                availableClipCount++;
            }
        }

        if (availableClipCount == 0)
        {
            return;
        }

        var selectedClipIndex = Random.Range(0, availableClipCount);
        for (var i = 0; i < deathClips.Length; i++)
        {
            var clip = deathClips[i];
            if (clip == null)
            {
                continue;
            }

            if (selectedClipIndex == 0)
            {
                audioSource.PlayOneShot(clip);
                return;
            }

            selectedClipIndex--;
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

        if (platformRider == null)
        {
            platformRider = GetComponent<PlatformRider2D>();
            if (platformRider == null && Application.isPlaying)
            {
                platformRider = gameObject.AddComponent<PlatformRider2D>();
            }
        }

        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>();
            if (audioSource == null && Application.isPlaying)
            {
                audioSource = gameObject.AddComponent<AudioSource>();
            }
        }

        if (audioSource != null)
        {
            audioSource.playOnAwake = false;
            audioSource.loop = false;
            audioSource.spatialBlend = 0f;
        }

        if (body != null)
        {
            defaultGravityScale = body.gravityScale;
            rewindEndSimulatedState = body.simulated;
        }

        referencesInitialized = true;
    }

    private float GetPlatformCompensationVelocityX()
    {
        return platformRider != null ? platformRider.CurrentPlatformVelocity.x : 0f;
    }
}
