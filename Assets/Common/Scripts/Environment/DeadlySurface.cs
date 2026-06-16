using UnityEngine;

[RequireComponent(typeof(Rigidbody2D), typeof(Collider2D))]
public sealed class DeadlySurface : MonoBehaviour
{
    [SerializeField] private Collider2D killZone;
    [SerializeField] private Collider2D surfaceCollider;
    [SerializeField] private SpriteRenderer visualRenderer;

    private void Reset()
    {
        AssignReferences();
        ApplyColliderDefaults();
    }

    private void Awake()
    {
        AssignReferences();
        ApplyColliderDefaults();
    }

    private void OnValidate()
    {
        AssignReferences();
        ApplyColliderDefaults();
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (other == null)
        {
            return;
        }

        var player = FindPlayer(other);
        if (player != null)
        {
            if (!ShouldApplyHazardTo(player))
            {
                return;
            }

            player.Die();
            return;
        }

        var enemy = FindEnemy(other);
        if (enemy != null && !enemy.IsDead)
        {
            if (!ShouldApplyHazardTo(enemy))
            {
                return;
            }

            enemy.Die();
        }
    }

    private void AssignReferences()
    {
        if (surfaceCollider == null)
        {
            surfaceCollider = GetComponent<Collider2D>();
        }

        if (killZone == null)
        {
            var killZoneTransform = transform.Find("KillZone");
            if (killZoneTransform != null)
            {
                killZone = killZoneTransform.GetComponent<Collider2D>();
            }
        }

        if (visualRenderer == null)
        {
            var visualTransform = transform.Find("Visual");
            if (visualTransform != null)
            {
                visualRenderer = visualTransform.GetComponent<SpriteRenderer>();
            }
        }
    }

    private void ApplyColliderDefaults()
    {
        if (surfaceCollider != null)
        {
            surfaceCollider.isTrigger = false;
        }

        if (killZone != null)
        {
            killZone.isTrigger = true;
        }

        var body = GetComponent<Rigidbody2D>();
        if (body != null)
        {
            body.bodyType = RigidbodyType2D.Kinematic;
            body.simulated = true;
            body.gravityScale = 0f;
        }
    }

    private static PlayerController FindPlayer(Collider2D other)
    {
        var player = other.GetComponent<PlayerController>();
        if (player != null)
        {
            return player;
        }

        var attachedBody = other.attachedRigidbody;
        if (attachedBody != null)
        {
            player = attachedBody.GetComponent<PlayerController>();
            if (player != null)
            {
                return player;
            }
        }

        return other.GetComponentInParent<PlayerController>();
    }

    private static EnemyPatrol FindEnemy(Collider2D other)
    {
        var enemy = other.GetComponent<EnemyPatrol>();
        if (enemy != null)
        {
            return enemy;
        }

        var attachedBody = other.attachedRigidbody;
        if (attachedBody != null)
        {
            enemy = attachedBody.GetComponent<EnemyPatrol>();
            if (enemy != null)
            {
                return enemy;
            }
        }

        return other.GetComponentInParent<EnemyPatrol>();
    }

    private static bool ShouldApplyHazardTo(Component target)
    {
        var manager = TimeRewindManager.Instance;
        return manager == null || manager.ShouldAdvanceWorldSimulation(target);
    }
}
