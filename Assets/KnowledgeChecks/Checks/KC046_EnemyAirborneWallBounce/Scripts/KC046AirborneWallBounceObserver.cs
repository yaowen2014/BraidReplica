using UnityEngine;

[DefaultExecutionOrder(1000)]
[RequireComponent(typeof(EnemyPatrol), typeof(Rigidbody2D))]
public sealed class KC046AirborneWallBounceObserver : MonoBehaviour
{
    [SerializeField, Range(0f, 1f)] private float expectedSpeedRetention = 0.7f;
    [SerializeField, Min(0f)] private float expectedMinimumHorizontalSpeed = 1.5f;
    [SerializeField, Range(0f, 1f)] private float expectedGroundBounceSpeedRetention = 0.5f;
    [SerializeField, Min(0f)] private float expectedMinimumGroundBounceVerticalSpeed = 0.5f;

    private EnemyPatrol enemy;
    private Rigidbody2D body;
    private Vector2 velocityBeforeSimulation;
    private bool hasAirborneVelocityBeforeSimulation;
    private float downwardVelocityBeforeGroundContact;
    private bool hasDownwardVelocityBeforeGroundContact;

    public bool HasObservedAirborneWallBounce { get; private set; }
    public float ExpectedHorizontalSpeed { get; private set; }
    public float ObservedHorizontalSpeed { get; private set; }
    public float ExpectedVerticalSpeed { get; private set; }
    public float ObservedVerticalSpeed { get; private set; }
    public EnemyPatrol.HorizontalDirection ObservedFacingDirection { get; private set; }
    public int ObservedGroundBounceCount { get; private set; }
    public bool HasObservedGroundBounceStop { get; private set; }
    public float LastExpectedGroundBounceVerticalSpeed { get; private set; }
    public float LastObservedGroundBounceVerticalSpeed { get; private set; }

    private void Awake()
    {
        enemy = GetComponent<EnemyPatrol>();
        body = GetComponent<Rigidbody2D>();
    }

    private void FixedUpdate()
    {
        if (enemy == null || body == null || enemy.IsDead)
        {
            hasAirborneVelocityBeforeSimulation = false;
            hasDownwardVelocityBeforeGroundContact = false;
            return;
        }

        var velocity = body.linearVelocity;
        if (velocity.y < -0.0001f)
        {
            downwardVelocityBeforeGroundContact = velocity.y;
            hasDownwardVelocityBeforeGroundContact = true;
        }
        else if (!enemy.IsGroundedForAnimation)
        {
            hasDownwardVelocityBeforeGroundContact = false;
        }

        if (enemy.IsGroundedForAnimation)
        {
            hasAirborneVelocityBeforeSimulation = false;
            return;
        }

        velocityBeforeSimulation = velocity;
        hasAirborneVelocityBeforeSimulation = velocityBeforeSimulation.sqrMagnitude > 0.0001f;
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        if (collision == null)
        {
            return;
        }

        if (hasAirborneVelocityBeforeSimulation &&
            !HasObservedAirborneWallBounce &&
            HasSideWallContact(collision))
        {
            ObserveWallBounce(collision);
        }

        if (hasDownwardVelocityBeforeGroundContact && HasGroundContact(collision))
        {
            ObserveGroundBounce(collision);
        }
    }

    private void ObserveWallBounce(Collision2D collision)
    {
        var wallNormal = GetSideWallNormal(collision);
        var reflectedVelocity = Vector2.Reflect(velocityBeforeSimulation, wallNormal);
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

    private void ObserveGroundBounce(Collision2D collision)
    {
        var expectedBounceSpeed = -downwardVelocityBeforeGroundContact * expectedGroundBounceSpeedRetention;
        hasDownwardVelocityBeforeGroundContact = false;
        if (expectedBounceSpeed < expectedMinimumGroundBounceVerticalSpeed)
        {
            HasObservedGroundBounceStop = true;
            LastExpectedGroundBounceVerticalSpeed = 0f;
            LastObservedGroundBounceVerticalSpeed = body.linearVelocity.y;
            return;
        }

        ObservedGroundBounceCount++;
        LastExpectedGroundBounceVerticalSpeed = expectedBounceSpeed;
        LastObservedGroundBounceVerticalSpeed = body.linearVelocity.y;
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

    private static bool HasGroundContact(Collision2D collision)
    {
        for (var i = 0; i < collision.contactCount; i++)
        {
            var normal = collision.GetContact(i).normal;
            if (normal.y > 0.5f && Mathf.Abs(normal.y) > Mathf.Abs(normal.x))
            {
                return true;
            }
        }

        return false;
    }
}
