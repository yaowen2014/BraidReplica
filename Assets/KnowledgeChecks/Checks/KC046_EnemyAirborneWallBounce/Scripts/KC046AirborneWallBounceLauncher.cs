using UnityEngine;

[RequireComponent(typeof(EnemyPatrol), typeof(Rigidbody2D))]
public sealed class KC046AirborneWallBounceLauncher : MonoBehaviour
{
    public enum InitialMotionMode
    {
        Launch = 0,
        SetVelocity = 1
    }

    [SerializeField] private InitialMotionMode initialMotionMode = InitialMotionMode.Launch;
    [SerializeField] private Vector2 direction = Vector2.right;
    [SerializeField, Min(0f)] private float speed = 7f;

    private void Start()
    {
        var enemy = GetComponent<EnemyPatrol>();
        var body = GetComponent<Rigidbody2D>();
        var motionDirection = direction.sqrMagnitude > 0.0001f
            ? direction.normalized
            : Vector2.right;

        if (initialMotionMode == InitialMotionMode.Launch)
        {
            enemy.Launch(motionDirection, speed);
            return;
        }

        enemy.SetFacingDirection(motionDirection);
        body.linearVelocity = motionDirection * speed;
        body.angularVelocity = 0f;
        body.WakeUp();
    }
}
