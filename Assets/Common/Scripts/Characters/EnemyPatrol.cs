using UnityEngine;
using UnityEngine.Rendering;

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
        public Vector2 LinearVelocity;
        public float AngularVelocity;
        public float GravityScale;
        public bool Simulated;
        public HorizontalDirection FacingDirection;
        public bool IsPresentInTimeline;
        public bool IsDead;
        public bool IsGroundedForAnimation;
        public bool IsDeathFlightActive;
        public bool IsDeathVisualActive;
        public bool ColliderEnabled;
        public bool SpriteVisible;
        public bool IsCannonEjecting;
        public bool IsBehindBarrelVisual;
        public float EjectionElapsedTime;
        public Vector2 EjectionStartPosition;
        public Vector2 EjectionDirection;
        public float EjectionDistance;
        public float EjectionDuration;
        public float EjectionVisualClearanceDistance;
        public float EjectionInitialSpeed;
    }

    private sealed class SnapshotCodec : IRewindStateCodec<Snapshot>
    {
        private const int DynamicsMask = 1;
        private const int LifecycleMask = 2;
        private const int EjectionMask = 4;

        public string CodecId => "enemy-patrol/v1";
        public int Version => 1;
        public int KeyframeInterval => 300;

        public bool StatesEqual(in Snapshot before, in Snapshot after)
        {
            return DynamicsEqual(in before, in after) && LifecycleEqual(in before, in after) && EjectionEqual(in before, in after);
        }

        public void WriteKeyframe(in Snapshot before, in Snapshot after, RewindStateWriter writer)
        {
            WriteSnapshot(in before, writer);
            WriteSnapshot(in after, writer);
        }

        public void WriteDifference(in Snapshot before, in Snapshot after, RewindStateWriter writer)
        {
            var mask = 0;
            if (!DynamicsEqual(in before, in after)) mask |= DynamicsMask;
            if (!LifecycleEqual(in before, in after)) mask |= LifecycleMask;
            if (!EjectionEqual(in before, in after)) mask |= EjectionMask;
            writer.WriteByte((byte)mask);
            if ((mask & DynamicsMask) != 0) WriteDynamics(in before, in after, writer);
            if ((mask & LifecycleMask) != 0) WriteLifecycle(in before, in after, writer);
            if ((mask & EjectionMask) != 0) WriteEjection(in before, in after, writer);
        }

        public void ApplyKeyframe(ref Snapshot state, ref RewindStateReader reader, bool forward)
        {
            var before = ReadSnapshot(ref reader);
            var after = ReadSnapshot(ref reader);
            state = forward ? after : before;
        }

        public void ApplyDifference(ref Snapshot state, ref RewindStateReader reader, bool forward)
        {
            var mask = reader.ReadByte();
            if ((mask & DynamicsMask) != 0) ReadDynamics(ref state, ref reader, forward);
            if ((mask & LifecycleMask) != 0) ReadLifecycle(ref state, ref reader, forward);
            if ((mask & EjectionMask) != 0) ReadEjection(ref state, ref reader, forward);
        }

        private static bool DynamicsEqual(in Snapshot a, in Snapshot b) =>
            a.LinearVelocity == b.LinearVelocity && a.AngularVelocity == b.AngularVelocity && a.GravityScale == b.GravityScale &&
            a.Simulated == b.Simulated && a.FacingDirection == b.FacingDirection && a.IsGroundedForAnimation == b.IsGroundedForAnimation;
        private static bool LifecycleEqual(in Snapshot a, in Snapshot b) =>
            a.IsPresentInTimeline == b.IsPresentInTimeline && a.IsDead == b.IsDead && a.IsDeathFlightActive == b.IsDeathFlightActive &&
            a.IsDeathVisualActive == b.IsDeathVisualActive && a.ColliderEnabled == b.ColliderEnabled && a.SpriteVisible == b.SpriteVisible;
        private static bool EjectionEqual(in Snapshot a, in Snapshot b) =>
            a.IsCannonEjecting == b.IsCannonEjecting && a.IsBehindBarrelVisual == b.IsBehindBarrelVisual &&
            a.EjectionElapsedTime == b.EjectionElapsedTime && a.EjectionStartPosition == b.EjectionStartPosition &&
            a.EjectionDirection == b.EjectionDirection && a.EjectionDistance == b.EjectionDistance && a.EjectionDuration == b.EjectionDuration &&
            a.EjectionVisualClearanceDistance == b.EjectionVisualClearanceDistance && a.EjectionInitialSpeed == b.EjectionInitialSpeed;

        private static void WriteSnapshot(in Snapshot value, RewindStateWriter writer)
        {
            writer.WriteVector2(value.LinearVelocity); writer.WriteSingle(value.AngularVelocity); writer.WriteSingle(value.GravityScale);
            writer.WriteBool(value.Simulated); writer.WriteByte((byte)value.FacingDirection); writer.WriteBool(value.IsPresentInTimeline);
            writer.WriteBool(value.IsDead); writer.WriteBool(value.IsGroundedForAnimation); writer.WriteBool(value.IsDeathFlightActive);
            writer.WriteBool(value.IsDeathVisualActive); writer.WriteBool(value.ColliderEnabled); writer.WriteBool(value.SpriteVisible);
            writer.WriteBool(value.IsCannonEjecting); writer.WriteBool(value.IsBehindBarrelVisual); writer.WriteSingle(value.EjectionElapsedTime);
            writer.WriteVector2(value.EjectionStartPosition); writer.WriteVector2(value.EjectionDirection); writer.WriteSingle(value.EjectionDistance);
            writer.WriteSingle(value.EjectionDuration); writer.WriteSingle(value.EjectionVisualClearanceDistance); writer.WriteSingle(value.EjectionInitialSpeed);
        }

        private static Snapshot ReadSnapshot(ref RewindStateReader reader) => new()
        {
            LinearVelocity = reader.ReadVector2(), AngularVelocity = reader.ReadSingle(), GravityScale = reader.ReadSingle(),
            Simulated = reader.ReadBool(), FacingDirection = (HorizontalDirection)reader.ReadByte(), IsPresentInTimeline = reader.ReadBool(),
            IsDead = reader.ReadBool(), IsGroundedForAnimation = reader.ReadBool(), IsDeathFlightActive = reader.ReadBool(),
            IsDeathVisualActive = reader.ReadBool(), ColliderEnabled = reader.ReadBool(), SpriteVisible = reader.ReadBool(),
            IsCannonEjecting = reader.ReadBool(), IsBehindBarrelVisual = reader.ReadBool(), EjectionElapsedTime = reader.ReadSingle(),
            EjectionStartPosition = reader.ReadVector2(), EjectionDirection = reader.ReadVector2(), EjectionDistance = reader.ReadSingle(),
            EjectionDuration = reader.ReadSingle(), EjectionVisualClearanceDistance = reader.ReadSingle(), EjectionInitialSpeed = reader.ReadSingle()
        };

        private static void WriteDynamics(in Snapshot before, in Snapshot after, RewindStateWriter writer)
        {
            WritePair(before.LinearVelocity, after.LinearVelocity, writer); WritePair(before.AngularVelocity, after.AngularVelocity, writer);
            WritePair(before.GravityScale, after.GravityScale, writer); WritePair(before.Simulated, after.Simulated, writer);
            writer.WriteByte((byte)before.FacingDirection); writer.WriteByte((byte)after.FacingDirection); WritePair(before.IsGroundedForAnimation, after.IsGroundedForAnimation, writer);
        }
        private static void ReadDynamics(ref Snapshot state, ref RewindStateReader reader, bool forward)
        {
            state.LinearVelocity = ReadPairVector2(ref reader, forward); state.AngularVelocity = ReadPairSingle(ref reader, forward);
            state.GravityScale = ReadPairSingle(ref reader, forward); state.Simulated = ReadPairBool(ref reader, forward);
            var beforeFacing = (HorizontalDirection)reader.ReadByte(); var afterFacing = (HorizontalDirection)reader.ReadByte(); state.FacingDirection = forward ? afterFacing : beforeFacing;
            state.IsGroundedForAnimation = ReadPairBool(ref reader, forward);
        }
        private static void WriteLifecycle(in Snapshot before, in Snapshot after, RewindStateWriter writer)
        {
            WritePair(before.IsPresentInTimeline, after.IsPresentInTimeline, writer); WritePair(before.IsDead, after.IsDead, writer);
            WritePair(before.IsDeathFlightActive, after.IsDeathFlightActive, writer); WritePair(before.IsDeathVisualActive, after.IsDeathVisualActive, writer);
            WritePair(before.ColliderEnabled, after.ColliderEnabled, writer); WritePair(before.SpriteVisible, after.SpriteVisible, writer);
        }
        private static void ReadLifecycle(ref Snapshot state, ref RewindStateReader reader, bool forward)
        {
            state.IsPresentInTimeline = ReadPairBool(ref reader, forward); state.IsDead = ReadPairBool(ref reader, forward);
            state.IsDeathFlightActive = ReadPairBool(ref reader, forward); state.IsDeathVisualActive = ReadPairBool(ref reader, forward);
            state.ColliderEnabled = ReadPairBool(ref reader, forward); state.SpriteVisible = ReadPairBool(ref reader, forward);
        }
        private static void WriteEjection(in Snapshot before, in Snapshot after, RewindStateWriter writer)
        {
            WritePair(before.IsCannonEjecting, after.IsCannonEjecting, writer); WritePair(before.IsBehindBarrelVisual, after.IsBehindBarrelVisual, writer);
            WritePair(before.EjectionElapsedTime, after.EjectionElapsedTime, writer); WritePair(before.EjectionStartPosition, after.EjectionStartPosition, writer);
            WritePair(before.EjectionDirection, after.EjectionDirection, writer); WritePair(before.EjectionDistance, after.EjectionDistance, writer);
            WritePair(before.EjectionDuration, after.EjectionDuration, writer); WritePair(before.EjectionVisualClearanceDistance, after.EjectionVisualClearanceDistance, writer);
            WritePair(before.EjectionInitialSpeed, after.EjectionInitialSpeed, writer);
        }
        private static void ReadEjection(ref Snapshot state, ref RewindStateReader reader, bool forward)
        {
            state.IsCannonEjecting = ReadPairBool(ref reader, forward); state.IsBehindBarrelVisual = ReadPairBool(ref reader, forward);
            state.EjectionElapsedTime = ReadPairSingle(ref reader, forward); state.EjectionStartPosition = ReadPairVector2(ref reader, forward);
            state.EjectionDirection = ReadPairVector2(ref reader, forward); state.EjectionDistance = ReadPairSingle(ref reader, forward);
            state.EjectionDuration = ReadPairSingle(ref reader, forward); state.EjectionVisualClearanceDistance = ReadPairSingle(ref reader, forward);
            state.EjectionInitialSpeed = ReadPairSingle(ref reader, forward);
        }
        private static void WritePair(Vector2 before, Vector2 after, RewindStateWriter writer) { writer.WriteVector2(before); writer.WriteVector2(after); }
        private static void WritePair(float before, float after, RewindStateWriter writer) { writer.WriteSingle(before); writer.WriteSingle(after); }
        private static void WritePair(bool before, bool after, RewindStateWriter writer) { writer.WriteBool(before); writer.WriteBool(after); }
        private static Vector2 ReadPairVector2(ref RewindStateReader reader, bool forward) { var before = reader.ReadVector2(); var after = reader.ReadVector2(); return forward ? after : before; }
        private static float ReadPairSingle(ref RewindStateReader reader, bool forward) { var before = reader.ReadSingle(); var after = reader.ReadSingle(); return forward ? after : before; }
        private static bool ReadPairBool(ref RewindStateReader reader, bool forward) { var before = reader.ReadBool(); var after = reader.ReadBool(); return forward ? after : before; }
    }

    [SerializeField] private float moveSpeed = 2.5f;
    [SerializeField] private float groundCheckDistance = 0.12f;
    [SerializeField] private float obstacleCheckDistance = 0.08f;
    [SerializeField, Range(0f, 89f)] private float maxWalkableSlopeAngle = 50f;
    [SerializeField, Range(0f, 1f)] private float wallBounceSpeedRetention = 0.7f;
    [SerializeField, Min(0f)] private float minimumWallBounceHorizontalSpeed = 2.5f;
    [SerializeField, Range(0f, 1f)] private float groundBounceSpeedRetention = 0.5f;
    [SerializeField, Min(0f)] private float minimumGroundBounceVerticalSpeed = 0.5f;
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
    [SerializeField] private AudioClip[] landingClips;

    private readonly RaycastHit2D[] groundHits = new RaycastHit2D[4];
    private readonly RaycastHit2D[] obstacleHits = new RaycastHit2D[4];
    private readonly RaycastHit2D[] supportHits = new RaycastHit2D[8];
    private RewindStateTimeline<Snapshot> history;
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
    private bool referencesInitialized;
    private bool hadGroundMovementSupportLastFrame;
    private bool hasObservedLandingGroundState;
    private bool wasGroundedForLanding;
    private Vector2 airborneVelocityBeforeSimulation;
    private bool hasAirborneVelocityBeforeSimulation;
    private float downwardVelocityBeforeGroundContact;
    private bool hasDownwardVelocityBeforeGroundContact;
    private bool groundCollisionHandledSinceLastFixedUpdate;
    private bool rewindEndSimulatedState = true;
    private Vector2 rewindEndLinearVelocity;
    private float rewindEndAngularVelocity;
    private bool hasRewindEndVelocity;
    private bool isCannonEjecting;
    private bool isBehindBarrelVisual;
    private float ejectionElapsedTime;
    private Vector2 ejectionStartPosition;
    private Vector2 ejectionDirection = Vector2.right;
    private float ejectionDistance;
    private float ejectionDuration;
    private float ejectionVisualClearanceDistance;
    private float ejectionInitialSpeed;
    private SpriteRenderer ejectionBarrelRenderer;
    private SortingGroup ejectionCannonSortingGroup;
    private readonly CannonEjectionVisualState ejectionVisualState = new();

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
        rewindEndSimulatedState = body != null && body.simulated;
        CacheRewindEndVelocity();
        ApplyFacingVisual();
        EnsureBuffer();
    }

    private void OnEnable()
    {
        hasObservedLandingGroundState = false;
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
        groundCollisionHandledSinceLastFixedUpdate = false;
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

        if (isCannonEjecting)
        {
            AdvanceCannonEjection(Time.fixedDeltaTime);
            return;
        }

        if (!body.simulated)
        {
            ApplySpawnTimelinePresence();
        }

        if (IsDead)
        {
            isGroundedForAnimation = false;
            UpdateDeathFlightState();
            hadGroundMovementSupportLastFrame = false;
            return;
        }

        var minimumWalkableGroundNormalY = GroundConnectivity2D.GetMinimumGroundNormalYForSlopeAngle(maxWalkableSlopeAngle);
        var hasGroundMovementSupport = HasGroundMovementSupport(minimumWalkableGroundNormalY);
        UpdateLandingSound(hasGroundMovementSupport);
        isGroundedForAnimation = hasGroundMovementSupport;
        var velocity = body.linearVelocity;
        if (velocity.y < -0.0001f)
        {
            downwardVelocityBeforeGroundContact = velocity.y;
            hasDownwardVelocityBeforeGroundContact = true;
        }
        else if (!hasGroundMovementSupport)
        {
            hasDownwardVelocityBeforeGroundContact = false;
        }

        hasAirborneVelocityBeforeSimulation = !hasGroundMovementSupport &&
            velocity.sqrMagnitude > 0.0001f;
        if (hasAirborneVelocityBeforeSimulation)
        {
            airborneVelocityBeforeSimulation = velocity;
        }

        if (hasGroundMovementSupport)
        {
            // Resolve every patrol decision against the direction at the start of
            // this physics tick. Changing facing during one probe must not make a
            // later probe inspect the opposite side and immediately undo it.
            var facingSignAtFrameStart = GetFacingSign();
            var traversedConnectedStepAhead = false;
            var shouldTurnForSteepSlope = IsForwardSlopeTooSteep(
                minimumWalkableGroundNormalY,
                facingSignAtFrameStart);
            var isBlockedAhead = !shouldTurnForSteepSlope && IsBlockedAhead(
                minimumWalkableGroundNormalY,
                facingSignAtFrameStart);
            var shouldTurn = shouldTurnForSteepSlope;
            if (isBlockedAhead)
            {
                traversedConnectedStepAhead = TryTraverseConnectedStepAhead(facingSignAtFrameStart);
                if (!traversedConnectedStepAhead)
                {
                    shouldTurn = true;
                }
            }

            if (!shouldTurnForSteepSlope &&
                !traversedConnectedStepAhead &&
                platformEdgeBehavior == PlatformEdgeBehavior.TurnBack &&
                !HasConnectedGroundAhead(minimumWalkableGroundNormalY, facingSignAtFrameStart))
            {
                shouldTurn = true;
            }

            if (shouldTurn)
            {
                SetFacingDirection(new Vector2(-facingSignAtFrameStart, 0f));
            }

            velocity.x = moveSpeed * GetFacingSign() + GetPlatformCompensationVelocityX();
            if (TryGetGroundSurfaceNormal(minimumWalkableGroundNormalY, out var groundNormal))
            {
                velocity.y = velocity.x * -groundNormal.x / groundNormal.y;
            }
            else
            {
                velocity.y = 0f;
            }

            body.gravityScale = 0f;
        }
        else
        {
            body.gravityScale = defaultGravityScale;
        }

        body.linearVelocity = velocity;
        hadGroundMovementSupportLastFrame = hasGroundMovementSupport;
        UpdateCannonEjectionVisualClearance();
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        EnsureReferences();
        TryApplyAirborneWallBounce(collision);
        TryApplyGroundBounce(collision);
    }

    private void TryApplyAirborneWallBounce(Collision2D collision)
    {
        if (!CanApplyAirborneWallBounce(collision))
        {
            return;
        }

        var wallNormal = GetAirborneWallNormal(collision);
        var reflectedVelocity = Vector2.Reflect(airborneVelocityBeforeSimulation, wallNormal);
        if (reflectedVelocity.sqrMagnitude <= 0.0001f)
        {
            return;
        }

        var velocity = body.linearVelocity;
        velocity.x = reflectedVelocity.x * wallBounceSpeedRetention;
        if (!groundCollisionHandledSinceLastFixedUpdate)
        {
            velocity.y = airborneVelocityBeforeSimulation.y;
        }

        body.linearVelocity = ApplyMinimumWallBounceHorizontalSpeed(velocity, wallNormal);
        body.WakeUp();
        SetFacingDirection(body.linearVelocity);
    }

    private void TryApplyGroundBounce(Collision2D collision)
    {
        if (!CanApplyGroundBounce(collision))
        {
            return;
        }

        groundCollisionHandledSinceLastFixedUpdate = true;
        var bounceSpeed = -downwardVelocityBeforeGroundContact * groundBounceSpeedRetention;
        var velocity = body.linearVelocity;
        hasDownwardVelocityBeforeGroundContact = false;
        if (bounceSpeed < minimumGroundBounceVerticalSpeed)
        {
            velocity.y = 0f;
            body.linearVelocity = velocity;
            return;
        }

        velocity.y = bounceSpeed;
        body.linearVelocity = velocity;
        body.WakeUp();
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
        CacheRewindEndVelocity();
        hadGroundMovementSupportLastFrame = false;
        SetLandingGroundStateWithoutSound(false);
    }

    public void BeginCannonLaunch(
        Transform muzzleTransform,
        Vector2 direction,
        float initialSpeed,
        CannonEjectionSettings settings)
    {
        EnsureReferences();
        settings.Validate();

        var launchDirection = CannonEjectionUtility.NormalizeDirection(direction);
        if (!settings.IsEnabled || muzzleTransform == null)
        {
            if (muzzleTransform != null)
            {
                body.position = muzzleTransform.position;
            }

            Launch(launchDirection, initialSpeed);
            return;
        }

        isPresentInTimeline = true;
        isDead = false;
        deathFlightActive = false;
        deathVisualActive = false;
        isGroundedForAnimation = false;
        isSpawnedInTimeline = true;
        SetFacingDirection(launchDirection);
        ejectionDirection = launchDirection;
        ejectionDistance = settings.distance;
        ejectionDuration = settings.duration;
        ejectionVisualClearanceDistance = settings.visualClearanceDistance;
        ejectionInitialSpeed = Mathf.Max(0f, initialSpeed);
        ejectionStartPosition = CannonEjectionUtility.GetStartPosition(muzzleTransform.position, launchDirection, settings);
        ejectionElapsedTime = 0f;
        ejectionBarrelRenderer = CannonEjectionUtility.FindBarrelRenderer(muzzleTransform);
        ejectionCannonSortingGroup = CannonEjectionUtility.FindCannonSortingGroup(muzzleTransform);
        isCannonEjecting = true;
        isBehindBarrelVisual = true;
        transform.position = ejectionStartPosition;
        body.position = ejectionStartPosition;
        body.linearVelocity = Vector2.zero;
        body.angularVelocity = 0f;
        body.gravityScale = defaultGravityScale;
        body.simulated = false;
        rewindEndSimulatedState = false;
        hadGroundMovementSupportLastFrame = false;
        SetLandingGroundStateWithoutSound(false);
        ApplySpawnTimelinePresence();
        ejectionVisualState.PlaceBehindBarrel(transform, ejectionCannonSortingGroup, ejectionBarrelRenderer);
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
            bodyCollider.enabled = shouldBePresent && !IsDead && !isCannonEjecting;
        }

        if (spriteRenderer != null)
        {
            spriteRenderer.enabled = shouldBePresent && (!IsDead || deathVisualActive);
        }

        var manager = TimeRewindManager.Instance;
        var shouldSimulate = shouldBePresent &&
            (!IsDead || deathFlightActive) &&
            !isCannonEjecting &&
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

        if (isCannonEjecting)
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
        CacheRewindEndVelocity();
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
        if (history == null)
        {
            return;
        }

        history.Capture(CreateSnapshot());
    }

    private Snapshot CreateSnapshot() => new()
    {
        LinearVelocity = body.linearVelocity,
        AngularVelocity = body.angularVelocity,
        GravityScale = body.gravityScale,
        Simulated = body.simulated,
        FacingDirection = facingDirection,
        IsPresentInTimeline = isPresentInTimeline,
        IsDead = IsDead,
        IsGroundedForAnimation = isGroundedForAnimation,
        IsDeathFlightActive = deathFlightActive,
        IsDeathVisualActive = deathVisualActive,
        ColliderEnabled = bodyCollider != null && bodyCollider.enabled,
        SpriteVisible = spriteRenderer != null && spriteRenderer.enabled,
        IsCannonEjecting = isCannonEjecting,
        IsBehindBarrelVisual = isBehindBarrelVisual,
        EjectionElapsedTime = ejectionElapsedTime,
        EjectionStartPosition = ejectionStartPosition,
        EjectionDirection = ejectionDirection,
        EjectionDistance = ejectionDistance,
        EjectionDuration = ejectionDuration,
        EjectionVisualClearanceDistance = ejectionVisualClearanceDistance,
        EjectionInitialSpeed = ejectionInitialSpeed
    };

    public void StepBackward()
    {
        EnsureReferences();
        var snapshot = CreateSnapshot();
        if (history == null || !history.Restore(stepBackward: true, ref snapshot))
        {
            return;
        }

        ApplySnapshot(snapshot);
    }

    public void StepForward()
    {
        EnsureReferences();
        var snapshot = CreateSnapshot();
        if (history == null || !history.Restore(stepBackward: false, ref snapshot))
        {
            return;
        }

        ApplySnapshot(snapshot);
    }

    private void ApplySnapshot(in Snapshot snapshot)
    {
        body.linearVelocity = snapshot.LinearVelocity;
        body.angularVelocity = snapshot.AngularVelocity;
        body.gravityScale = snapshot.GravityScale;
        rewindEndSimulatedState = snapshot.Simulated;
        rewindEndLinearVelocity = snapshot.LinearVelocity;
        rewindEndAngularVelocity = snapshot.AngularVelocity;
        hasRewindEndVelocity = true;
        facingDirection = snapshot.FacingDirection;
        isPresentInTimeline = snapshot.IsPresentInTimeline;
        isDead = snapshot.IsDead;
        isGroundedForAnimation = snapshot.IsGroundedForAnimation;
        deathFlightActive = snapshot.IsDeathFlightActive;
        deathVisualActive = snapshot.IsDeathVisualActive;
        isCannonEjecting = snapshot.IsCannonEjecting;
        isBehindBarrelVisual = snapshot.IsBehindBarrelVisual;
        ejectionElapsedTime = snapshot.EjectionElapsedTime;
        ejectionStartPosition = snapshot.EjectionStartPosition;
        ejectionDirection = CannonEjectionUtility.NormalizeDirection(snapshot.EjectionDirection);
        ejectionDistance = snapshot.EjectionDistance;
        ejectionDuration = snapshot.EjectionDuration;
        ejectionVisualClearanceDistance = snapshot.EjectionVisualClearanceDistance;
        ejectionInitialSpeed = snapshot.EjectionInitialSpeed;
        hadGroundMovementSupportLastFrame = snapshot.IsGroundedForAnimation;
        SetLandingGroundStateWithoutSound(snapshot.IsGroundedForAnimation);
        ApplyFacingVisual();

        if (bodyCollider != null)
        {
            bodyCollider.enabled = isSpawnedInTimeline && snapshot.ColliderEnabled && !isCannonEjecting;
        }

        if (spriteRenderer != null)
        {
            spriteRenderer.enabled = isSpawnedInTimeline && snapshot.SpriteVisible;
        }

        // Keep physics paused while the timeline is being restored. The captured
        // state is re-enabled by OnRewindEnd after the rewind manager releases it.
        body.simulated = false;
        ApplyCannonEjectionVisualState();
    }

    public void OnRewindStart()
    {
        EnsureReferences();
        history?.BeginRestore(TimeRewindManager.Instance != null ? TimeRewindManager.Instance.CurrentTimelineFrameId : -1);
        CacheRewindEndVelocity();
        ApplyTimeControlPauseState();
    }

    public void OnRewindEnd()
    {
        EnsureReferences();
        if (isCannonEjecting)
        {
            body.linearVelocity = Vector2.zero;
            body.angularVelocity = 0f;
            body.simulated = false;
            if (bodyCollider != null)
            {
                bodyCollider.enabled = false;
            }

            ApplyCannonEjectionVisualState();
            return;
        }

        var manager = TimeRewindManager.Instance;
        var shouldResumeSimulation = rewindEndSimulatedState &&
            IsPresentInTimeline &&
            (!IsDead || deathFlightActive) &&
            (manager == null || manager.ShouldAdvanceWorldSimulation(this));
        body.simulated = shouldResumeSimulation;
        if (shouldResumeSimulation && hasRewindEndVelocity)
        {
            body.linearVelocity = rewindEndLinearVelocity;
            body.angularVelocity = rewindEndAngularVelocity;
            body.WakeUp();
        }
        else if (!IsPresentInTimeline)
        {
            body.linearVelocity = Vector2.zero;
            body.angularVelocity = 0f;
        }

        hadGroundMovementSupportLastFrame = false;
        hasAirborneVelocityBeforeSimulation = false;
        hasDownwardVelocityBeforeGroundContact = false;
        groundCollisionHandledSinceLastFixedUpdate = false;
    }

    private void OnValidate()
    {
        maxWalkableSlopeAngle = Mathf.Clamp(maxWalkableSlopeAngle, 0f, 89f);
        wallBounceSpeedRetention = Mathf.Clamp01(wallBounceSpeedRetention);
        minimumWallBounceHorizontalSpeed = Mathf.Max(0f, minimumWallBounceHorizontalSpeed);
        groundBounceSpeedRetention = Mathf.Clamp01(groundBounceSpeedRetention);
        minimumGroundBounceVerticalSpeed = Mathf.Max(0f, minimumGroundBounceVerticalSpeed);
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
        hasAirborneVelocityBeforeSimulation = false;
        hasDownwardVelocityBeforeGroundContact = false;
        groundCollisionHandledSinceLastFixedUpdate = false;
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
            ejectionInitialSpeed);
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
        Launch(ejectionDirection, ejectionInitialSpeed);
    }

    private void UpdateCannonEjectionVisualClearance()
    {
        if (!isBehindBarrelVisual || isCannonEjecting)
        {
            return;
        }

        var muzzlePosition = ejectionStartPosition + ejectionDirection * ejectionDistance;
        var distanceBeyondMuzzle = Vector2.Dot(body.position - muzzlePosition, ejectionDirection);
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

    private void CacheRewindEndVelocity()
    {
        if (body == null)
        {
            return;
        }

        rewindEndLinearVelocity = body.linearVelocity;
        rewindEndAngularVelocity = body.angularVelocity;
        hasRewindEndVelocity = true;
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
        if (history != null)
        {
            return;
        }

        var manager = TimeRewindManager.Instance;
        if (manager != null)
        {
            history = new RewindStateTimeline<Snapshot>(this, manager.HistoryStore, new SnapshotCodec());
        }
    }

    private bool TryGetGroundSurfaceNormal(float minimumGroundNormalY, out Vector2 surfaceNormal)
    {
        surfaceNormal = Vector2.up;
        if (bodyCollider == null || !bodyCollider.enabled)
        {
            return false;
        }

        var hitCount = bodyCollider.Cast(
            Vector2.down,
            new ContactFilter2D { useTriggers = false },
            groundHits,
            groundCheckDistance);
        var bestNormalY = minimumGroundNormalY;
        var foundGroundNormal = false;
        for (var i = 0; i < hitCount; i++)
        {
            var hit = groundHits[i];
            if (ShouldIgnoreGroundHit(hit.collider) ||
                !GroundConnectivity2D.IsWalkableGroundNormal(hit.normal, minimumGroundNormalY) ||
                (foundGroundNormal && hit.normal.y <= bestNormalY))
            {
                continue;
            }

            bestNormalY = hit.normal.y;
            surfaceNormal = hit.normal;
            foundGroundNormal = true;
        }

        return foundGroundNormal;
    }

    private bool HasGroundMovementSupport(float minimumGroundNormalY)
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
            ShouldIgnoreGroundHit,
            minimumGroundNormalY);
    }

    private bool HasConnectedGroundAhead(float minimumGroundNormalY, int horizontalSign)
    {
        return GroundConnectivity2D.HasConnectedGroundAhead(
                   bodyCollider,
                   groundCheckDistance,
                   verticalConnectivityTolerance,
                   verticalConnectivityProbeInset,
                   horizontalSign,
                   obstacleCheckDistance,
                   supportHits,
                   ShouldIgnoreGroundHit,
                   minimumGroundNormalY) ||
               GroundConnectivity2D.HasWalkableSlopeAhead(
                   bodyCollider,
                   groundCheckDistance,
                   verticalConnectivityProbeInset,
                   horizontalSign,
                   obstacleCheckDistance,
                   maxWalkableSlopeAngle,
                   supportHits,
                   ShouldIgnoreGroundHit,
                   minimumGroundNormalY);
    }

    private bool TryTraverseConnectedStepAhead(int horizontalSign)
    {
        var traversed = GroundConnectivity2D.TryTraverseConnectedStepAhead(
            body,
            bodyCollider,
            groundCheckDistance,
            verticalConnectivityTolerance,
            verticalConnectivityProbeInset,
            horizontalSign,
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
        return GroundConnectivity2D.IsGrounded(
            bodyCollider,
            groundCheckDistance,
            groundHits,
            ShouldIgnoreGroundHit,
            GroundConnectivity2D.GetMinimumGroundNormalYForSlopeAngle(maxWalkableSlopeAngle));
    }

    private bool CanApplyAirborneWallBounce(Collision2D collision)
    {
        if (collision == null ||
            IsDead ||
            !IsPresentInTimeline ||
            body == null ||
            !body.simulated ||
            !hasAirborneVelocityBeforeSimulation)
        {
            return false;
        }

        var otherCollider = collision.collider;
        if (ShouldIgnoreAirborneWallBounceHit(otherCollider))
        {
            return false;
        }

        for (var i = 0; i < collision.contactCount; i++)
        {
            var normal = collision.GetContact(i).normal;
            if (IsAirborneWallNormal(normal))
            {
                return true;
            }
        }

        return false;
    }

    private bool CanApplyGroundBounce(Collision2D collision)
    {
        if (collision == null ||
            IsDead ||
            !IsPresentInTimeline ||
            body == null ||
            !body.simulated ||
            !hasDownwardVelocityBeforeGroundContact)
        {
            return false;
        }

        if (ShouldIgnoreGroundBounceHit(collision.collider))
        {
            return false;
        }

        for (var i = 0; i < collision.contactCount; i++)
        {
            if (IsGroundBounceNormal(collision.GetContact(i).normal))
            {
                return true;
            }
        }

        return false;
    }

    private Vector2 GetAirborneWallNormal(Collision2D collision)
    {
        for (var i = 0; i < collision.contactCount; i++)
        {
            var normal = collision.GetContact(i).normal;
            if (IsAirborneWallNormal(normal))
            {
                return normal;
            }
        }

        return Vector2.right;
    }

    private static bool IsAirborneWallNormal(Vector2 normal)
    {
        return Mathf.Abs(normal.x) > 0.5f &&
            Mathf.Abs(normal.x) > Mathf.Abs(normal.y);
    }

    private static bool IsGroundBounceNormal(Vector2 normal)
    {
        return normal.y > 0.5f && Mathf.Abs(normal.y) > Mathf.Abs(normal.x);
    }

    private Vector2 ApplyMinimumWallBounceHorizontalSpeed(Vector2 bouncedVelocity, Vector2 wallNormal)
    {
        if (Mathf.Abs(bouncedVelocity.x) >= minimumWallBounceHorizontalSpeed)
        {
            return bouncedVelocity;
        }

        var horizontalDirection = Mathf.Abs(bouncedVelocity.x) > 0.0001f
            ? Mathf.Sign(bouncedVelocity.x)
            : Mathf.Sign(wallNormal.x);
        bouncedVelocity.x = horizontalDirection * minimumWallBounceHorizontalSpeed;
        return bouncedVelocity;
    }

    private bool ShouldIgnoreAirborneWallBounceHit(Collider2D hitCollider)
    {
        if (hitCollider == null || hitCollider == bodyCollider)
        {
            return true;
        }

        if (hitCollider.GetComponent<PlayerController>() != null ||
            hitCollider.GetComponentInParent<PlayerController>() != null)
        {
            return true;
        }

        if (CommonEnemyResolver.TryResolve(hitCollider, out _))
        {
            return true;
        }

        if (MovingSupportSurface2DResolver.TryResolve(hitCollider, out _))
        {
            return true;
        }

        return hitCollider.GetComponent<KeyPickup>() != null ||
            hitCollider.GetComponentInParent<KeyPickup>() != null;
    }

    private bool ShouldIgnoreGroundBounceHit(Collider2D hitCollider)
    {
        if (hitCollider == null || hitCollider == bodyCollider)
        {
            return true;
        }

        if (hitCollider.GetComponent<PlayerController>() != null ||
            hitCollider.GetComponentInParent<PlayerController>() != null)
        {
            return true;
        }

        if (CommonEnemyResolver.TryResolve(hitCollider, out _))
        {
            return true;
        }

        return hitCollider.GetComponent<KeyPickup>() != null ||
            hitCollider.GetComponentInParent<KeyPickup>() != null;
    }

    private bool IsForwardSlopeTooSteep(float minimumWalkableGroundNormalY, int horizontalSign)
    {
        return GroundConnectivity2D.TryGetForwardGroundSurfaceNormal(
            bodyCollider,
            groundCheckDistance,
            verticalConnectivityTolerance,
            verticalConnectivityProbeInset,
            horizontalSign,
            obstacleCheckDistance,
            supportHits,
            out var surfaceNormal,
            ShouldIgnoreGroundHit) &&
            !GroundConnectivity2D.IsWalkableGroundNormal(surfaceNormal, minimumWalkableGroundNormalY);
    }

    private bool IsBlockedAhead(float minimumWalkableGroundNormalY, int horizontalSign)
    {
        if (bodyCollider == null)
        {
            return false;
        }

        var filter = new ContactFilter2D
        {
            useTriggers = false
        };

        var hitCount = bodyCollider.Cast(new Vector2(horizontalSign, 0f), filter, obstacleHits, obstacleCheckDistance);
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

            if (Mathf.Abs(hit.normal.x) > 0.2f &&
                !GroundConnectivity2D.IsWalkableGroundNormal(hit.normal, minimumWalkableGroundNormalY))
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

    private void UpdateLandingSound(bool isGrounded)
    {
        if (!hasObservedLandingGroundState)
        {
            SetLandingGroundStateWithoutSound(isGrounded);
            return;
        }

        if (!wasGroundedForLanding && isGrounded)
        {
            PlayRandomLandingClip();
        }

        wasGroundedForLanding = isGrounded;
    }

    private void SetLandingGroundStateWithoutSound(bool isGrounded)
    {
        hasObservedLandingGroundState = true;
        wasGroundedForLanding = isGrounded;
    }

    private void PlayRandomLandingClip()
    {
        if (audioSource == null || landingClips == null || landingClips.Length == 0)
        {
            return;
        }

        var availableClipCount = 0;
        for (var i = 0; i < landingClips.Length; i++)
        {
            if (landingClips[i] != null)
            {
                availableClipCount++;
            }
        }

        if (availableClipCount == 0)
        {
            return;
        }

        var selectedClipIndex = Random.Range(0, availableClipCount);
        for (var i = 0; i < landingClips.Length; i++)
        {
            var clip = landingClips[i];
            if (clip == null)
            {
                continue;
            }

            if (selectedClipIndex-- == 0)
            {
                audioSource.PlayOneShot(clip);
                return;
            }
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
            SpatialSfxAudio.Apply(audioSource);
        }

        if (body != null)
        {
            defaultGravityScale = body.gravityScale;
        }

        referencesInitialized = true;
    }

    private float GetPlatformCompensationVelocityX()
    {
        return platformRider != null ? platformRider.CurrentPlatformVelocity.x : 0f;
    }
}
