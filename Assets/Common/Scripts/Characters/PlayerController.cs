using UnityEngine;
using UnityEngine.InputSystem;
using System.Collections.Generic;

[RequireComponent(typeof(Rigidbody2D), typeof(Collider2D), typeof(RewindableRigidbody2D))]
public sealed class PlayerController : MonoBehaviour, IRewindable
{
    private const int MaxClimbZoneOverlapResults = 8;
    private const float ClimbDownOneWayPlatformPassThroughCheckDistance = 0.08f;

    private struct Snapshot
    {
        public bool IsDead;
        public bool ColliderEnabled;
        public bool SpriteVisible;
    }

    [SerializeField] private float moveSpeed = 6.5f;
    [SerializeField] private float jumpVelocity = 9.5f;
    [SerializeField] private float stompBounceVelocity = 6.5f;
    [SerializeField] private float groundCheckDistance = 0.12f;
    [SerializeField] private float verticalConnectivityTolerance = 4f;
    [SerializeField] private float verticalConnectivityProbeInset = 0.05f;
    [SerializeField] private bool enableClimbDebug;
    [SerializeField] private Color groundedColor = new(0.25f, 0.7f, 1f);
    [SerializeField] private Color airborneColor = new(0.55f, 0.9f, 1f);
    [SerializeField] private Color climbingColor = new(0.9f, 0.95f, 0.55f);

    private readonly RaycastHit2D[] groundHits = new RaycastHit2D[4];
    private readonly RaycastHit2D[] supportHits = new RaycastHit2D[8];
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
    private bool jumpQueued;
    private bool isDead;
    private bool isClimbing;
    private bool detachFromClimbQueued;
    private int detachDirection;
    private float defaultGravityScale;
    private ClimbableZone activeClimbZone;
    private bool hasGroundMovementSupport;
    private bool hadGroundMovementSupportLastFrame;

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        bodyCollider = GetComponent<Collider2D>();
        spriteRenderer = GetComponent<SpriteRenderer>();
        platformRider = GetComponent<PlatformRider2D>();
        if (platformRider == null && Application.isPlaying)
        {
            platformRider = gameObject.AddComponent<PlatformRider2D>();
        }

        defaultGravityScale = body.gravityScale;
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
        RestoreIgnoredOneWayPlatformCollisions();

        if (TimeRewindManager.Instance != null)
        {
            TimeRewindManager.Instance.Unregister(this);
        }
    }

    private void Update()
    {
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
    }

    private void FixedUpdate()
    {
        var manager = TimeRewindManager.Instance;
        if ((manager != null && manager.IsRewindingFor(this)) || isDead)
        {
            return;
        }

        if (detachFromClimbQueued)
        {
            ApplyQueuedClimbDetach();
            UpdateVisuals();
            return;
        }

        if (isClimbing && activeClimbZone != null)
        {
            var boundaryDetachDirection = activeClimbZone.GetBoundaryDetachDirection(bodyCollider.bounds);
            if (boundaryDetachDirection != 0)
            {
                QueueClimbDetach(boundaryDetachDirection);
                ApplyQueuedClimbDetach();
                UpdateVisuals();
                return;
            }
        }

        if (isClimbing && activeClimbZone != null)
        {
            UpdateClimbDownOneWayPlatformPassThrough();
            body.gravityScale = 0f;
            body.linearVelocity = activeClimbZone.GetClimbVelocity(horizontalInput, verticalInput);
            jumpQueued = false;
            hasGroundMovementSupport = false;
            hadGroundMovementSupportLastFrame = false;
            UpdateVisuals();
            return;
        }

        var horizontalSign = GetGroundConnectivityHorizontalSign();
        var grounded = GroundConnectivity2D.HasContinuousGroundSupport(
            body,
            bodyCollider,
            groundCheckDistance,
            verticalConnectivityTolerance,
            verticalConnectivityProbeInset,
            hadGroundMovementSupportLastFrame,
            horizontalSign,
            verticalConnectivityProbeInset,
            groundHits,
            supportHits);

        if (grounded && horizontalSign != 0)
        {
            GroundConnectivity2D.TryTraverseConnectedStepAhead(
                body,
                bodyCollider,
                groundCheckDistance,
                verticalConnectivityTolerance,
                verticalConnectivityProbeInset,
                horizontalSign,
                verticalConnectivityProbeInset,
                supportHits);
        }

        var velocity = body.linearVelocity;
        velocity.x = InputDrivenHorizontalSpeed + GetPlatformCompensationVelocityX();

        if (jumpQueued && grounded)
        {
            velocity.y = jumpVelocity;
        }

        body.linearVelocity = velocity;
        jumpQueued = false;
        body.gravityScale = defaultGravityScale;
        hasGroundMovementSupport = grounded;
        hadGroundMovementSupportLastFrame = grounded;

        UpdateVisuals(grounded);
    }

    public bool IsClimbing => isClimbing;
    public bool EnableClimbDebug => enableClimbDebug;
    public bool HasActiveHorizontalInput => Mathf.Abs(horizontalInput) > 0.01f;
    public float InputDrivenHorizontalSpeed => horizontalInput * moveSpeed;
    public float PlatformCompensationSpeed => GetPlatformCompensationVelocityX();
    public bool HasGroundMovementSupport => hasGroundMovementSupport;

    private void UpdateClimbState()
    {
        using var updateDebugScope = ClimbDebugLogSampling.BeginUpdateChain(enableClimbDebug);
        var hasClimbIntent = Mathf.Abs(verticalInput) > 0.01f || Mathf.Abs(horizontalInput) > 0.01f || jumpQueued;
        var candidateZone = !isClimbing && Mathf.Abs(verticalInput) > 0.01f
            ? FindBestCurrentClimbZone(horizontalInput, verticalInput)
            : null;
        if (hasClimbIntent)
        {
            var shouldAttach = candidateZone != null;
            LogClimbDebug(
                $"UpdateClimbState h={horizontalInput:F2} v={verticalInput:F2} jump={jumpQueued} " +
                $"active={GetZoneName(isClimbing ? activeClimbZone : candidateZone)} " +
                $"isClimbing={isClimbing} shouldAttach={shouldAttach} playerBounds={bodyCollider.bounds}");
        }

        if (isClimbing)
        {
            if (activeClimbZone == null)
            {
                LogClimbDebug("UpdateClimbState stopping climb because active zone is null.");
                StopClimbing();
                return;
            }

            if (!activeClimbZone.Overlaps(bodyCollider.bounds))
            {
                LogClimbDebugImmediate(
                    $"UpdateClimbState stopping climb because player no longer overlaps active zone={GetZoneName(activeClimbZone)} " +
                    $"playerBounds={bodyCollider.bounds} zoneBounds={GetZoneBounds(activeClimbZone)}");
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
            BeginClimbing(candidateZone);
        }
    }

    private void BeginClimbing(ClimbableZone zone)
    {
        activeClimbZone = zone;
        isClimbing = true;
        detachFromClimbQueued = false;
        detachDirection = 0;
        jumpQueued = false;
        SnapHorizontallyIntoClimbZone(zone);
        body.gravityScale = 0f;
        body.linearVelocity = Vector2.zero;
        LogClimbDebug(
            $"BeginClimbing zone={GetZoneName(zone)} playerPos={transform.position} " +
            $"zoneBounds={GetZoneBounds(zone)} playerBounds={bodyCollider.bounds}");
    }

    private void StopClimbing()
    {
        LogClimbDebug(
            $"StopClimbing active={GetZoneName(activeClimbZone)} playerPos={transform.position}");
        isClimbing = false;
        body.gravityScale = defaultGravityScale;
        RestoreIgnoredOneWayPlatformCollisions();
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
        activeClimbZone = null;

        var velocity = body.linearVelocity;
        velocity.x = detachDirection * zone.DetachHorizontalSpeed;
        velocity.y = 0f;
        body.linearVelocity = velocity;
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

        var filter = new ContactFilter2D
        {
            useTriggers = true
        };

        var hitCount = bodyCollider.Overlap(filter, climbZoneOverlapResults);
        var playerBounds = bodyCollider.bounds;
        ClimbableZone bestZone = null;
        var bestCoverage = 0f;
        var bestCenterDistanceSqr = float.PositiveInfinity;

        for (var i = 0; i < hitCount; i++)
        {
            var overlapCollider = climbZoneOverlapResults[i];
            if (overlapCollider == null || overlapCollider == bodyCollider)
            {
                continue;
            }

            var zone = overlapCollider.GetComponent<ClimbableZone>();
            if (zone == null || !zone.ShouldAutoAttach(horizontalInput, verticalInput))
            {
                continue;
            }

            if (!zone.MeetsAutoAttachCoverage(playerBounds))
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

    private void SnapHorizontallyIntoClimbZone(ClimbableZone zone)
    {
        if (zone == null || body == null || bodyCollider == null)
        {
            return;
        }

        var snappedX = zone.GetHorizontalSnapX(bodyCollider.bounds);
        if (Mathf.Abs(snappedX - body.position.x) <= 0.0001f)
        {
            return;
        }

        transform.position = new Vector3(snappedX, transform.position.y, transform.position.z);
        body.position = new Vector2(snappedX, body.position.y);
        Physics2D.SyncTransforms();
        LogClimbDebug(
            $"SnapHorizontallyIntoClimbZone zone={zone.name} snappedX={snappedX:F3} " +
            $"playerBounds={bodyCollider.bounds} zoneBounds={GetZoneBounds(zone)}");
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

        var enemy = collision.gameObject.GetComponent<EnemyPatrol>();
        if (enemy == null || enemy.IsDead)
        {
            return;
        }

        if (IsStompCollision(collision, enemy))
        {
            enemy.Die();
            BounceAfterStomp();
            return;
        }

        Die();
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
            SpriteVisible = spriteRenderer != null && spriteRenderer.enabled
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
        detachFromClimbQueued = false;
        hasGroundMovementSupport = false;
        hadGroundMovementSupportLastFrame = false;
        RestoreIgnoredOneWayPlatformCollisions();
    }

    public void OnRewindEnd()
    {
        hasGroundMovementSupport = false;
        hadGroundMovementSupportLastFrame = false;
        RestoreIgnoredOneWayPlatformCollisions();
    }

    private bool IsGrounded()
    {
        return GroundConnectivity2D.IsGrounded(bodyCollider, groundCheckDistance, groundHits);
    }

    private bool IsStompCollision(Collision2D collision, EnemyPatrol enemy)
    {
        if (body.linearVelocity.y > 0.05f)
        {
            return false;
        }

        var enemyCollider = enemy.GetComponent<Collider2D>();
        if (enemyCollider == null)
        {
            return false;
        }

        var playerBottom = bodyCollider.bounds.min.y;
        if (playerBottom < enemyCollider.bounds.center.y)
        {
            return false;
        }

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
        var velocity = body.linearVelocity;
        velocity.y = stompBounceVelocity;
        body.linearVelocity = velocity;
    }

    public void Die()
    {
        if (isDead)
        {
            return;
        }

        isDead = true;
        horizontalInput = 0f;
        jumpQueued = false;
        hasGroundMovementSupport = false;
        hadGroundMovementSupportLastFrame = false;
        RestoreIgnoredOneWayPlatformCollisions();
        body.linearVelocity = Vector2.zero;
        body.angularVelocity = 0f;
        body.simulated = false;

        if (bodyCollider != null)
        {
            bodyCollider.enabled = false;
        }

        if (spriteRenderer != null)
        {
            spriteRenderer.enabled = false;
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

    private float GetPlatformCompensationVelocityX()
    {
        if (platformRider == null)
        {
            platformRider = GetComponent<PlatformRider2D>();
        }

        return platformRider != null ? platformRider.CurrentPlatformVelocity.x : 0f;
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

        var effectiveHorizontalVelocity = body != null ? body.linearVelocity.x : 0f;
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
}
