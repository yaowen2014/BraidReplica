using UnityEngine;

[DefaultExecutionOrder(1000)]
[RequireComponent(typeof(EnemyPatrol), typeof(Rigidbody2D))]
public sealed class KC046AirborneWallBounceObserver : MonoBehaviour
{
    [SerializeField, Range(0f, 1f)] private float expectedSpeedRetention = 0.7f;
    [SerializeField, Min(0f)] private float expectedMinimumHorizontalSpeed = 1.5f;

    private EnemyPatrol enemy;
    private Rigidbody2D body;
    private Vector2 velocityBeforeSimulation;
    private bool hasAirborneVelocityBeforeSimulation;

    public bool HasObservedAirborneWallBounce { get; private set; }
    public float ExpectedHorizontalSpeed { get; private set; }
    public float ObservedHorizontalSpeed { get; private set; }
    public float ExpectedVerticalSpeed { get; private set; }
    public float ObservedVerticalSpeed { get; private set; }
    public EnemyPatrol.HorizontalDirection ObservedFacingDirection { get; private set; }

    private void Awake()
    {
        enemy = GetComponent<EnemyPatrol>();
        body = GetComponent<Rigidbody2D>();
    }

    private void FixedUpdate()
    {
        if (enemy == null || body == null || enemy.IsDead || enemy.IsGroundedForAnimation)
        {
            hasAirborneVelocityBeforeSimulation = false;
            return;
        }

        velocityBeforeSimulation = body.linearVelocity;
        hasAirborneVelocityBeforeSimulation = velocityBeforeSimulation.sqrMagnitude > 0.0001f;
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        if (HasObservedAirborneWallBounce || !hasAirborneVelocityBeforeSimulation ||
            collision == null || !HasSideWallContact(collision))
        {
            return;
        }

        var wallNormal = GetSideWallNormal(collision);
        var reflectedVelocity = Vector2.Reflect(velocityBeforeSimulation, wallNormal).normalized *
            velocityBeforeSimulation.magnitude;
        var expectedVelocity = new Vector2(
            reflectedVelocity.x * expectedSpeedRetention,
            velocityBeforeSimulation.y);
        expectedVelocity = ApplyMinimumHorizontalSpeed(expectedVelocity, wallNormal);

        HasObservedAirborneWallBounce = true;
        ExpectedHorizontalSpeed = Mathf.Abs(expectedVelocity.x);
        ObservedHorizontalSpeed = Mathf.Abs(body.linearVelocity.x);
        ExpectedVerticalSpeed = expectedVelocity.y;
        ObservedVerticalSpeed = body.linearVelocity.y;
        ObservedFacingDirection = enemy.FacingDirection;
    }

    private Vector2 ApplyMinimumHorizontalSpeed(Vector2 velocity, Vector2 wallNormal)
    {
        if (Mathf.Abs(velocity.x) >= expectedMinimumHorizontalSpeed)
        {
            return velocity;
        }

        var direction = Mathf.Abs(velocity.x) > 0.0001f
            ? Mathf.Sign(velocity.x)
            : Mathf.Sign(wallNormal.x);
        velocity.x = direction * expectedMinimumHorizontalSpeed;
        return velocity;
    }

    private static bool HasSideWallContact(Collision2D collision)
    {
        for (var i = 0; i < collision.contactCount; i++)
        {
            var normal = collision.GetContact(i).normal;
            if (Mathf.Abs(normal.x) > 0.5f && Mathf.Abs(normal.x) > Mathf.Abs(normal.y))
            {
                return true;
            }
        }

        return false;
    }

    private static Vector2 GetSideWallNormal(Collision2D collision)
    {
        for (var i = 0; i < collision.contactCount; i++)
        {
            var normal = collision.GetContact(i).normal;
            if (Mathf.Abs(normal.x) > 0.5f && Mathf.Abs(normal.x) > Mathf.Abs(normal.y))
            {
                return normal;
            }
        }

        return Vector2.right;
    }
}
