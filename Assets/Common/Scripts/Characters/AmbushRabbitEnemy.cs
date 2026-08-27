using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody2D), typeof(Collider2D))]
public sealed class AmbushRabbitEnemy : CommonEnemyBehaviour, IRewindable
{
    private const float MinGroundContactNormalY = 0.2f;

    public enum FacingDirection
    {
        Left = -1,
        Right = 1
    }

    public enum State
    {
        Hidden = 0,
        Activating = 1,
        ActiveIdle = 2,
        HorizontalJump = 3,
        SmallHorizontalJump = 4,
        AttackWindup = 5,
        AttackJump = 6,
        AttackRecovery = 7,
        Dead = 8
    }

    public enum VisualState
    {
        Hidden = 0,
        Activate = 1,
        Idle = 2,
        HorizontalJump = 3,
        AttackWindup = 4,
        AttackJump = 5,
        AttackRecovery = 6,
        Dead = 7
    }

    private struct Snapshot
    {
        public Vector3 Position;
        public Quaternion Rotation;
        public Vector2 LinearVelocity;
        public float AngularVelocity;
        public float GravityScale;
        public RigidbodyConstraints2D Constraints;
        public State CurrentState;
        public float StateElapsed;
        public float AttackCooldownRemaining;
        public float GroundedDecisionLockRemaining;
        public FacingDirection FacingDirection;
        public bool HasLeftGroundSinceJumpStart;
        public int GroundJumpAnimationReplayVersion;
        public bool ColliderEnabled;
        public bool DetectionEnabled;
        public bool SpriteVisible;
        public bool Simulated;
    }

    [SerializeField, Min(0f)] private float detectionRadius = 2.4f;
    [SerializeField, Min(0.01f)] private float activateAnimationDuration = 0.65f;
    [SerializeField, Min(0f)] private float verticalDistanceThreshold = 1.5f;
    [SerializeField, Min(0f)] private float horizontalAlignThreshold = 0.55f;
    [SerializeField, Min(0f)] private float attackVerticalThreshold = 1.25f;
    [SerializeField, Min(0f)] private float attackHorizontalThreshold = 1.35f;
    [SerializeField, Min(0f)] private float horizontalJumpVelocityX = 4.4f;
    [SerializeField, Min(0f)] private float horizontalJumpVelocityY = 3.3f;
    [SerializeField, Min(0f)] private float smallJumpVelocityX = 2.2f;
    [SerializeField, Min(0f)] private float smallJumpVelocityY = 2.6f;
    [SerializeField, Min(0f)] private float attackJumpVelocityX = 5.1f;
    [SerializeField, Min(0f)] private float attackJumpVelocityY = 4.6f;
    [SerializeField, Min(0f)] private float attackPreDelay = 0.35f;
    [SerializeField, Min(0f)] private float attackRecoveryTime = 0.45f;
    [SerializeField, Min(0f)] private float attackCooldown = 0.55f;
    [SerializeField, Min(0f)] private float groundCheckDistance = 0.12f;
    [SerializeField, Min(0f)] private float groundedContactBottomTolerance = 0.05f;
    [SerializeField, Min(0f)] private float groundedJumpExitGraceTime = 0.05f;
    [SerializeField, Min(0f)] private float groundedDecisionLockDuration = 0.1f;
    [SerializeField] private bool enableGroundingDebugLogs;
    [SerializeField, Min(0f)] private float deathLaunchHorizontalSpeed = 2f;
    [SerializeField, Min(0f)] private float deathLaunchVerticalSpeed = 4.5f;
    [SerializeField, Min(0f)] private float activeGravityScale = 3f;
    [SerializeField] private RigidbodyConstraints2D activeConstraints = RigidbodyConstraints2D.FreezeRotation;
    [SerializeField] private Rigidbody2D body;
    [SerializeField] private Collider2D bodyCollider;
    [SerializeField] private SpriteRenderer spriteRenderer;
    [SerializeField] private CircleCollider2D detectionZone;

    private readonly RaycastHit2D[] groundHits = new RaycastHit2D[4];
    private readonly ContactPoint2D[] groundContacts = new ContactPoint2D[8];
    private readonly Collider2D[] overlapResults = new Collider2D[8];
    private RewindBuffer<Snapshot> buffer;
    private PlayerController player;
    private bool referencesInitialized;
    private State currentState = State.Hidden;
    private float stateElapsed;
    private float attackCooldownRemaining;
    private float groundedDecisionLockRemaining;
    private FacingDirection facingDirection = FacingDirection.Right;
    private bool hasLeftGroundSinceJumpStart;
    private int groundJumpAnimationReplayVersion;

    public override bool IsDead => currentState == State.Dead;
    public override bool SupportsPlayerStomp => currentState != State.Hidden &&
                                                currentState != State.Activating &&
                                                currentState != State.Dead;
    public State CurrentState => currentState;
    public VisualState CurrentVisualState => MapVisualState(currentState);
    public FacingDirection CurrentFacingDirection => facingDirection;
    public int GroundJumpAnimationReplayVersion => groundJumpAnimationReplayVersion;
    public bool IsGroundedForDebug => IsGrounded();
    public bool HasGroundSupportForDebug => HasGroundSupport();
    public bool HasLeftGroundSinceJumpStartForDebug => hasLeftGroundSinceJumpStart;
    public float HorizontalVelocityForDebug => body != null ? body.linearVelocity.x : 0f;
    public float VerticalVelocityForDebug => body != null ? body.linearVelocity.y : 0f;
    public float GroundedDecisionLockRemainingForDebug => groundedDecisionLockRemaining;

    public override bool MatchesInteractionCollider(Collider2D collider)
    {
        EnsureReferences();
        return collider != null && collider == bodyCollider;
    }

    private void Awake()
    {
        EnsureReferences();
        EnsureDebugDisplay();
        EnsureBuffer();
        ApplyDetectionRadius();
        ApplyFacingVisual();
        ConfigureRuntimeState(resetVelocity: true);
    }

    private void OnEnable()
    {
        EnsureReferences();
        EnsureBuffer();
        ApplyDetectionRadius();
        ConfigureRuntimeState(resetVelocity: true);

        var manager = TimeRewindManager.Instance;
        if (manager != null)
        {
            manager.Register(this);
        }
    }

    private void OnDisable()
    {
        if (TimeRewindManager.Instance != null)
        {
            TimeRewindManager.Instance.Unregister(this);
        }
    }

    private void Reset()
    {
        referencesInitialized = false;
        EnsureReferences();
        ApplyDetectionRadius();
        currentState = State.Hidden;
        stateElapsed = 0f;
        attackCooldownRemaining = 0f;
        groundedDecisionLockRemaining = 0f;
        facingDirection = FacingDirection.Right;
        ConfigureRuntimeState(resetVelocity: true);
    }

    private void OnValidate()
    {
        referencesInitialized = false;
        EnsureReferences();
        ApplyDetectionRadius();

        if (bodyCollider != null)
        {
            bodyCollider.isTrigger = false;
        }
    }

    private void FixedUpdate()
    {
        EnsureReferences();
        ResolvePlayer();

        var manager = TimeRewindManager.Instance;
        if (manager != null && !manager.ShouldAdvanceWorldSimulation(this))
        {
            ApplyTimeControlPauseState();
            return;
        }

        if (!body.simulated)
        {
            body.simulated = true;
        }

        if (attackCooldownRemaining > 0f)
        {
            attackCooldownRemaining = Mathf.Max(0f, attackCooldownRemaining - Time.fixedDeltaTime);
        }

        if (groundedDecisionLockRemaining > 0f)
        {
            groundedDecisionLockRemaining = Mathf.Max(0f, groundedDecisionLockRemaining - Time.fixedDeltaTime);
        }

        if (IsDead)
        {
            return;
        }

        var deltaTime = Time.fixedDeltaTime;
        stateElapsed += deltaTime;

        switch (currentState)
        {
            case State.Hidden:
                body.linearVelocity = Vector2.zero;
                if (IsPlayerInsideDetectionZone())
                {
                    EnterState(State.Activating, resetVelocity: true);
                }
                break;

            case State.Activating:
                body.linearVelocity = Vector2.zero;
                if (stateElapsed >= activateAnimationDuration)
                {
                    ResolveGroundedBehaviour();
                }
                break;

            case State.ActiveIdle:
                if (HasGroundSupport())
                {
                    StopHorizontalMotion();
                    if (groundedDecisionLockRemaining <= 0f)
                    {
                        EvaluateActiveGroundedDecision();
                    }
                }
                break;

            case State.HorizontalJump:
            case State.SmallHorizontalJump:
                UpdateJumpAirborneState();
                if (CanExitJumpStateOnLanding())
                {
                    LandNormalJump();
                }
                break;

            case State.AttackWindup:
                body.linearVelocity = Vector2.zero;
                if (stateElapsed >= attackPreDelay)
                {
                    LaunchAttackJump();
                }
                break;

            case State.AttackJump:
                UpdateJumpAirborneState();
                if (CanExitJumpStateOnLanding())
                {
                    EnterState(State.AttackRecovery, resetVelocity: true);
                }
                break;

            case State.AttackRecovery:
                body.linearVelocity = Vector2.zero;
                if (stateElapsed >= attackRecoveryTime)
                {
                    attackCooldownRemaining = attackCooldown;
                    ResolveGroundedBehaviour();
                }
                break;
        }

        ApplyGroundedStationaryGravityState();
    }

    public override void Die()
    {
        EnsureReferences();
        if (IsDead)
        {
            return;
        }

        currentState = State.Dead;
        stateElapsed = 0f;
        attackCooldownRemaining = 0f;
        ConfigureRuntimeState(resetVelocity: false);
        body.linearVelocity = new Vector2(GetFacingSign() * deathLaunchHorizontalSpeed, deathLaunchVerticalSpeed);
        body.angularVelocity = 0f;
        body.gravityScale = activeGravityScale;
        body.constraints = activeConstraints;
        body.simulated = true;
        body.WakeUp();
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
            Constraints = body.constraints,
            CurrentState = currentState,
            StateElapsed = stateElapsed,
            AttackCooldownRemaining = attackCooldownRemaining,
            GroundedDecisionLockRemaining = groundedDecisionLockRemaining,
            FacingDirection = facingDirection,
            HasLeftGroundSinceJumpStart = hasLeftGroundSinceJumpStart,
            GroundJumpAnimationReplayVersion = groundJumpAnimationReplayVersion,
            ColliderEnabled = bodyCollider != null && bodyCollider.enabled,
            DetectionEnabled = detectionZone != null && detectionZone.enabled,
            SpriteVisible = spriteRenderer != null && spriteRenderer.enabled,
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
        ApplyTimeControlPauseState();
    }

    public void OnRewindEnd()
    {
        EnsureReferences();
        var manager = TimeRewindManager.Instance;
        body.simulated = manager == null || manager.ShouldAdvanceWorldSimulation(this);
    }

    private void ApplySnapshot(in Snapshot snapshot)
    {
        EnsureReferences();
        transform.position = snapshot.Position;
        transform.rotation = snapshot.Rotation;
        currentState = snapshot.CurrentState;
        stateElapsed = snapshot.StateElapsed;
        attackCooldownRemaining = snapshot.AttackCooldownRemaining;
        groundedDecisionLockRemaining = snapshot.GroundedDecisionLockRemaining;
        facingDirection = snapshot.FacingDirection;
        hasLeftGroundSinceJumpStart = snapshot.HasLeftGroundSinceJumpStart;
        groundJumpAnimationReplayVersion = snapshot.GroundJumpAnimationReplayVersion;
        body.linearVelocity = snapshot.LinearVelocity;
        body.angularVelocity = snapshot.AngularVelocity;
        body.gravityScale = snapshot.GravityScale;
        body.constraints = snapshot.Constraints;
        body.simulated = snapshot.Simulated;

        if (bodyCollider != null)
        {
            bodyCollider.enabled = snapshot.ColliderEnabled;
        }

        if (detectionZone != null)
        {
            detectionZone.enabled = snapshot.DetectionEnabled;
        }

        if (spriteRenderer != null)
        {
            spriteRenderer.enabled = snapshot.SpriteVisible;
        }

        ApplyFacingVisual();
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

        if (detectionZone == null)
        {
            var detectionTransform = transform.Find("DetectionZone");
            if (detectionTransform != null)
            {
                detectionZone = detectionTransform.GetComponent<CircleCollider2D>();
            }
        }

        if (bodyCollider != null)
        {
            bodyCollider.isTrigger = false;
        }

        referencesInitialized = body != null &&
                                bodyCollider != null &&
                                spriteRenderer != null &&
                                detectionZone != null;
    }

    private void EnsureDebugDisplay()
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (Application.isPlaying && GetComponent<AmbushRabbitDebugDisplay>() == null)
        {
            gameObject.AddComponent<AmbushRabbitDebugDisplay>();
        }
#endif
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

    private void ResolvePlayer()
    {
        if (player != null)
        {
            return;
        }

        player = FindFirstObjectByType<PlayerController>();
    }

    private void EvaluateActiveGroundedDecision()
    {
        ResolveGroundedBehaviour();
    }

    private void ResolveGroundedBehaviour()
    {
        if (player == null || player.IsDead)
        {
            EnterIdleStateIfNeeded();
            return;
        }

        var playerPosition = player.transform.position;
        var delta = playerPosition - transform.position;
        var absoluteHorizontal = Mathf.Abs(delta.x);
        var absoluteVertical = Mathf.Abs(delta.y);

        if (attackCooldownRemaining <= 0f &&
            absoluteHorizontal < attackHorizontalThreshold &&
            absoluteVertical < attackVerticalThreshold)
        {
            FaceHorizontalDelta(delta.x);
            EnterState(State.AttackWindup, resetVelocity: true);
            return;
        }

        if (ShouldEnterIdle(absoluteHorizontal, absoluteVertical))
        {
            EnterIdleStateIfNeeded();
            return;
        }

        FaceHorizontalDelta(delta.x);
        if (absoluteVertical < verticalDistanceThreshold)
        {
            LaunchGroundJump(State.HorizontalJump, horizontalJumpVelocityX, horizontalJumpVelocityY);
        }
        else
        {
            LaunchGroundJump(State.SmallHorizontalJump, smallJumpVelocityX, smallJumpVelocityY);
        }
    }

    private bool ShouldEnterIdle(float absoluteHorizontal, float absoluteVertical)
    {
        return absoluteHorizontal < horizontalAlignThreshold &&
               absoluteVertical > verticalDistanceThreshold;
    }

    private void EnterIdleStateIfNeeded()
    {
        if (currentState == State.ActiveIdle)
        {
            return;
        }

        EnterState(State.ActiveIdle, resetVelocity: true);
    }

    private void LaunchGroundJump(State jumpState, float velocityX, float velocityY)
    {
        EnterState(jumpState, resetVelocity: false);
        groundJumpAnimationReplayVersion++;
        body.linearVelocity = new Vector2(GetFacingSign() * velocityX, velocityY);
        body.angularVelocity = 0f;
        body.WakeUp();
    }

    private void LaunchAttackJump()
    {
        EnterState(State.AttackJump, resetVelocity: false);
        body.linearVelocity = new Vector2(GetFacingSign() * attackJumpVelocityX, attackJumpVelocityY);
        body.angularVelocity = 0f;
        body.WakeUp();
    }

    private void EnterState(State nextState, bool resetVelocity)
    {
        currentState = nextState;
        stateElapsed = 0f;
        hasLeftGroundSinceJumpStart = false;
        groundedDecisionLockRemaining = 0f;
        ConfigureRuntimeState(resetVelocity);
    }

    private void UpdateJumpAirborneState()
    {
        if (hasLeftGroundSinceJumpStart)
        {
            return;
        }

        if (!IsGrounded())
        {
            hasLeftGroundSinceJumpStart = true;
        }
    }

    private bool CanExitJumpStateOnLanding()
    {
        if (body == null || !TryGetGroundContact(out var groundContact))
        {
            return false;
        }

        var canExit = hasLeftGroundSinceJumpStart ||
                      (stateElapsed >= groundedJumpExitGraceTime &&
                       Vector2.Dot(body.linearVelocity, GetGroundNormal(groundContact)) <= 0.01f);
        if (canExit)
        {
            LogLandingDecision();
        }

        return canExit;
    }

    private void LandNormalJump()
    {
        StopHorizontalMotion();
        EnterState(State.ActiveIdle, resetVelocity: true);
        groundedDecisionLockRemaining = groundedDecisionLockDuration;
    }

    private void ConfigureRuntimeState(bool resetVelocity)
    {
        EnsureReferences();

        if (spriteRenderer != null)
        {
            spriteRenderer.enabled = true;
        }

        if (bodyCollider != null)
        {
            bodyCollider.enabled = currentState != State.Hidden &&
                                  currentState != State.Activating &&
                                  currentState != State.Dead;
        }

        if (detectionZone != null)
        {
            detectionZone.enabled = currentState == State.Hidden;
            detectionZone.isTrigger = true;
        }

        if (body == null)
        {
            return;
        }

        if (currentState == State.Hidden || currentState == State.Activating)
        {
            body.gravityScale = 0f;
            body.constraints = RigidbodyConstraints2D.FreezeAll;
            body.simulated = true;
            if (resetVelocity)
            {
                body.linearVelocity = Vector2.zero;
                body.angularVelocity = 0f;
            }
        }
        else if (currentState == State.Dead)
        {
            body.gravityScale = activeGravityScale;
            body.constraints = activeConstraints;
            body.simulated = true;
        }
        else
        {
            body.gravityScale = activeGravityScale;
            body.constraints = activeConstraints;
            body.simulated = true;
            if (resetVelocity)
            {
                body.linearVelocity = Vector2.zero;
                body.angularVelocity = 0f;
            }
        }

        ApplyFacingVisual();
    }

    private void ApplyGroundedStationaryGravityState()
    {
        if (body == null || currentState == State.Hidden || currentState == State.Activating)
        {
            return;
        }

        var shouldPreventSlopeSlide = IsGroundedStationaryState() && IsGrounded();
        body.gravityScale = shouldPreventSlopeSlide ? 0f : activeGravityScale;
        if (!shouldPreventSlopeSlide)
        {
            return;
        }

        body.linearVelocity = Vector2.zero;
        body.angularVelocity = 0f;
    }

    private bool IsGroundedStationaryState()
    {
        return currentState == State.ActiveIdle ||
               currentState == State.AttackWindup ||
               currentState == State.AttackRecovery;
    }

    private void ApplyTimeControlPauseState()
    {
        if (body == null)
        {
            return;
        }

        // The rewind step has just restored the historical velocities. Keep them while
        // physics is paused so releasing rewind resumes from the selected frame.
        body.simulated = false;
    }

    private void FaceHorizontalDelta(float deltaX)
    {
        if (deltaX > 0.001f)
        {
            facingDirection = FacingDirection.Right;
        }
        else if (deltaX < -0.001f)
        {
            facingDirection = FacingDirection.Left;
        }

        ApplyFacingVisual();
    }

    private void ApplyFacingVisual()
    {
        if (spriteRenderer != null)
        {
            spriteRenderer.flipX = facingDirection == FacingDirection.Left;
        }
    }

    private void StopHorizontalMotion()
    {
        if (body == null)
        {
            return;
        }

        var velocity = body.linearVelocity;
        velocity.x = 0f;
        body.linearVelocity = velocity;
    }

    private bool HasGroundSupport()
    {
        if (bodyCollider == null)
        {
            return false;
        }

        return GroundConnectivity2D.IsGrounded(bodyCollider, groundCheckDistance, groundHits, ShouldIgnoreGroundHit);
    }

    private bool IsGrounded()
    {
        return TryGetGroundContact(out _);
    }

    private bool TryGetGroundContact(out ContactPoint2D groundContact)
    {
        groundContact = default;
        if (body == null || bodyCollider == null)
        {
            return false;
        }

        var hitCount = body.GetContacts(CreateSolidContactFilter(), groundContacts);
        if (hitCount <= 0)
        {
            return false;
        }

        var bodyBottomY = bodyCollider.bounds.min.y;
        var maxGroundContactY = bodyBottomY + groundedContactBottomTolerance;
        for (var i = 0; i < hitCount; i++)
        {
            var contact = groundContacts[i];
            var hitCollider = GetOtherContactCollider(contact);
            if (ShouldIgnoreGroundHit(hitCollider))
            {
                continue;
            }

            if (Mathf.Abs(contact.normal.y) <= MinGroundContactNormalY)
            {
                continue;
            }

            if (contact.point.y > maxGroundContactY)
            {
                continue;
            }

            groundContact = contact;
            return true;
        }

        return false;
    }

    private static Vector2 GetGroundNormal(ContactPoint2D contact)
    {
        var groundNormal = contact.normal;
        return groundNormal.y >= 0f ? groundNormal : -groundNormal;
    }

    private bool TryGetClosestGroundSupportDistance(out float closestDistance)
    {
        closestDistance = float.PositiveInfinity;
        if (bodyCollider == null)
        {
            return false;
        }

        var hitCount = bodyCollider.Cast(Vector2.down, CreateSolidContactFilter(), groundHits, groundCheckDistance);
        var foundHit = false;
        for (var i = 0; i < hitCount; i++)
        {
            var hit = groundHits[i];
            if (ShouldIgnoreGroundHit(hit.collider) || hit.normal.y <= MinGroundContactNormalY)
            {
                continue;
            }

            if (!foundHit || hit.distance < closestDistance)
            {
                closestDistance = hit.distance;
                foundHit = true;
            }
        }

        return foundHit;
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

    private Collider2D GetOtherContactCollider(ContactPoint2D contact)
    {
        if (contact.collider != null && contact.collider != bodyCollider)
        {
            return contact.collider;
        }

        if (contact.otherCollider != null && contact.otherCollider != bodyCollider)
        {
            return contact.otherCollider;
        }

        return null;
    }

    private ContactFilter2D CreateSolidContactFilter()
    {
        return new ContactFilter2D
        {
            useTriggers = false
        };
    }

    private void LogLandingDecision()
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (!enableGroundingDebugLogs || body == null)
        {
            return;
        }

        var hasGroundSupport = HasGroundSupport();
        var supportDistanceText = TryGetClosestGroundSupportDistance(out var supportDistance)
            ? supportDistance.ToString("F3")
            : "none";
        Debug.Log(
            $"[AmbushRabbitEnemy] landing state={currentState} velY={body.linearVelocity.y:F3} hasGroundSupport={hasGroundSupport} supportDistance={supportDistanceText} isGrounded={IsGrounded()} pos={transform.position}",
            this);
#endif
    }

    private bool IsPlayerInsideDetectionZone()
    {
        if (detectionZone == null || !detectionZone.enabled || player == null || player.IsDead)
        {
            return false;
        }

        var filter = new ContactFilter2D
        {
            useTriggers = true
        };

        var hitCount = detectionZone.Overlap(filter, overlapResults);
        for (var i = 0; i < hitCount; i++)
        {
            var collider = overlapResults[i];
            if (collider == null)
            {
                continue;
            }

            var foundPlayer = collider.GetComponent<PlayerController>() ??
                              collider.attachedRigidbody?.GetComponent<PlayerController>() ??
                              collider.GetComponentInParent<PlayerController>();
            if (foundPlayer == null || foundPlayer != player)
            {
                continue;
            }

            var manager = TimeRewindManager.Instance;
            return manager == null || manager.ShouldAdvanceWorldSimulation(foundPlayer);
        }

        return false;
    }

    private void ApplyDetectionRadius()
    {
        if (detectionZone != null)
        {
            detectionZone.radius = detectionRadius;
        }
    }

    private int GetFacingSign()
    {
        return facingDirection == FacingDirection.Right ? 1 : -1;
    }

    private static VisualState MapVisualState(State state)
    {
        return state switch
        {
            State.Hidden => VisualState.Hidden,
            State.Activating => VisualState.Activate,
            State.ActiveIdle => VisualState.Idle,
            State.HorizontalJump => VisualState.HorizontalJump,
            State.SmallHorizontalJump => VisualState.HorizontalJump,
            State.AttackWindup => VisualState.AttackWindup,
            State.AttackJump => VisualState.AttackJump,
            State.AttackRecovery => VisualState.AttackRecovery,
            State.Dead => VisualState.Dead,
            _ => VisualState.Idle
        };
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.35f, 0.95f, 0.5f, 0.75f);
        Gizmos.DrawWireSphere(transform.position, detectionRadius);
    }
}
