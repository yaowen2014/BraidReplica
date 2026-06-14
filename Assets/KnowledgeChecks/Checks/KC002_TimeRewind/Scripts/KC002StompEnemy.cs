using UnityEngine;
using UnityEngine.Serialization;

[RequireComponent(typeof(Collider2D))]
public sealed class KC002StompEnemy : MonoBehaviour
{
    [FormerlySerializedAs("stompBounceVelocity")]
    [SerializeField] private float minimumStompVerticalSpeed = 7f;
    [SerializeField, Min(0f)] private float stompBounceSpeedThreshold = 8f;
    [SerializeField, Min(0f)] private float highSpeedStompVerticalSpeed = 9.5f;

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

        foreach (var contact in collision.contacts)
        {
            if (contact.point.y <= playerBottom + 0.2f)
            {
                enemy.Die();
                var velocity = playerBody.linearVelocity;
                var stompSpeedMagnitude = playerController != null
                    ? playerController.MaxFallSpeedSinceUngrounded
                    : Mathf.Abs(velocity.y);
                velocity.y = stompSpeedMagnitude >= stompBounceSpeedThreshold
                    ? highSpeedStompVerticalSpeed
                    : minimumStompVerticalSpeed;
                playerBody.linearVelocity = velocity;
                playerController?.ClearAirborneFallSpeedCache();
                return;
            }
        }
    }
}
