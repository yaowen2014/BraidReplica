using UnityEngine;
using UnityEngine.InputSystem;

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
    [SerializeField] private Color groundedColor = new(0.25f, 0.7f, 1f);
    [SerializeField] private Color airborneColor = new(0.55f, 0.9f, 1f);

    private readonly RaycastHit2D[] groundHits = new RaycastHit2D[4];

    private Rigidbody2D body;
    private Collider2D bodyCollider;
    private SpriteRenderer spriteRenderer;
    private RewindBuffer<Snapshot> buffer;
    private float horizontalInput;
    private bool jumpQueued;
    private bool isDead;

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        bodyCollider = GetComponent<Collider2D>();
        spriteRenderer = GetComponent<SpriteRenderer>();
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
            jumpQueued = false;
            return;
        }

        var keyboard = Keyboard.current;
        horizontalInput = 0f;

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

        if (keyboard.spaceKey.wasPressedThisFrame)
        {
            jumpQueued = true;
        }
    }

    private void FixedUpdate()
    {
        var manager = TimeRewindManager.Instance;
        if ((manager != null && manager.IsRewindingFor(this)) || isDead)
        {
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

        if (spriteRenderer != null)
        {
            spriteRenderer.color = grounded ? groundedColor : airborneColor;
        }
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
        jumpQueued = false;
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
