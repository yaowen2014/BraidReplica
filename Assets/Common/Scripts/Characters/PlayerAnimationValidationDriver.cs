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

        var moveSpeed = Mathf.Abs(GetPlayerDrivenHorizontalSpeed());
        var grounded = IsGrounded();
        var climbing = IsClimbing();

        animator.SetFloat("MoveSpeed", moveSpeed > moveThreshold ? moveSpeed : 0f);
        animator.SetBool("Grounded", grounded);
        animator.SetBool("Climbing", climbing);
        animator.speed = 1f;

        if (spriteRenderer != null)
        {
            spriteRenderer.color = Color.white;
            var facingSpeed = GetFacingHorizontalSpeed();
            if (Mathf.Abs(facingSpeed) > moveThreshold)
            {
                spriteRenderer.flipX = facingSpeed < 0f;
            }
        }
    }

    private bool IsClimbing()
    {
        return GetPlayerBoolProperty("IsClimbing", false);
    }

    private float GetPlayerDrivenHorizontalSpeed()
    {
        return GetPlayerFloatProperty("PlayerDrivenHorizontalSpeed", body != null ? body.linearVelocity.x : 0f);
    }

    private float GetFacingHorizontalSpeed()
    {
        return GetPlayerFloatProperty("PlayerDrivenHorizontalSpeed", body != null ? body.linearVelocity.x : 0f);
    }

    private bool GetPlayerBoolProperty(string propertyName, bool defaultValue)
    {
        if (playerController == null)
        {
            return defaultValue;
        }

        var property = playerController.GetType().GetProperty(propertyName);
        if (property != null && property.PropertyType == typeof(bool))
        {
            return (bool)property.GetValue(playerController);
        }

        return defaultValue;
    }

    private float GetPlayerFloatProperty(string propertyName, float defaultValue)
    {
        if (playerController == null)
        {
            return defaultValue;
        }

        var property = playerController.GetType().GetProperty(propertyName);
        if (property != null && property.PropertyType == typeof(float))
        {
            return (float)property.GetValue(playerController);
        }

        return defaultValue;
    }

    private bool IsGrounded()
    {
        var connectivityGrounded = GetPlayerBoolProperty("HasGroundMovementSupport", false);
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
