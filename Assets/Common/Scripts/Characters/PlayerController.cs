using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;
using System.Collections.Generic;
using System.Collections;

[RequireComponent(typeof(Rigidbody2D), typeof(Collider2D), typeof(RewindableRigidbody2D))]
public sealed class PlayerController : MonoBehaviour, IRewindable
{
    private enum BottomSupportSurfaceType
    {
        None,
        SolidClimbBlockingSupport,
        OneWayPlatformSupport
    }

    private const string ClimbBoundsObjectName = "ClimbBounds";
    private const int MaxClimbZoneOverlapResults = 8;
    private const float ClimbDownOneWayPlatformPassThroughCheckDistance = 0.08f;
    private const float MinGroundContactNormalY = 0.2f;
    private const float ClimbDetachGroundContactBottomTolerance = 0.05f;
    private const float ClimbDetachZoneBottomTolerance = 0.01f;
    private const float RewindImmunitySupportVerticalTolerance = 0.06f;
    private const float SlopeGroundingVerticalVelocityTolerance = 0.01f;
    private const float GroundNormalTolerance = 0.0001f;

    private struct Snapshot
    {
        public bool IsDead;
        public bool ColliderEnabled;
        public bool SpriteVisible;
        public float PlayerDrivenHorizontalVelocity;
        public bool IsClimbing;
        public ClimbableZone ActiveClimbZone;
        public bool HasGroundMovementSupport;
        public bool HadGroundMovementSupportLastFrame;
        public bool IsFollowingSlope;
        public float MaxFallSpeedSinceUngrounded;
        public float ClimbReattachCooldownRemaining;
    }

    [SerializeField] private float moveSpeed = 6.5f;
    [SerializeField, Min(0f)] private float horizontalAcceleration = 30f;
    [SerializeField, Min(0f)] private float horizontalDeceleration = 40f;
    [SerializeField] private float jumpVelocity = 9.5f;
    [SerializeField, Min(0f)] private float maxFallSpeed = 12f;
    [FormerlySerializedAs("stompBounceVelocity")]
    [SerializeField] private float minimumStompVerticalSpeed = 6.5f;
    [SerializeField, Min(0f)] private float stompBounceSpeedThreshold = 8f;
    [SerializeField, Min(0f)] private float highSpeedStompVerticalSpeed = 9.5f;
    [SerializeField] private float groundCheckDistance = 0.12f;
    [SerializeField] private float verticalConnectivityTolerance = 4f;
    [SerializeField] private float verticalConnectivityProbeInset = 0.05f;
    [Header("Ground")]
    [SerializeField, Range(0f, 89f)] private float maxWalkableSlopeAngle = 50f;
    [Header("Climb")]
    [SerializeField, Min(0.1f)] private float verticalClimbSpeed = 4f;
    [SerializeField, Min(0.1f)] private float horizontalClimbSpeed = 4f;
    [SerializeField] private Collider2D climbBoundsCollider;
    [SerializeField, Min(0f)] private float climbReattachCooldown = 0.1f;
    [SerializeField] private bool enableClimbDebug;
    [SerializeField] private Color groundedColor = new(0.25f, 0.7f, 1f);
    [SerializeField] private Color airborneColor = new(0.55f, 0.9f, 1f);
    [SerializeField] private Color climbingColor = new(0.9f, 0.95f, 0.55f);
    [Header("Audio")]
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip[] jumpClips;
    [SerializeField] private AudioClip stompBounceMidClip;
    [SerializeField] private AudioClip stompBounceHighClip;
    [SerializeField] private AudioClip climbingStompClip;
    [SerializeField] private AudioClip[] deathClips;
    [SerializeField] private AudioClip[] landingClips;
    [SerializeField] private AudioClip enemyKillClip;

    private readonly RaycastHit2D[] groundHits = new RaycastHit2D[4];
    private readonly RaycastHit2D[] supportHits = new RaycastHit2D[8];
    private readonly ContactPoint2D[] groundContacts = new ContactPoint2D[8];
    private readonly Collider2D[] climbZoneOverlapResults = new Collider2D[MaxClimbZoneOverlapResults];
    private readonly HashSet<Collider2D> ignoredOneWayPlatformColliders = new();
    private readonly HashSet<Collider2D> activeOneWayPlatformPassThroughColliders = new();
    private readonly List<Collider2D> oneWayPlatformCollidersToRestore = new();

    private Rigidbody2D body;
    private Collider2D bodyCollider;
    private SpriteRenderer spriteRenderer;
    private PlatformRider2D platformRider;
    private RewindBuffer<Snapshot> buffer;
    private float horizontalInput;
    private float verticalInput;
    private float playerDrivenHorizontalVelocity;
    private bool jumpQueued;
    private bool isDead;
    private bool isClimbing;
    private bool detachFromClimbQueued;
    private int detachDirection;
    private float defaultGravityScale;
    private ClimbableZone activeClimbZone;
    private float climbReattachCooldownRemaining;
    private ClimbableZone climbAlignmentAssistZone;
    private float climbAlignmentAssistDirection;
    private float climbAlignmentAssistTargetX;
    private bool hasGroundMovementSupport;
    private bool hadGroundMovementSupportLastFrame;
    private bool isFollowingSlope;
    private int groundStepTraversalCount;
    private bool hasObservedLandingGroundState;
    private bool wasGroundedForLanding;
    private bool isStandingOnRewindImmunitySupportSurface;
    private RewindImmunitySupportSurface rewindImmunitySupportSurface;
    private Collider2D rewindImmunitySupportCollider;
    private float maxFallSpeedSinceUngrounded;
    private float lastClimbBoundsCenterX;
    private bool hasLastClimbBoundsCenterX;
    private bool isEnterDoorLocked;
    private Animator animator;

    private static readonly int EnterDoorTrigger = Animator.StringToHash("EnterDoor");

    public bool IsDead => isDead;

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        bodyCollider = GetComponent<Collider2D>();
        climbBoundsCollider = ResolveClimbBoundsCollider();
        ValidateClimbBoundsCollider();
        spriteRenderer = GetComponent<SpriteRenderer>();
        animator = GetComponent<Animator>();
        EnsureAudioSource();
        platformRider = GetComponent<PlatformRider2D>();
        if (platformRider == null && Application.isPlaying)
        {
            platformRider = gameObject.AddComponent<PlatformRider2D>();
        }

        EnsureRewindImmunityVisual();

        defaultGravityScale = body.gravityScale;
        EnsureBuffer();
        RememberCurrentClimbBoundsCenterX();
    }

    private void OnEnable()
    {
        RememberCurrentClimbBoundsCenterX();
        ClearSlopeFollowState();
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
        climbReattachCooldownRemaining = 0f;
        ResetClimbBoundsCenterHistory();
        ResetAirborneFallSpeedCache();
        ClearSlopeFollowState();
        ClearRewindImmunitySupportSurface();
        RestoreIgnoredOneWayPlatformCollisions();

        if (TimeRewindManager.Instance != null)
        {
            TimeRewindManager.Instance.Unregister(this);
        }
    }

    private void Update()
    {
        if (isEnterDoorLocked)
        {
            horizontalInput = 0f;
            verticalInput = 0f;
            jumpQueued = false;
            return;
        }

        var manager = TimeRewindManager.Instance;
        if ((manager != null && manager.IsRewindingFor(this)) || isDead)
        {
            horizontalInput = 0f;
            verticalInput = 0f;
            jumpQueued = false;
            return;
        }

        var keyboard = Keyboard.current;
        horizontalInput = 0f;
        verticalInput = 0f;

        if (keyboard == null)
        {
            return;
        }

        if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed)
        {
            horizontalInput -= 1f;
        }

        if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed)
        {
            horizontalInput += 1f;
        }

        if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed)
        {
            verticalInput += 1f;
        }

        if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed)
        {
            verticalInput -= 1f;
        }

        if (keyboard.spaceKey.wasPressedThisFrame)
        {
            jumpQueued = true;
        }

        UpdateClimbState();
        RememberCurrentClimbBoundsCenterX();
    }

    private void FixedUpdate()
    {
        if (isEnterDoorLocked)
        {
            horizontalInput = 0f;
            verticalInput = 0f;
            jumpQueued = false;
            playerDrivenHorizontalVelocity = 0f;
            ClearSlopeFollowState();
            if (body != null)
            {
                body.linearVelocity = Vector2.zero;
            }
            return;
        }

        var manager = TimeRewindManager.Instance;
        if (manager != null && manager.IsRewinding &&
            isStandingOnRewindImmunitySupportSurface &&
            UpdateRewindImmunitySupportRider())
        {
            return;
        }

        if ((manager != null && manager.IsRewindingFor(this)) || isDead)
        {
            ClearSlopeFollowState();
            return;
        }

        TickClimbReattachCooldown();

        if (detachFromClimbQueued)
        {
            ApplyQueuedClimbDetach();
            UpdateVisuals();
            return;
        }

        if (isClimbing && activeClimbZone != null)
        {
            ClearSlopeFollowState();
            var climbBounds = GetClimbBounds();
            var boundaryDetachDirection = activeClimbZone.GetBoundaryDetachDirection(climbBounds);
            if (boundaryDetachDirection != 0)
            {
                if (!IsPushingOutwardFromClimbBoundary(boundaryDetachDirection))
                {
                    SnapHorizontallyIntoClimbZone(activeClimbZone);
                    UpdateVisuals();
                    return;
                }

                QueueClimbDetach(boundaryDetachDirection);
                ApplyQueuedClimbDetach();
                UpdateVisuals();
                return;
            }
        }

        if (isClimbing && activeClimbZone != null)
        {
            if (TryDetachFromClimbAtBottom())
            {
                UpdateVisuals();
                return;
            }

            UpdateClimbDownOneWayPlatformPassThrough();
            body.gravityScale = 0f;
            body.linearVelocity = ConstrainClimbVelocityToZoneBounds(
                activeClimbZone.GetClimbVelocity(
                    horizontalInput,
                    verticalInput,
                    horizontalClimbSpeed,
                    verticalClimbSpeed));
            jumpQueued = false;
            hasGroundMovementSupport = false;
            hadGroundMovementSupportLastFrame = false;
            ResetAirborneFallSpeedCache();
            UpdateVisuals();
            return;
        }

        var horizontalSign = GetGroundConnectivityHorizontalSign();
        var minimumWalkableGroundNormalY = GetMinimumWalkableGroundNormalY();
        var hasBottomGroundContact = GroundConnectivity2D.HasBottomGroundContact(
            body,
            bodyCollider,
            groundCheckDistance,
            groundContacts,
            ShouldIgnoreGroundHit,
            minimumWalkableGroundNormalY);
        var grounded = hasBottomGroundContact ||
            (hadGroundMovementSupportLastFrame && GroundConnectivity2D.HasContinuousGroundSupport(
                body,
                bodyCollider,
                groundCheckDistance,
                verticalConnectivityTolerance,
                verticalConnectivityProbeInset,
                hadGroundMovementSupportLastFrame,
                horizontalSign,
                verticalConnectivityProbeInset,
                groundHits,
                supportHits,
                ShouldIgnoreGroundHit,
                minimumWalkableGroundNormalY,
                groundContacts));
        UpdateLandingSound(grounded);

        if (grounded && horizontalSign != 0)
        {
            if (GroundConnectivity2D.TryTraverseConnectedStepAhead(
                body,
                bodyCollider,
                groundCheckDistance,
                verticalConnectivityTolerance,
                verticalConnectivityProbeInset,
                horizontalSign,
                verticalConnectivityProbeInset,
                supportHits,
                ShouldIgnoreGroundHit))
            {
                groundStepTraversalCount++;
            }
        }

        UpdatePlayerDrivenHorizontalVelocity(grounded);
        var velocity = body.linearVelocity;
        velocity.x = (grounded ? GetEffectiveGroundHorizontalVelocity() : playerDrivenHorizontalVelocity) +
                     GetPlatformCompensationVelocityX();

        var startedJump = jumpQueued && grounded;
        if (startedJump)
        {
            velocity.y = jumpVelocity;
            ClearSlopeFollowState();
            PlayRandomJumpClip();
        }
        else if (hadGroundMovementSupportLastFrame &&
                 !grounded &&
                 !jumpQueued &&
                 velocity.y <= SlopeGroundingVerticalVelocityTolerance)
        {
            // A walkable surface ended while falling or stationary. Do not carry the
            // slope-follow velocity into free fall, but preserve an active upward jump.
            velocity.y = 0f;
            ClearSlopeFollowState();
        }
        else if (grounded &&
                 (isFollowingSlope || velocity.y <= SlopeGroundingVerticalVelocityTolerance) &&
                 TryGetGroundSurfaceNormal(minimumWalkableGroundNormalY, out var groundNormal))
        {
            // A continuous slope owns its matching vertical velocity for as long as
            // the player remains grounded. The first frame still refuses an existing
            // upward velocity, so a jump is never mistaken for slope following.
            velocity.y = velocity.x * -groundNormal.x / groundNormal.y;
            isFollowingSlope = true;
        }
        else
        {
            ClearSlopeFollowState();
        }

        if (velocity.y < 0f)
        {
            velocity.y = Mathf.Max(velocity.y, -maxFallSpeed);
        }

        UpdateAirborneFallSpeedCache(grounded, velocity.y);
        body.linearVelocity = velocity;
        jumpQueued = false;
        // While a walkable surface supports the player, movement is fully driven by
        // the controller (including the matching vertical slope-follow velocity).
        // Leaving gravity enabled here lets its tangential component reintroduce
        // passive downhill motion between FixedUpdate calls, especially with a
        // frictionless capsule. A jump and an actual loss of support restore normal
        // gravity immediately.
        body.gravityScale = hasBottomGroundContact && !startedJump ? 0f : defaultGravityScale;
        hasGroundMovementSupport = grounded;
        hadGroundMovementSupportLastFrame = grounded;
        RefreshRewindImmunitySupportSurface();

        UpdateVisuals(grounded);
    }

    public bool IsClimbing => isClimbing;
    public bool IsAirborne => !isClimbing && !hasGroundMovementSupport;
    public bool IsJumping => IsAirborne;
    public bool EnableClimbDebug => enableClimbDebug;
    public bool HasActiveHorizontalInput => Mathf.Abs(horizontalInput) > 0.01f;
    public float InputDrivenHorizontalSpeed => horizontalInput * moveSpeed;
    public float PlayerDrivenHorizontalSpeed => playerDrivenHorizontalVelocity;
    public float AnimationHorizontalSpeed => GetAnimationHorizontalSpeed();
    public float PlatformCompensationSpeed => GetPlatformCompensationVelocityX();
    public bool HasGroundMovementSupport => hasGroundMovementSupport;
    public int GroundStepTraversalCount => groundStepTraversalCount;
    public float MaxFallSpeedSinceUngrounded => maxFallSpeedSinceUngrounded;
    public bool IsStandingOnRewindImmunitySupportSurface => isStandingOnRewindImmunitySupportSurface;

    public IEnumerator PlayEnterDoorAnimation()
    {
        if (isEnterDoorLocked)
        {
            yield break;
        }

        isEnterDoorLocked = true;
        horizontalInput = 0f;
        verticalInput = 0f;
        jumpQueued = false;
        playerDrivenHorizontalVelocity = 0f;
        if (body != null)
        {
            body.linearVelocity = Vector2.zero;
            body.angularVelocity = 0f;
        }

        var duration = 0.5f;
        if (animator != null)
        {
            animator.ResetTrigger(EnterDoorTrigger);
            animator.SetTrigger(EnterDoorTrigger);
            var clip = animator.runtimeAnimatorController != null
                ? System.Array.Find(animator.runtimeAnimatorController.animationClips, candidate => candidate != null && candidate.name == "EnterDoor")
                : null;
            if (clip != null)
            {
                duration = Mathf.Max(0.01f, clip.length);
            }
        }

        yield return new WaitForSecondsRealtime(duration);
    }

    public void ReleaseEnterDoorAnimation()
    {
        isEnterDoorLocked = false;
    }

    private void UpdateClimbState()
    {
        using var updateDebugScope = ClimbDebugLogSampling.BeginUpdateChain(enableClimbDebug);
        var hasVerticalClimbIntent = Mathf.Abs(verticalInput) > 0.01f;
        var hasClimbIntent = hasVerticalClimbIntent || Mathf.Abs(horizontalInput) > 0.01f || jumpQueued;
        var climbBounds = GetClimbBounds();
        var downwardAttachBlockedBySupport = !isClimbing && ShouldBlockDownwardClimbAttach(verticalInput);
        var canAutoAttachToClimbZone = !isClimbing && !IsClimbReattachCoolingDown();
        var candidateZone = canAutoAttachToClimbZone && hasVerticalClimbIntent
            && !downwardAttachBlockedBySupport
            ? FindBestCurrentClimbZone(horizontalInput, verticalInput)
            : null;
        UpdateClimbAlignmentAssist(
            candidateZone,
            canAutoAttachToClimbZone && hasVerticalClimbIntent && !downwardAttachBlockedBySupport);
        if (hasClimbIntent)
        {
            var shouldAttach = candidateZone != null;
            LogClimbDebug(
                $"UpdateClimbState h={horizontalInput:F2} v={verticalInput:F2} jump={jumpQueued} " +
                $"active={GetZoneName(isClimbing ? activeClimbZone : candidateZone)} " +
                $"isClimbing={isClimbing} shouldAttach={shouldAttach} climbBounds={climbBounds}");
        }

        if (isClimbing)
        {
            if (activeClimbZone == null)
            {
                LogClimbDebug("UpdateClimbState stopping climb because active zone is null.");
                StopClimbing();
                return;
            }

            if (!activeClimbZone.Overlaps(climbBounds))
            {
                LogClimbDebugImmediate(
                    $"UpdateClimbState stopping climb because player no longer overlaps active zone={GetZoneName(activeClimbZone)} " +
                    $"climbBounds={climbBounds} zoneBounds={GetZoneBounds(activeClimbZone)}");
                StopClimbing();
                return;
            }

            if (jumpQueued)
            {
                LogClimbDebug($"UpdateClimbState jump while climbing in zone={GetZoneName(activeClimbZone)}.");
                jumpQueued = false;
                QueueClimbDetach(0);
                return;
            }

            if (activeClimbZone.ShouldDetachFromHorizontalInput(horizontalInput))
            {
                LogClimbDebug(
                    $"UpdateClimbState horizontal detach requested by zone={GetZoneName(activeClimbZone)} h={horizontalInput:F2}.");
                QueueClimbDetach(horizontalInput < 0f ? -1 : 1);
                return;
            }

            return;
        }

        if (candidateZone != null)
        {
            ClearClimbAlignmentAssist();
            BeginClimbing(candidateZone);
        }
    }

    private void BeginClimbing(ClimbableZone zone)
    {
        ClearClimbAlignmentAssist();
        activeClimbZone = zone;
        isClimbing = true;
        detachFromClimbQueued = false;
        detachDirection = 0;
        jumpQueued = false;
        playerDrivenHorizontalVelocity = 0f;
        ClearSlopeFollowState();
        ResetAirborneFallSpeedCache();
        SnapHorizontallyIntoClimbZone(zone);
        body.gravityScale = 0f;
        body.linearVelocity = Vector2.zero;
        LogClimbDebug(
            $"BeginClimbing zone={GetZoneName(zone)} playerPos={transform.position} " +
            $"zoneBounds={GetZoneBounds(zone)} climbBounds={GetClimbBounds()}");
    }

    private void StopClimbing()
    {
        LogClimbDebug(
            $"StopClimbing active={GetZoneName(activeClimbZone)} playerPos={transform.position}");
        isClimbing = false;
        activeClimbZone = null;
        playerDrivenHorizontalVelocity = 0f;
        ClearSlopeFollowState();
        ClearClimbAlignmentAssist();
        ResetAirborneFallSpeedCache();
        body.gravityScale = defaultGravityScale;
        RestoreIgnoredOneWayPlatformCollisions();
    }

    private void StartClimbReattachCooldown()
    {
        climbReattachCooldownRemaining = climbReattachCooldown;
    }

    private void TickClimbReattachCooldown()
    {
        if (climbReattachCooldownRemaining <= 0f)
        {
            return;
        }

        climbReattachCooldownRemaining = Mathf.Max(
            0f,
            climbReattachCooldownRemaining - Time.fixedDeltaTime);
    }

    private bool IsClimbReattachCoolingDown()
    {
        return climbReattachCooldownRemaining > 0f;
    }

    private void QueueClimbDetach(int direction)
    {
        detachFromClimbQueued = true;
        detachDirection = Mathf.Clamp(direction, -1, 1);
        LogClimbDebug(
            $"QueueClimbDetach direction={detachDirection} active={GetZoneName(activeClimbZone)} playerPos={transform.position}");
    }

    private void ApplyQueuedClimbDetach()
    {
        detachFromClimbQueued = false;

        var zone = activeClimbZone;
        if (zone == null)
        {
            LogClimbDebug("ApplyQueuedClimbDetach called with null active zone.");
            StopClimbing();
            return;
        }

        StopClimbing();
        StartClimbReattachCooldown();

        var velocity = body.linearVelocity;
        velocity.x = detachDirection * zone.DetachHorizontalSpeed;
        velocity.y = 0f;
        playerDrivenHorizontalVelocity = velocity.x;
        ClearSlopeFollowState();
        body.linearVelocity = velocity;
        ResetAirborneFallSpeedCache();
        LogClimbDebug(
            $"ApplyQueuedClimbDetach zone={zone.name} direction={detachDirection} velocity={velocity} " +
            $"playerPos={transform.position} zoneBounds={GetZoneBounds(zone)}");
        detachDirection = 0;
    }

    private ClimbableZone FindBestCurrentClimbZone(float horizontalInput, float verticalInput)
    {
        if (bodyCollider == null)
        {
            return null;
        }

        var playerBounds = GetClimbBounds();
        var hitCount = OverlapClimbZones(playerBounds);
        ClimbableZone bestZone = null;
        var bestCoverage = 0f;
        var bestCenterDistanceSqr = float.PositiveInfinity;

        for (var i = 0; i < hitCount; i++)
        {
            var overlapCollider = climbZoneOverlapResults[i];
            if (IsSelfCollider(overlapCollider))
            {
                continue;
            }

            var zone = overlapCollider.GetComponent<ClimbableZone>();
            if (zone == null || !zone.ShouldAutoAttach(horizontalInput, verticalInput))
            {
                continue;
            }

            if (!zone.CanBeginClimbFromCurrentBounds(playerBounds, lastClimbBoundsCenterX, hasLastClimbBoundsCenterX))
            {
                continue;
            }

            var coverage = zone.GetAutoAttachCoverage(playerBounds);
            var centerDistanceSqr = (zone.transform.position - transform.position).sqrMagnitude;
            if (coverage > bestCoverage || (Mathf.Approximately(coverage, bestCoverage) && centerDistanceSqr < bestCenterDistanceSqr))
            {
                bestZone = zone;
                bestCoverage = coverage;
                bestCenterDistanceSqr = centerDistanceSqr;
            }
        }

        return bestZone;
    }

    private ClimbableZone FindBestPartialClimbZone(float horizontalInput, float verticalInput)
    {
        if (bodyCollider == null)
        {
            return null;
        }

        var playerBounds = GetClimbBounds();
        var hitCount = OverlapClimbZones(playerBounds);
        ClimbableZone bestZone = null;
        var bestAttachScore = float.NegativeInfinity;
        var bestImprovementScore = float.NegativeInfinity;
        var bestCenterDistanceSqr = float.PositiveInfinity;

        for (var i = 0; i < hitCount; i++)
        {
            var overlapCollider = climbZoneOverlapResults[i];
            if (IsSelfCollider(overlapCollider))
            {
                continue;
            }

            var zone = overlapCollider.GetComponent<ClimbableZone>();
            if (zone == null || !zone.ShouldAutoAttach(horizontalInput, verticalInput))
            {
                continue;
            }

            var currentAreaCoverage = zone.GetAutoAttachCoverage(playerBounds);
            var currentHorizontalCoverage = zone.GetHorizontalOverlapCoverage(playerBounds);
            if (currentAreaCoverage <= 0f ||
                currentHorizontalCoverage <= 0f ||
                zone.HasReachedPartialAlignmentCompletion(playerBounds))
            {
                continue;
            }

            if (!zone.CanUsePartialAlignmentAssist(playerBounds))
            {
                continue;
            }

            var snapX = zone.GetClimbAlignmentTargetX(playerBounds);
            if (Mathf.Abs(snapX - playerBounds.center.x) <= 0.0001f)
            {
                continue;
            }

            var snappedBounds = playerBounds;
            snappedBounds.center = new Vector3(snapX, playerBounds.center.y, playerBounds.center.z);
            if (!zone.TryGetPartialAlignmentScores(playerBounds, snappedBounds, out var attachScore, out var improvementScore))
            {
                continue;
            }

            var centerDistanceSqr = (zone.transform.position - transform.position).sqrMagnitude;
            if (attachScore > bestAttachScore ||
                (Mathf.Approximately(attachScore, bestAttachScore) && improvementScore > bestImprovementScore) ||
                (Mathf.Approximately(attachScore, bestAttachScore) &&
                 Mathf.Approximately(improvementScore, bestImprovementScore) &&
                 centerDistanceSqr < bestCenterDistanceSqr))
            {
                bestZone = zone;
                bestAttachScore = attachScore;
                bestImprovementScore = improvementScore;
                bestCenterDistanceSqr = centerDistanceSqr;
            }
        }

        return bestZone;
    }

    private void SnapHorizontallyIntoClimbZone(ClimbableZone zone)
    {
        if (zone == null || body == null || bodyCollider == null)
        {
            return;
        }

        var climbBounds = GetClimbBounds();
        var previousCenterX = climbBounds.center.x;
        var snappedX = zone.GetClimbAlignmentTargetX(climbBounds);
        var deltaX = snappedX - climbBounds.center.x;
        if (Mathf.Abs(deltaX) <= 0.0001f)
        {
            return;
        }

        transform.position = new Vector3(transform.position.x + deltaX, transform.position.y, transform.position.z);
        body.position = new Vector2(body.position.x + deltaX, body.position.y);
        Physics2D.SyncTransforms();
        LogClimbDebug(
            $"SnapHorizontallyIntoClimbZone zone={zone.name} climbCenterX={previousCenterX:F3} targetX={snappedX:F3} " +
            $"snappedClimbCenterX={GetClimbBounds().center.x:F3} climbBounds={GetClimbBounds()} zoneBounds={GetZoneBounds(zone)}");
    }

    private bool IsPushingOutwardFromClimbBoundary(int boundaryDetachDirection)
    {
        if (boundaryDetachDirection < 0)
        {
            return horizontalInput < -0.01f;
        }

        if (boundaryDetachDirection > 0)
        {
            return horizontalInput > 0.01f;
        }

        return false;
    }

    private void UpdateClimbAlignmentAssist(ClimbableZone directAttachZone, bool hasVerticalClimbIntent)
    {
        if (isClimbing || directAttachZone != null || !hasVerticalClimbIntent || body == null || bodyCollider == null || !IsGrounded())
        {
            ClearClimbAlignmentAssist();
            return;
        }

        var partialZone = FindBestPartialClimbZone(horizontalInput, verticalInput);
        if (partialZone == null)
        {
            ClearClimbAlignmentAssist();
            return;
        }

        var climbBounds = GetClimbBounds();
        var targetX = partialZone.GetClimbAlignmentTargetX(climbBounds);
        var deltaX = targetX - climbBounds.center.x;
        if (Mathf.Abs(deltaX) <= 0.0001f)
        {
            ClearClimbAlignmentAssist();
            return;
        }

        climbAlignmentAssistZone = partialZone;
        climbAlignmentAssistTargetX = targetX;
        climbAlignmentAssistDirection = Mathf.Sign(deltaX);
        LogClimbDebug(
            $"ClimbAlignmentAssist zone={partialZone.name} direction={climbAlignmentAssistDirection:F0} targetX={targetX:F3} " +
            $"climbCenterX={climbBounds.center.x:F3} climbBounds={climbBounds}");
    }

    private void ClearClimbAlignmentAssist()
    {
        climbAlignmentAssistZone = null;
        climbAlignmentAssistDirection = 0f;
        climbAlignmentAssistTargetX = 0f;
    }

    private float GetEffectiveGroundHorizontalVelocity()
    {
        if (Mathf.Abs(playerDrivenHorizontalVelocity) > 0.01f || climbAlignmentAssistZone == null || body == null)
        {
            return playerDrivenHorizontalVelocity;
        }

        var climbBounds = GetClimbBounds();
        var maxAssistStep = moveSpeed * Time.fixedDeltaTime;
        var deltaX = climbAlignmentAssistTargetX - climbBounds.center.x;
        if (Mathf.Abs(deltaX) <= 0.0001f)
        {
            return 0f;
        }

        if (Mathf.Abs(deltaX) <= maxAssistStep)
        {
            return deltaX / Time.fixedDeltaTime;
        }

        return climbAlignmentAssistDirection * moveSpeed;
    }

    private float GetAnimationHorizontalSpeed()
    {
        if (isClimbing)
        {
            return body != null ? body.linearVelocity.x : 0f;
        }

        if (hasGroundMovementSupport)
        {
            return GetEffectiveGroundHorizontalVelocity();
        }

        return playerDrivenHorizontalVelocity;
    }

    private void UpdatePlayerDrivenHorizontalVelocity(bool grounded)
    {
        if (!grounded && Mathf.Abs(horizontalInput) <= 0.01f)
        {
            return;
        }

        var targetVelocity = horizontalInput * moveSpeed;
        var acceleration = Mathf.Abs(horizontalInput) > 0.01f ? horizontalAcceleration : horizontalDeceleration;
        playerDrivenHorizontalVelocity = Mathf.MoveTowards(
            playerDrivenHorizontalVelocity,
            targetVelocity,
            Mathf.Max(0f, acceleration) * Time.fixedDeltaTime);
    }

    private Vector2 ConstrainClimbVelocityToZoneBounds(Vector2 climbVelocity)
    {
        if (activeClimbZone == null || body == null || bodyCollider == null)
        {
            return climbVelocity;
        }

        var climbBounds = GetClimbBounds();
        if (climbVelocity.y > 0.0001f)
        {
            var zoneTopY = activeClimbZone.GetTopY();
            if (float.IsPositiveInfinity(zoneTopY))
            {
                return climbVelocity;
            }

            var allowedUpDistance = zoneTopY - climbBounds.max.y;
            if (allowedUpDistance <= 0f)
            {
                SnapPlayerTopToY(zoneTopY);
                climbVelocity.y = 0f;
                return climbVelocity;
            }

            var maxUpwardSpeed = allowedUpDistance / Time.fixedDeltaTime;
            climbVelocity.y = Mathf.Min(climbVelocity.y, maxUpwardSpeed);
            return climbVelocity;
        }

        return climbVelocity;
    }

    private void SnapPlayerTopToY(float targetTopY)
    {
        if (body == null || bodyCollider == null)
        {
            return;
        }

        var currentBounds = GetClimbBounds();
        var deltaY = targetTopY - currentBounds.max.y;
        if (Mathf.Abs(deltaY) <= 0.0001f)
        {
            return;
        }

        transform.position = new Vector3(transform.position.x, transform.position.y + deltaY, transform.position.z);
        body.position = new Vector2(body.position.x, body.position.y + deltaY);
        Physics2D.SyncTransforms();
        LogClimbDebug(
            $"SnapPlayerTopToY targetTop={targetTopY:F3} climbBounds={GetClimbBounds()} zoneBounds={GetZoneBounds(activeClimbZone)}");
    }

    private bool TryDetachFromClimbAtBottom()
    {
        if (!isClimbing || activeClimbZone == null || body == null || bodyCollider == null || verticalInput >= -0.01f)
        {
            return false;
        }

        var climbBounds = GetClimbBounds();
        var supportType = GetBottomSupportSurfaceType();
        var reachesZoneBottom = WillReachClimbZoneBottom(climbBounds);
        if (supportType != BottomSupportSurfaceType.SolidClimbBlockingSupport && !reachesZoneBottom)
        {
            return false;
        }

        LogClimbDebug(
            $"TryDetachFromClimbAtBottom zone={GetZoneName(activeClimbZone)} supportType={supportType} " +
            $"reachesZoneBottom={reachesZoneBottom} climbBounds={climbBounds} zoneBottomY={activeClimbZone.GetBottomY():F3}");
        QueueClimbDetach(0);
        ApplyQueuedClimbDetach();
        return true;
    }

    private bool WillReachClimbZoneBottom(Bounds climbBounds)
    {
        if (activeClimbZone == null || verticalInput >= -0.01f)
        {
            return false;
        }

        var zoneBottomY = activeClimbZone.GetBottomY();
        if (float.IsNegativeInfinity(zoneBottomY))
        {
            return false;
        }

        var requestedVerticalVelocity = activeClimbZone.GetClimbVelocity(
            0f,
            verticalInput,
            horizontalClimbSpeed,
            verticalClimbSpeed).y;
        var predictedBottomY = climbBounds.min.y + requestedVerticalVelocity * Time.fixedDeltaTime;
        return predictedBottomY <= zoneBottomY + ClimbDetachZoneBottomTolerance;
    }

    private void UpdateClimbDownOneWayPlatformPassThrough()
    {
        if (bodyCollider == null)
        {
            RestoreIgnoredOneWayPlatformCollisions();
            return;
        }

        if (!ShouldPassDownThroughOneWayPlatforms())
        {
            RestoreIgnoredOneWayPlatformCollisions();
            return;
        }

        activeOneWayPlatformPassThroughColliders.Clear();

        var playerBounds = bodyCollider.bounds;
        var castDistance = Mathf.Max(groundCheckDistance, ClimbDownOneWayPlatformPassThroughCheckDistance);
        CollectOneWayPlatformPassThroughCandidates(playerBounds, castDistance);

        foreach (var platformCollider in activeOneWayPlatformPassThroughColliders)
        {
            if (platformCollider == null || ignoredOneWayPlatformColliders.Contains(platformCollider))
            {
                continue;
            }

            Physics2D.IgnoreCollision(bodyCollider, platformCollider, true);
            ignoredOneWayPlatformColliders.Add(platformCollider);
        }

        oneWayPlatformCollidersToRestore.Clear();
        foreach (var ignoredCollider in ignoredOneWayPlatformColliders)
        {
            if (ignoredCollider == null || activeOneWayPlatformPassThroughColliders.Contains(ignoredCollider))
            {
                continue;
            }

            oneWayPlatformCollidersToRestore.Add(ignoredCollider);
        }

        RestoreQueuedOneWayPlatformCollisions();
    }

    private bool ShouldPassDownThroughOneWayPlatforms()
    {
        return isClimbing && activeClimbZone != null && verticalInput < -0.01f;
    }

    private void AddOneWayPlatformPassThroughCandidate(Collider2D collider)
    {
        if (!IsOneWayPlatformCollider(collider))
        {
            return;
        }

        activeOneWayPlatformPassThroughColliders.Add(collider);
    }

    private void CollectOneWayPlatformPassThroughCandidates(Bounds playerBounds, float castDistance)
    {
        var checkBounds = new Bounds(
            new Vector3(playerBounds.center.x, playerBounds.center.y - castDistance, playerBounds.center.z),
            new Vector3(playerBounds.size.x, playerBounds.size.y + castDistance * 2f, playerBounds.size.z));

        var effectors = Object.FindObjectsByType<PlatformEffector2D>(FindObjectsSortMode.None);
        for (var i = 0; i < effectors.Length; i++)
        {
            var effector = effectors[i];
            if (effector == null || !effector.enabled || !effector.useOneWay)
            {
                continue;
            }

            var colliders = effector.GetComponents<Collider2D>();
            for (var colliderIndex = 0; colliderIndex < colliders.Length; colliderIndex++)
            {
                var collider = colliders[colliderIndex];
                if (collider == null || !collider.usedByEffector)
                {
                    continue;
                }

                if (checkBounds.Intersects(collider.bounds))
                {
                    activeOneWayPlatformPassThroughColliders.Add(collider);
                }
            }
        }
    }

    private static bool IsOneWayPlatformCollider(Collider2D collider)
    {
        if (collider == null || !collider.usedByEffector)
        {
            return false;
        }

        var effector = collider.GetComponent<PlatformEffector2D>() ??
                       collider.GetComponentInParent<PlatformEffector2D>();
        return effector != null && effector.enabled && effector.useOneWay;
    }

    private void RestoreIgnoredOneWayPlatformCollisions()
    {
        oneWayPlatformCollidersToRestore.Clear();
        foreach (var ignoredCollider in ignoredOneWayPlatformColliders)
        {
            if (ignoredCollider != null)
            {
                oneWayPlatformCollidersToRestore.Add(ignoredCollider);
            }
        }

        RestoreQueuedOneWayPlatformCollisions();
        activeOneWayPlatformPassThroughColliders.Clear();
    }

    private void RestoreQueuedOneWayPlatformCollisions()
    {
        if (bodyCollider == null)
        {
            ignoredOneWayPlatformColliders.Clear();
            oneWayPlatformCollidersToRestore.Clear();
            return;
        }

        for (var i = 0; i < oneWayPlatformCollidersToRestore.Count; i++)
        {
            var platformCollider = oneWayPlatformCollidersToRestore[i];
            if (platformCollider != null)
            {
                Physics2D.IgnoreCollision(bodyCollider, platformCollider, false);
            }

            ignoredOneWayPlatformColliders.Remove(platformCollider);
        }

        oneWayPlatformCollidersToRestore.Clear();
    }

    private void LogClimbDebug(string message)
    {
        if (!enableClimbDebug || !ClimbDebugLogSampling.ShouldLogCurrentMessage)
        {
            return;
        }

        Debug.Log($"[ClimbDebug][Player:{name}] {message}", this);
    }

    private void LogClimbDebugImmediate(string message)
    {
        if (!enableClimbDebug)
        {
            return;
        }

        Debug.Log($"[ClimbDebug][Player:{name}] {message}", this);
    }

    private static string GetZoneName(ClimbableZone zone)
    {
        return zone != null ? zone.name : "(none)";
    }

    private static string GetZoneBounds(ClimbableZone zone)
    {
        var collider = zone != null ? zone.GetComponent<Collider2D>() : null;
        return collider != null ? collider.bounds.ToString() : "(no collider)";
    }

    private void UpdateVisuals(bool grounded = false)
    {
        if (spriteRenderer == null)
        {
            return;
        }

        if (isClimbing)
        {
            spriteRenderer.color = climbingColor;
            return;
        }

        spriteRenderer.color = grounded ? groundedColor : airborneColor;
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        var manager = TimeRewindManager.Instance;
        if ((manager != null && manager.IsRewindingFor(this)) || isDead)
        {
            return;
        }

        if (!CommonEnemyResolver.TryResolve(collision.collider, out var enemy) || enemy.IsDead)
        {
            return;
        }

        if (enemy.SupportsPlayerStomp && IsStompCollision(collision, enemy))
        {
            enemy.Die();
            if (isClimbing)
            {
                PlayClimbingStompClip();
            }
            else
            {
                BounceAfterStomp();
            }

            return;
        }

        DieFromEnemyCollision();
    }

    public void CaptureSnapshot()
    {
        EnsureBuffer();
        if (buffer == null)
        {
            return;
        }

        buffer.Push(new Snapshot
        {
            IsDead = isDead,
            ColliderEnabled = bodyCollider != null && bodyCollider.enabled,
            SpriteVisible = spriteRenderer != null && spriteRenderer.enabled,
            PlayerDrivenHorizontalVelocity = playerDrivenHorizontalVelocity,
            IsClimbing = isClimbing,
            ActiveClimbZone = activeClimbZone,
            HasGroundMovementSupport = hasGroundMovementSupport,
            HadGroundMovementSupportLastFrame = hadGroundMovementSupportLastFrame,
            IsFollowingSlope = isFollowingSlope,
            MaxFallSpeedSinceUngrounded = maxFallSpeedSinceUngrounded,
            ClimbReattachCooldownRemaining = climbReattachCooldownRemaining
        });
    }

    public void StepBackward()
    {
        if (buffer == null || !buffer.TryStepBackward(out var snapshot))
        {
            return;
        }

        ApplySnapshot(snapshot);
    }

    public void StepForward()
    {
        if (buffer == null || !buffer.TryStepForward(out var snapshot))
        {
            return;
        }

        ApplySnapshot(snapshot);
    }

    private void ApplySnapshot(in Snapshot snapshot)
    {
        isDead = snapshot.IsDead;
        playerDrivenHorizontalVelocity = snapshot.PlayerDrivenHorizontalVelocity;
        isClimbing = snapshot.IsClimbing && snapshot.ActiveClimbZone != null;
        activeClimbZone = isClimbing ? snapshot.ActiveClimbZone : null;
        hasGroundMovementSupport = snapshot.HasGroundMovementSupport;
        hadGroundMovementSupportLastFrame = snapshot.HadGroundMovementSupportLastFrame;
        isFollowingSlope = snapshot.IsFollowingSlope;
        SetLandingGroundStateWithoutSound(snapshot.HasGroundMovementSupport);
        maxFallSpeedSinceUngrounded = snapshot.MaxFallSpeedSinceUngrounded;
        climbReattachCooldownRemaining = snapshot.ClimbReattachCooldownRemaining;
        detachFromClimbQueued = false;
        detachDirection = 0;
        ClearClimbAlignmentAssist();

        if (bodyCollider != null)
        {
            bodyCollider.enabled = snapshot.ColliderEnabled;
        }

        if (spriteRenderer != null)
        {
            spriteRenderer.enabled = snapshot.SpriteVisible;
        }
    }

    public void OnRewindStart()
    {
        horizontalInput = 0f;
        verticalInput = 0f;
        jumpQueued = false;
        playerDrivenHorizontalVelocity = 0f;
        detachFromClimbQueued = false;
        ClearClimbAlignmentAssist();
        hasGroundMovementSupport = false;
        hadGroundMovementSupportLastFrame = false;
        ClearSlopeFollowState();
        ResetClimbBoundsCenterHistory();
        ResetAirborneFallSpeedCache();
        RestoreIgnoredOneWayPlatformCollisions();
    }

    public void OnRewindEnd()
    {
        ClearSlopeFollowState();
        ClearClimbAlignmentAssist();
        ResetClimbBoundsCenterHistory();
        RestoreIgnoredOneWayPlatformCollisions();
    }

    public void ClearAirborneFallSpeedCache()
    {
        ResetAirborneFallSpeedCache();
    }

    public void RefreshRewindImmunitySupportSurface()
    {
        var manager = TimeRewindManager.Instance;
        if (manager != null && manager.IsRewinding)
        {
            isStandingOnRewindImmunitySupportSurface = IsStillStandingOnCachedRewindImmunitySupportSurface();
            return;
        }

        if (TryFindRewindImmunitySupportSurfaceBelow(out var supportSurface, out var supportCollider))
        {
            rewindImmunitySupportSurface = supportSurface;
            rewindImmunitySupportCollider = supportCollider;
            isStandingOnRewindImmunitySupportSurface = true;
            return;
        }

        ClearRewindImmunitySupportSurface();
    }

    private bool UpdateRewindImmunitySupportRider()
    {
        RefreshRewindImmunitySupportSurface();
        if (!isStandingOnRewindImmunitySupportSurface || body == null || bodyCollider == null)
        {
            return false;
        }

        var supportTopY = rewindImmunitySupportCollider.bounds.max.y;
        var bodyBottomY = bodyCollider.bounds.min.y;
        body.position += Vector2.up * (supportTopY - bodyBottomY);

        UpdatePlayerDrivenHorizontalVelocity(grounded: true);
        var velocity = body.linearVelocity;
        velocity.x = playerDrivenHorizontalVelocity;
        if (jumpQueued)
        {
            velocity.y = jumpVelocity;
            ClearSlopeFollowState();
            body.linearVelocity = velocity;
            body.gravityScale = defaultGravityScale;
            jumpQueued = false;
            ClearRewindImmunitySupportSurface();
            ResetAirborneFallSpeedCache();
            UpdateVisuals(grounded: false);
            return true;
        }

        velocity.y = 0f;
        ClearSlopeFollowState();
        body.linearVelocity = velocity;
        body.gravityScale = 0f;
        hasGroundMovementSupport = true;
        hadGroundMovementSupportLastFrame = true;
        ResetAirborneFallSpeedCache();
        UpdateVisuals(grounded: true);
        return true;
    }

    private Bounds GetClimbBounds()
    {
        if (climbBoundsCollider != null)
        {
            return climbBoundsCollider.bounds;
        }

        if (bodyCollider != null)
        {
            return bodyCollider.bounds;
        }

        return new Bounds(transform.position, Vector3.zero);
    }

    private void RememberCurrentClimbBoundsCenterX()
    {
        lastClimbBoundsCenterX = GetClimbBounds().center.x;
        hasLastClimbBoundsCenterX = true;
    }

    private void ResetClimbBoundsCenterHistory()
    {
        hasLastClimbBoundsCenterX = false;
        lastClimbBoundsCenterX = 0f;
    }

    private int OverlapClimbZones(Bounds climbBounds)
    {
        var filter = new ContactFilter2D
        {
            useTriggers = true
        };

        return Physics2D.OverlapBox(
            (Vector2)climbBounds.center,
            (Vector2)climbBounds.size,
            0f,
            filter,
            climbZoneOverlapResults);
    }

    private static ContactFilter2D CreateSolidContactFilter()
    {
        return new ContactFilter2D
        {
            useTriggers = false
        };
    }

    private bool IsGrounded()
    {
        return GroundConnectivity2D.IsGrounded(
            bodyCollider,
            groundCheckDistance,
            groundHits,
            ShouldIgnoreGroundHit,
            GetMinimumWalkableGroundNormalY());
    }

    private bool TryGetGroundSurfaceNormal(float minimumGroundNormalY, out Vector2 surfaceNormal)
    {
        surfaceNormal = Vector2.up;
        if (body == null || bodyCollider == null || !bodyCollider.enabled)
        {
            return false;
        }

        var bestNormalY = minimumGroundNormalY;
        var foundGroundNormal = false;
        var hitCount = bodyCollider.Cast(
            Vector2.down,
            CreateSolidContactFilter(),
            groundHits,
            groundCheckDistance);
        for (var i = 0; i < hitCount; i++)
        {
            var hit = groundHits[i];
            if (ShouldIgnoreGroundHit(hit.collider) ||
                hit.normal.y < minimumGroundNormalY - GroundNormalTolerance ||
                (foundGroundNormal && hit.normal.y <= bestNormalY))
            {
                continue;
            }

            bestNormalY = hit.normal.y;
            surfaceNormal = hit.normal;
            foundGroundNormal = true;
        }

        if (foundGroundNormal)
        {
            return true;
        }

        var contactCount = body.GetContacts(CreateSolidContactFilter(), groundContacts);
        for (var i = 0; i < contactCount; i++)
        {
            var contact = groundContacts[i];
            var otherCollider = GetOtherContactCollider(contact);
            if (ShouldIgnoreGroundHit(otherCollider) ||
                contact.normal.y < minimumGroundNormalY - GroundNormalTolerance ||
                (foundGroundNormal && contact.normal.y <= bestNormalY))
            {
                continue;
            }

            bestNormalY = contact.normal.y;
            surfaceNormal = contact.normal;
            foundGroundNormal = true;
        }

        return foundGroundNormal;
    }

    private bool TryFindRewindImmunitySupportSurfaceBelow(
        out RewindImmunitySupportSurface supportSurface,
        out Collider2D supportCollider)
    {
        supportSurface = null;
        supportCollider = null;
        if (body == null || bodyCollider == null || !bodyCollider.enabled)
        {
            return false;
        }

        var hitCount = bodyCollider.Cast(
            Vector2.down,
            CreateSolidContactFilter(),
            groundHits,
            groundCheckDistance);
        for (var i = 0; i < hitCount; i++)
        {
            var hit = groundHits[i];
            if (hit.normal.y > MinGroundContactNormalY &&
                TryGetRewindImmunitySupportSurface(hit.collider, out supportSurface))
            {
                supportCollider = hit.collider;
                return true;
            }
        }

        var contactCount = body.GetContacts(CreateSolidContactFilter(), groundContacts);
        var bodyBottomY = bodyCollider.bounds.min.y;
        var maxGroundContactY = bodyBottomY + ClimbDetachGroundContactBottomTolerance;
        for (var i = 0; i < contactCount; i++)
        {
            var contact = groundContacts[i];
            var hitCollider = GetOtherContactCollider(contact);
            if (hitCollider == null ||
                Mathf.Abs(contact.normal.y) <= MinGroundContactNormalY ||
                contact.point.y > maxGroundContactY)
            {
                continue;
            }

            if (TryGetRewindImmunitySupportSurface(hitCollider, out supportSurface))
            {
                supportCollider = hitCollider;
                return true;
            }
        }

        return false;
    }

    private bool IsStillStandingOnCachedRewindImmunitySupportSurface()
    {
        if (bodyCollider == null ||
            !bodyCollider.enabled ||
            rewindImmunitySupportSurface == null ||
            !rewindImmunitySupportSurface.isActiveAndEnabled ||
            rewindImmunitySupportCollider == null ||
            !rewindImmunitySupportCollider.enabled)
        {
            ClearRewindImmunitySupportSurface();
            return false;
        }

        var playerBounds = bodyCollider.bounds;
        var supportBounds = rewindImmunitySupportCollider.bounds;
        var hasHorizontalOverlap = playerBounds.max.x > supportBounds.min.x &&
                                   playerBounds.min.x < supportBounds.max.x;
        var verticalOffsetFromTop = playerBounds.min.y - supportBounds.max.y;
        var isAtSupportTop = verticalOffsetFromTop >= -RewindImmunitySupportVerticalTolerance &&
                             verticalOffsetFromTop <= groundCheckDistance + RewindImmunitySupportVerticalTolerance;
        if (hasHorizontalOverlap && isAtSupportTop)
        {
            return true;
        }

        ClearRewindImmunitySupportSurface();
        return false;
    }

    private void ClearRewindImmunitySupportSurface()
    {
        isStandingOnRewindImmunitySupportSurface = false;
        rewindImmunitySupportSurface = null;
        rewindImmunitySupportCollider = null;
    }

    private Collider2D GetOtherContactCollider(ContactPoint2D contact)
    {
        if (contact.collider == bodyCollider)
        {
            return contact.otherCollider;
        }

        if (contact.otherCollider == bodyCollider)
        {
            return contact.collider;
        }

        return null;
    }

    private BottomSupportSurfaceType GetBottomSupportSurfaceType()
    {
        if (body == null || bodyCollider == null)
        {
            return BottomSupportSurfaceType.None;
        }

        var hitCount = body.GetContacts(CreateSolidContactFilter(), groundContacts);
        if (hitCount <= 0)
        {
            return BottomSupportSurfaceType.None;
        }

        var bodyBottomY = bodyCollider.bounds.min.y;
        var maxGroundContactY = bodyBottomY + ClimbDetachGroundContactBottomTolerance;
        var foundOneWaySupport = false;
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

            if (IsSolidObstacle(hitCollider))
            {
                return BottomSupportSurfaceType.SolidClimbBlockingSupport;
            }

            if (IsOneWayPlatformCollider(hitCollider))
            {
                foundOneWaySupport = true;
            }
        }

        return foundOneWaySupport
            ? BottomSupportSurfaceType.OneWayPlatformSupport
            : BottomSupportSurfaceType.None;
    }

    private bool ShouldBlockDownwardClimbAttach(float requestedVerticalInput)
    {
        return requestedVerticalInput < -0.01f &&
               GetBottomSupportSurfaceType() == BottomSupportSurfaceType.SolidClimbBlockingSupport;
    }

    private bool IsStompCollision(Collision2D collision, CommonEnemyBehaviour enemy)
    {
        if (!IsAirborne && !isClimbing)
        {
            return false;
        }

        var enemyCollider = enemy.GetComponent<Collider2D>();
        if (enemyCollider == null)
        {
            return false;
        }

        var playerBottom = bodyCollider.bounds.min.y;

        foreach (var contact in collision.contacts)
        {
            if (contact.point.y <= playerBottom + 0.2f)
            {
                return true;
            }
        }

        return playerBottom >= enemyCollider.bounds.max.y - 0.15f;
    }

    private void BounceAfterStomp()
    {
        var useHighBounce = maxFallSpeedSinceUngrounded >= stompBounceSpeedThreshold;
        var velocity = body.linearVelocity;
        velocity.y = useHighBounce
            ? highSpeedStompVerticalSpeed
            : minimumStompVerticalSpeed;
        ClearSlopeFollowState();
        body.linearVelocity = velocity;
        PlayStompBounceClip(useHighBounce);
        ResetAirborneFallSpeedCache();
    }

    public void Die()
    {
        if (!Application.isPlaying)
        {
            Debug.LogWarning($"Ignored {nameof(PlayerController)}.{nameof(Die)} on '{name}' outside Play Mode.", this);
            return;
        }

        if (isDead)
        {
            return;
        }

        PlayRandomDeathClip();
        ApplyDeathState();
    }

    private void DieFromEnemyCollision()
    {
        if (!Application.isPlaying)
        {
            Debug.LogWarning($"Ignored {nameof(PlayerController)}.{nameof(DieFromEnemyCollision)} on '{name}' outside Play Mode.", this);
            return;
        }

        if (isDead)
        {
            return;
        }

        PlayEnemyKillClip();
        PlayRandomDeathClip();
        ApplyDeathState();
    }

    private void ApplyDeathState()
    {
        isDead = true;
        horizontalInput = 0f;
        verticalInput = 0f;
        jumpQueued = false;
        playerDrivenHorizontalVelocity = 0f;
        isClimbing = false;
        activeClimbZone = null;
        detachFromClimbQueued = false;
        detachDirection = 0;
        climbReattachCooldownRemaining = 0f;
        ClearClimbAlignmentAssist();
        hasGroundMovementSupport = false;
        hadGroundMovementSupportLastFrame = false;
        ClearSlopeFollowState();
        ResetClimbBoundsCenterHistory();
        ResetAirborneFallSpeedCache();
        RestoreIgnoredOneWayPlatformCollisions();
        body.linearVelocity = Vector2.zero;
        body.angularVelocity = 0f;
        body.gravityScale = defaultGravityScale;
        body.simulated = true;
        body.WakeUp();

        if (bodyCollider != null)
        {
            bodyCollider.enabled = false;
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

    private void OnValidate()
    {
        maxWalkableSlopeAngle = Mathf.Clamp(maxWalkableSlopeAngle, 0f, 89f);
        climbReattachCooldown = Mathf.Max(0f, climbReattachCooldown);
        climbBoundsCollider = ResolveClimbBoundsCollider();
        ValidateClimbBoundsCollider();
    }

    private float GetMinimumWalkableGroundNormalY()
    {
        return GroundConnectivity2D.GetMinimumGroundNormalYForSlopeAngle(maxWalkableSlopeAngle);
    }

    private Collider2D ResolveClimbBoundsCollider()
    {
        if (climbBoundsCollider != null)
        {
            return climbBoundsCollider;
        }

        var climbBoundsTransform = transform.Find(ClimbBoundsObjectName);
        return climbBoundsTransform != null ? climbBoundsTransform.GetComponent<Collider2D>() : null;
    }

    private void ValidateClimbBoundsCollider()
    {
        if (climbBoundsCollider == null)
        {
            return;
        }

        climbBoundsCollider.isTrigger = true;
    }

    private bool IsSelfCollider(Collider2D collider)
    {
        return collider == null || (body != null && collider.attachedRigidbody == body);
    }

    private float GetPlatformCompensationVelocityX()
    {
        if (platformRider == null)
        {
            platformRider = GetComponent<PlatformRider2D>();
        }

        return platformRider != null ? platformRider.CurrentPlatformVelocity.x : 0f;
    }

    private void EnsureAudioSource()
    {
        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>();
        }

        if (audioSource == null && Application.isPlaying)
        {
            audioSource = gameObject.AddComponent<AudioSource>();
        }

        if (audioSource == null)
        {
            return;
        }

        audioSource.playOnAwake = false;
        audioSource.loop = false;
        SpatialSfxAudio.Apply(audioSource);
    }

    private void EnsureRewindImmunityVisual()
    {
        if (!Application.isPlaying || GetComponent<PlayerRewindImmunityVisual>() != null)
        {
            return;
        }

        gameObject.AddComponent<PlayerRewindImmunityVisual>();
    }

    private void PlayRandomJumpClip()
    {
        if (audioSource == null || jumpClips == null || jumpClips.Length == 0)
        {
            return;
        }

        var availableClipCount = 0;
        for (var i = 0; i < jumpClips.Length; i++)
        {
            if (jumpClips[i] != null)
            {
                availableClipCount++;
            }
        }

        if (availableClipCount == 0)
        {
            return;
        }

        var selectedClipIndex = Random.Range(0, availableClipCount);
        for (var i = 0; i < jumpClips.Length; i++)
        {
            var clip = jumpClips[i];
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

    private void PlayStompBounceClip(bool useHighBounce)
    {
        if (audioSource == null)
        {
            return;
        }

        var clip = useHighBounce ? stompBounceHighClip : stompBounceMidClip;
        if (clip == null)
        {
            return;
        }

        audioSource.PlayOneShot(clip);
    }

    private void PlayClimbingStompClip()
    {
        if (audioSource == null || climbingStompClip == null)
        {
            return;
        }

        audioSource.PlayOneShot(climbingStompClip);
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

    private void PlayEnemyKillClip()
    {
        if (audioSource == null || enemyKillClip == null)
        {
            return;
        }

        audioSource.PlayOneShot(enemyKillClip);
    }

    private int GetGroundConnectivityHorizontalSign()
    {
        if (horizontalInput > 0.01f)
        {
            return 1;
        }

        if (horizontalInput < -0.01f)
        {
            return -1;
        }

        var effectiveHorizontalVelocity = GetEffectiveGroundHorizontalVelocity();
        if (effectiveHorizontalVelocity > 0.01f)
        {
            return 1;
        }

        if (effectiveHorizontalVelocity < -0.01f)
        {
            return -1;
        }

        return 0;
    }

    private bool ShouldIgnoreGroundHit(Collider2D collider)
    {
        if (collider == null)
        {
            return false;
        }

        return CommonEnemyResolver.TryResolve(collider, out _);
    }

    private static bool IsSolidObstacle(Collider2D collider)
    {
        return collider != null && collider.GetComponentInParent<SolidObstacleMarker>() != null;
    }

    private static bool TryGetRewindImmunitySupportSurface(
        Collider2D collider,
        out RewindImmunitySupportSurface supportSurface)
    {
        supportSurface = collider != null
            ? collider.GetComponentInParent<RewindImmunitySupportSurface>()
            : null;
        return supportSurface != null;
    }

    private void UpdateAirborneFallSpeedCache(bool grounded, float verticalVelocity)
    {
        if (grounded || isClimbing)
        {
            ResetAirborneFallSpeedCache();
            return;
        }

        if (verticalVelocity < 0f)
        {
            maxFallSpeedSinceUngrounded = Mathf.Max(maxFallSpeedSinceUngrounded, -verticalVelocity);
        }
    }

    private void ResetAirborneFallSpeedCache()
    {
        maxFallSpeedSinceUngrounded = 0f;
    }

    private void ClearSlopeFollowState()
    {
        isFollowingSlope = false;
    }
}
