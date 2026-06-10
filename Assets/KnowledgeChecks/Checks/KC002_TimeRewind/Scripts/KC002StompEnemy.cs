using UnityEngine;
using UnityEngine.Serialization;

[RequireComponent(typeof(Collider2D))]
public sealed class KC002StompEnemy : MonoBehaviour
{
    [FormerlySerializedAs("stompBounceVelocity")]
    [SerializeField] private float minimumStompVerticalSpeed = 7f;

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
        var playerController = collision.gameObject.GetComponent<PlayerController>();

        if (playerBody == null || playerCollider == null || enemyCollider == null)
        {
            return;
        }

        var playerBottom = playerCollider.bounds.min.y;
        if (playerController != null)
        {
            if (!playerController.IsAirborne)
            {
                return;
            }
        }
        else if (playerBody.linearVelocity.y > 0.05f)
        {
            return;
        }

        if (playerBottom < enemyCollider.bounds.center.y)
        {
            return;
        }

        var fallSpeed = playerController != null
            ? playerController.MaxFallSpeedSinceUngrounded
            : Mathf.Max(0f, -playerBody.linearVelocity.y);

        foreach (var contact in collision.contacts)
        {
            if (contact.point.y <= playerBottom + 0.2f)
            {
                enemy.Die();
                var velocity = playerBody.linearVelocity;
                velocity.y = Mathf.Max(minimumStompVerticalSpeed, fallSpeed);
                playerBody.linearVelocity = velocity;
                playerController?.ClearAirborneFallSpeedCache();
                return;
            }
        }
    }
}
