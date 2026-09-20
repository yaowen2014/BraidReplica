using UnityEngine;

[RequireComponent(typeof(Animator), typeof(Rigidbody2D), typeof(Collider2D))]
[RewindState("game.player-animation-driver/v1")]
public sealed partial class PlayerAnimationValidationDriver : MonoBehaviour, IRewindPostRestore
{
    private enum AirPhase
    {
        JumpStart = 0,
        JumpApex = 1,
        JumpFall = 2
    }

    private static readonly int MoveSpeedHash = Animator.StringToHash("MoveSpeed");
    private static readonly int GroundedHash = Animator.StringToHash("Grounded");
    private static readonly int ClimbingHash = Animator.StringToHash("Climbing");
    private static readonly int DeadHash = Animator.StringToHash("Dead");
    private static readonly int AirPhaseHash = Animator.StringToHash("AirPhase");
    private static readonly int ClimbPlaybackSpeedHash = Animator.StringToHash("ClimbPlaybackSpeed");

    [SerializeField] private SpriteRenderer spriteRenderer;
    [SerializeField] private float moveThreshold = 0.05f;
    [SerializeField, Min(0f)] private float climbMotionThreshold = 0.05f;
    [SerializeField, Min(0f)] private float apexVerticalSpeedThreshold = 0.2f;
    [SerializeField, Min(0f)] private float fallEntryVerticalSpeedThreshold = 1.25f;
    [SerializeField] private float groundCheckDistance = 0.12f;

    // The facing is authoritative presentation state, not a per-frame guess: it is recorded with the
    // frame so a rewind can restore exactly what the player saw. Deriving it from the horizontal
    // movement between two rewind frames flipped the sprite on rewind start (the first step could be
    // read before the restored frame settled) and could not answer frames without movement at all.
    [RewindField] private bool facingLeft;

    private Animator animator;
    private Rigidbody2D body;
    private Collider2D bodyCollider;
    private readonly RaycastHit2D[] groundHits = new RaycastHit2D[4];
    private PlayerController playerController;
    private AirPhase currentAirPhase = AirPhase.JumpStart;
    private RewindEntity rewindEntity;

    private void Awake()
    {
        animator = GetComponent<Animator>();
        body = GetComponent<Rigidbody2D>();
        bodyCollider = GetComponent<Collider2D>();
        spriteRenderer = spriteRenderer != null ? spriteRenderer : GetComponent<SpriteRenderer>();
        playerController = GetComponent<PlayerController>();
        EnsureCentralizedRewindEntity();
    }

    private void OnEnable()
    {
        EnsureCentralizedRewindEntity();
    }

    private void LateUpdate()
    {
        if (animator == null || body == null)
        {
            return;
        }

        var manager = TimeRewindManager.Instance;
        if (manager != null && manager.IsRewindingFor(this))
        {
            // The frame's facing was restored with the rest of the channel payload: only mirror it.
            ApplyFacingVisual();
            return;
        }

        var dead = IsDead();
        var moveSpeed = Mathf.Abs(GetPlayerDrivenHorizontalSpeed());
        var grounded = IsGrounded();
        var climbing = IsClimbing();
        currentAirPhase = DetermineAirPhase(dead, grounded, climbing);

        animator.SetBool(DeadHash, dead);
        animator.SetFloat(MoveSpeedHash, dead || moveSpeed <= moveThreshold ? 0f : moveSpeed);
        animator.SetBool(GroundedHash, !dead && grounded);
        animator.SetBool(ClimbingHash, !dead && climbing);
        animator.SetInteger(AirPhaseHash, (int)currentAirPhase);
        animator.SetFloat(ClimbPlaybackSpeedHash, ShouldFreezeClimbAnimation(dead, climbing) ? 0f : 1f);

        if (spriteRenderer != null)
        {
            spriteRenderer.color = Color.white;

            if (!dead)
            {
                var facingSpeed = GetFacingHorizontalSpeed();
                if (Mathf.Abs(facingSpeed) > moveThreshold)
                {
                    facingLeft = facingSpeed < 0f;
                }
            }

            ApplyFacingVisual();
        }
    }

    public void SynchronizeRewindDerivedState()
    {
        ApplyFacingVisual();
    }

    private void ApplyFacingVisual()
    {
        if (spriteRenderer != null)
        {
            spriteRenderer.flipX = facingLeft;
        }
    }

    private void EnsureCentralizedRewindEntity()
    {
        rewindEntity = rewindEntity != null ? rewindEntity : GetComponent<RewindEntity>();
        if (rewindEntity == null)
        {
            rewindEntity = gameObject.AddComponent<RewindEntity>();
        }

        if (TimeRewindManager.Instance != null)
        {
            TimeRewindManager.Instance.RegisterEntity(rewindEntity);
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
        return playerController != null ? playerController.AnimationHorizontalSpeed : (body != null ? body.linearVelocity.x : 0f);
    }

    private float GetFacingHorizontalSpeed()
    {
        return playerController != null ? playerController.AnimationHorizontalSpeed : (body != null ? body.linearVelocity.x : 0f);
    }

    private AirPhase DetermineAirPhase(bool dead, bool grounded, bool climbing)
    {
        if (dead || grounded || climbing || body == null)
        {
            return AirPhase.JumpStart;
        }

        var verticalSpeed = body.linearVelocity.y;
        if (verticalSpeed >= apexVerticalSpeedThreshold)
        {
            return AirPhase.JumpStart;
        }

        if (verticalSpeed <= -fallEntryVerticalSpeedThreshold)
        {
            return AirPhase.JumpFall;
        }

        return AirPhase.JumpApex;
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

        if (playerController != null)
        {
            // PlayerController owns the gameplay grounding decision. A second
            // Collider.Cast here can see a one-way edge inside the player's body
            // before the feet have reached it, causing Walking during a jump.
            return playerController.IsGrounded;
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

        return CommonEnemyResolver.TryResolve(collider, out _);
    }
}
