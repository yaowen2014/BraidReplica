using UnityEngine;

[RequireComponent(typeof(Animator), typeof(Rigidbody2D), typeof(Collider2D))]
public sealed class PlayerAnimationValidationDriver : MonoBehaviour
{
    [SerializeField] private SpriteRenderer spriteRenderer;
    [SerializeField] private float moveThreshold = 0.05f;
    [SerializeField] private float groundCheckDistance = 0.12f;

    private Animator animator;
    private Rigidbody2D body;
    private Collider2D bodyCollider;
    private readonly RaycastHit2D[] groundHits = new RaycastHit2D[4];
    private Component playerController;

    private void Awake()
    {
        animator = GetComponent<Animator>();
        body = GetComponent<Rigidbody2D>();
        bodyCollider = GetComponent<Collider2D>();
        spriteRenderer = spriteRenderer != null ? spriteRenderer : GetComponent<SpriteRenderer>();
        playerController = GetComponent("PlayerController");
    }

    private void LateUpdate()
    {
        if (animator == null || body == null)
        {
            return;
        }

        var moveSpeed = Mathf.Abs(body.linearVelocity.x);
        var grounded = IsGrounded();
        var climbing = IsClimbing();

        animator.SetFloat("MoveSpeed", moveSpeed > moveThreshold ? moveSpeed : 0f);
        animator.SetBool("Grounded", grounded);
        animator.SetBool("Climbing", climbing);
        animator.speed = 1f;

        if (spriteRenderer != null)
        {
            spriteRenderer.color = Color.white;
            if (Mathf.Abs(body.linearVelocity.x) > moveThreshold)
            {
                spriteRenderer.flipX = body.linearVelocity.x < 0f;
            }
        }
    }

    private bool IsClimbing()
    {
        if (playerController == null)
        {
            return false;
        }

        var property = playerController.GetType().GetProperty("IsClimbing");
        if (property != null && property.PropertyType == typeof(bool))
        {
            return (bool)property.GetValue(playerController);
        }

        return false;
    }

    private bool IsGrounded()
    {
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
            if (groundHits[i].normal.y > 0.2f)
            {
                return true;
            }
        }

        return false;
    }
}
