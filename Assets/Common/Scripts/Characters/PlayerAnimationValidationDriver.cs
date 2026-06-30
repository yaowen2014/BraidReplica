using UnityEngine;

[RequireComponent(typeof(Animator), typeof(Rigidbody2D), typeof(Collider2D))]
public sealed class PlayerAnimationValidationDriver : MonoBehaviour
{
    private static readonly int MoveSpeedHash = Animator.StringToHash("MoveSpeed");
    private static readonly int GroundedHash = Animator.StringToHash("Grounded");
    private static readonly int ClimbingHash = Animator.StringToHash("Climbing");
    private static readonly int DeadHash = Animator.StringToHash("Dead");

    [SerializeField] private SpriteRenderer spriteRenderer;
    [SerializeField] private float moveThreshold = 0.05f;
    [SerializeField] private float climbMotionThreshold = 0.05f;
    [SerializeField] private float groundCheckDistance = 0.12f;

    private Animator animator;
    private Rigidbody2D body;
    private Collider2D bodyCollider;
    private readonly RaycastHit2D[] groundHits = new RaycastHit2D[4];
    private PlayerController playerController;

    private void Awake()
    {
        animator = GetComponent<Animator>();
        body = GetComponent<Rigidbody2D>();
        bodyCollider = GetComponent<Collider2D>();
        spriteRenderer = spriteRenderer != null ? spriteRenderer : GetComponent<SpriteRenderer>();
        playerController = GetComponent<PlayerController>();
    }

    private void LateUpdate()
    {
        if (animator == null || body == null)
        {
            return;
        }

        var dead = IsDead();
        var moveSpeed = Mathf.Abs(GetPlayerDrivenHorizontalSpeed());
        var grounded = IsGrounded();
        var climbing = IsClimbing();

        animator.SetBool(DeadHash, dead);
        animator.SetFloat(MoveSpeedHash, dead || moveSpeed <= moveThreshold ? 0f : moveSpeed);
        animator.SetBool(GroundedHash, !dead && grounded);
        animator.SetBool(ClimbingHash, !dead && climbing);
        animator.speed = ShouldFreezeClimbAnimation(dead, climbing) ? 0f : 1f;

        if (spriteRenderer != null)
        {
            spriteRenderer.color = Color.white;

            if (!dead)
            {
                var facingSpeed = GetFacingHorizontalSpeed();
                if (Mathf.Abs(facingSpeed) > moveThreshold)
                {
                    spriteRenderer.flipX = facingSpeed < 0f;
                }
            }
        }
    }

    private bool IsClimbing()
    {
        return playerController != null && playerController.IsClimbing;
    }

    private bool IsDead()
    {
        return playerController != null && playerController.IsDead;
    }

    private float GetPlayerDrivenHorizontalSpeed()
    {
        return playerController != null ? playerController.PlayerDrivenHorizontalSpeed : (body != null ? body.linearVelocity.x : 0f);
    }

    private float GetFacingHorizontalSpeed()
    {
        return playerController != null ? playerController.PlayerDrivenHorizontalSpeed : (body != null ? body.linearVelocity.x : 0f);
    }

    private bool ShouldFreezeClimbAnimation(bool dead, bool climbing)
    {
        if (dead || !climbing || body == null)
        {
            return false;
        }

        return body.linearVelocity.sqrMagnitude <= climbMotionThreshold * climbMotionThreshold;
    }

    private bool IsGrounded()
    {
        if (IsDead())
        {
            return false;
        }

        var connectivityGrounded = playerController != null && playerController.HasGroundMovementSupport;
        if (connectivityGrounded)
        {
            return true;
        }

        if (bodyCollider == null)
        {
            return false;
        }

        var filter = new ContactFilter2D
        {
            useTriggers = false
        };

        var hitCount = bodyCollider.Cast(Vector2.down, filter, groundHits, groundCheckDistance);
        for (var i = 0; i < hitCount; i++)
        {
            if (ShouldIgnoreGroundHit(groundHits[i].collider))
            {
                continue;
            }

            if (groundHits[i].normal.y > 0.2f)
            {
                return true;
            }
        }

        return false;
    }

    private static bool ShouldIgnoreGroundHit(Collider2D collider)
    {
        if (collider == null)
        {
            return false;
        }

        return collider.GetComponent<EnemyPatrol>() != null ||
               collider.GetComponentInParent<EnemyPatrol>() != null;
    }
}
