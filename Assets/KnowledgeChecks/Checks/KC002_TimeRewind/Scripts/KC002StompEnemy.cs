using UnityEngine;

[RequireComponent(typeof(Collider2D))]
public sealed class KC002StompEnemy : MonoBehaviour
{
    [SerializeField] private float stompBounceVelocity = 7f;

    private EnemyPatrol enemy;
    private Collider2D enemyCollider;

    private void Awake()
    {
        enemy = GetComponent<EnemyPatrol>();
        enemyCollider = GetComponent<Collider2D>();
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        var manager = TimeRewindManager.Instance;
        if ((manager != null && manager.IsRewinding) || enemy == null || enemy.IsDead)
        {
            return;
        }

        var playerBody = collision.gameObject.GetComponent<Rigidbody2D>();
        var playerCollider = collision.gameObject.GetComponent<Collider2D>();

        if (playerBody == null || playerCollider == null || enemyCollider == null)
        {
            return;
        }

        var playerBottom = playerCollider.bounds.min.y;
        if (playerBody.linearVelocity.y > 0.05f || playerBottom < enemyCollider.bounds.center.y)
        {
            return;
        }

        foreach (var contact in collision.contacts)
        {
            if (contact.point.y <= playerBottom + 0.2f)
            {
                enemy.Die();
                var velocity = playerBody.linearVelocity;
                velocity.y = stompBounceVelocity;
                playerBody.linearVelocity = velocity;
                return;
            }
        }
    }
}
