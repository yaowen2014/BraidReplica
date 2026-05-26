using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(Rigidbody2D), typeof(Collider2D))]
public sealed class KC001PlayerController : MonoBehaviour
{
    [SerializeField] private float moveSpeed = 6f;
    [SerializeField] private float jumpVelocity = 9f;
    [SerializeField] private float stompBounceVelocity = 6.5f;
    [SerializeField] private float groundCheckDistance = 0.1f;
    [SerializeField] private float deathReloadDelay = 0.6f;
    [SerializeField] private Color groundedColor = new(0.25f, 0.7f, 1f);
    [SerializeField] private Color airborneColor = new(0.55f, 0.9f, 1f);

    private readonly RaycastHit2D[] groundHits = new RaycastHit2D[4];

    private Rigidbody2D body;
    private Collider2D bodyCollider;
    private SpriteRenderer spriteRenderer;
    private Vector3 spawnPosition;
    private float horizontalInput;
    private bool jumpQueued;
    private bool isDead;

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        bodyCollider = GetComponent<Collider2D>();
        spriteRenderer = GetComponent<SpriteRenderer>();
        spawnPosition = transform.position;
    }

    private void Update()
    {
        if (isDead)
        {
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

        if (keyboard.rKey.wasPressedThisFrame)
        {
            ResetCheck();
        }
    }

    private void FixedUpdate()
    {
        if (isDead)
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
        if (isDead)
        {
            return;
        }

        var enemy = collision.gameObject.GetComponent<KC001EnemyPatrol>();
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

        DieAndReload();
    }

    public void ResetCheck()
    {
        StopAllCoroutines();
        isDead = false;
        transform.position = spawnPosition;
        body.linearVelocity = Vector2.zero;
        body.angularVelocity = 0f;
        body.simulated = true;
        horizontalInput = 0f;
        jumpQueued = false;

        if (bodyCollider != null)
        {
            bodyCollider.enabled = true;
        }

        if (spriteRenderer != null)
        {
            spriteRenderer.enabled = true;
        }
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

    private bool IsStompCollision(Collision2D collision, KC001EnemyPatrol enemy)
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

    private void DieAndReload()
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

        StartCoroutine(RestartCheckAfterDelay());
    }

    private System.Collections.IEnumerator RestartCheckAfterDelay()
    {
        yield return new WaitForSeconds(deathReloadDelay);

        foreach (var enemy in FindObjectsByType<KC001EnemyPatrol>(FindObjectsSortMode.None))
        {
            enemy.ResetCheck();
        }

        ResetCheck();
    }
}
