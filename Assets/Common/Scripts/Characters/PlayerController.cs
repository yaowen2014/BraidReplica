using UnityEngine;
using UnityEngine.InputSystem;
using System.Collections.Generic;

[RequireComponent(typeof(Rigidbody2D), typeof(Collider2D), typeof(RewindableRigidbody2D))]
public sealed class PlayerController : MonoBehaviour, IRewindable
{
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
    [SerializeField] private bool enableClimbDebug;
    [SerializeField] private Color groundedColor = new(0.25f, 0.7f, 1f);
    [SerializeField] private Color airborneColor = new(0.55f, 0.9f, 1f);
    [SerializeField] private Color climbingColor = new(0.9f, 0.95f, 0.55f);

    private readonly RaycastHit2D[] groundHits = new RaycastHit2D[4];
    private readonly List<ClimbableZone> overlappingClimbZones = new();

    private Rigidbody2D body;
    private Collider2D bodyCollider;
    private SpriteRenderer spriteRenderer;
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

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        bodyCollider = GetComponent<Collider2D>();
        spriteRenderer = GetComponent<SpriteRenderer>();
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
            body.gravityScale = 0f;
            body.linearVelocity = activeClimbZone.GetClimbVelocity(horizontalInput, verticalInput);
            jumpQueued = false;
            UpdateVisuals();
            return;
        }

        var grounded = IsGrounded();
        var velocity = body.linearVelocity;
        velocity.x = horizontalInput * moveSpeed;

        if (jumpQueued && grounded)
        {
            velocity.y = jumpVelocity;
        }

        body.linearVelocity = velocity;
        jumpQueued = false;
        body.gravityScale = defaultGravityScale;

        UpdateVisuals(grounded);
    }

    public void RegisterClimbZone(ClimbableZone zone)
    {
        if (zone == null || overlappingClimbZones.Contains(zone))
        {
            return;
        }

        overlappingClimbZones.Add(zone);
        if (activeClimbZone == null)
        {
            activeClimbZone = zone;
        }

        LogClimbDebug(
            $"RegisterClimbZone zone={zone.name} count={overlappingClimbZones.Count} " +
            $"active={GetZoneName(activeClimbZone)} " +
            $"playerPos={transform.position} playerBounds={bodyCollider.bounds}");
    }

    public void UnregisterClimbZone(ClimbableZone zone)
    {
        if (zone == null)
        {
            return;
        }

        overlappingClimbZones.Remove(zone);

        if (activeClimbZone == zone)
        {
            activeClimbZone = ResolvePreferredClimbZone();
            if (isClimbing && activeClimbZone == null)
            {
                StopClimbing();
            }
        }

        LogClimbDebug(
            $"UnregisterClimbZone zone={zone.name} count={overlappingClimbZones.Count} " +
            $"active={GetZoneName(activeClimbZone)} " +
            $"playerPos={transform.position} playerBounds={bodyCollider.bounds}");
    }

    public bool IsClimbing => isClimbing;
    public bool EnableClimbDebug => enableClimbDebug;

    private void UpdateClimbState()
    {
        using var updateDebugScope = ClimbDebugLogSampling.BeginUpdateChain(enableClimbDebug);
        activeClimbZone = ResolvePreferredClimbZone();
        var hasClimbIntent = Mathf.Abs(verticalInput) > 0.01f || Mathf.Abs(horizontalInput) > 0.01f || jumpQueued;
        if (hasClimbIntent)
        {
            var shouldAttach = CanAttachToZone(activeClimbZone, horizontalInput, verticalInput);
            LogClimbDebug(
                $"UpdateClimbState h={horizontalInput:F2} v={verticalInput:F2} jump={jumpQueued} " +
                $"active={GetZoneName(activeClimbZone)} " +
                $"isClimbing={isClimbing} shouldAttach={shouldAttach} playerBounds={bodyCollider.bounds}");
        }

        if (isClimbing)
        {
            if (activeClimbZone == null)
            {
                LogClimbDebug("UpdateClimbState stopping climb because active zone resolved to null.");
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

        if (CanAttachToZone(activeClimbZone, horizontalInput, verticalInput))
        {
            BeginClimbing(activeClimbZone);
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

    private ClimbableZone ResolvePreferredClimbZone()
    {
        for (var i = overlappingClimbZones.Count - 1; i >= 0; i--)
        {
            var zone = overlappingClimbZones[i];
            if (zone == null || !IsOverlappingZone(zone))
            {
                LogClimbDebugImmediate(
                    $"ResolvePreferredClimbZone removing zone={GetZoneName(zone)} " +
                    $"isOverlapping={(zone != null && IsOverlappingZone(zone))} playerBounds={bodyCollider.bounds}");
                overlappingClimbZones.RemoveAt(i);
                continue;
            }

            return zone;
        }

        return null;
    }

    private bool CanAttachToZone(ClimbableZone zone, float horizontalInput, float verticalInput)
    {
        return zone != null &&
               zone.MeetsAutoAttachCoverage(bodyCollider.bounds) &&
               zone.ShouldAutoAttach(horizontalInput, verticalInput);
    }

    private bool IsOverlappingZone(ClimbableZone zone)
    {
        return zone != null && bodyCollider != null && zone.Overlaps(bodyCollider.bounds);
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
    }

    public void OnRewindEnd()
    {
    }

    private bool IsGrounded()
    {
        var filter = new ContactFilter2D
        {
            useTriggers = false
        };

        var hitCount = bodyCollider.Cast(Vector2.down, filter, groundHits, groundCheckDistance);

        for (var i = 0; i < hitCount; i++)
        {
            if (groundHits[i].normal.y > 0.2f)
            {
                return true;
            }
        }

        return false;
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

    private void Die()
    {
        if (isDead)
        {
            return;
        }

        isDead = true;
        horizontalInput = 0f;
        jumpQueued = false;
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
}
