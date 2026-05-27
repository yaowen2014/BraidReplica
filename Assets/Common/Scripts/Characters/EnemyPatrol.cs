using UnityEngine;

[RequireComponent(typeof(Collider2D), typeof(Rigidbody2D))]
public sealed class EnemyPatrol : MonoBehaviour, IRewindable
{
    private struct Snapshot
    {
        public Vector3 Position;
        public Quaternion Rotation;
        public Vector2 LinearVelocity;
        public float AngularVelocity;
        public bool IsDead;
        public bool Simulated;
        public bool ColliderEnabled;
        public bool SpriteVisible;
    }

    [SerializeField] private float moveSpeed = 2.5f;
    [SerializeField] private float leftBoundary = -9f;
    [SerializeField] private float rightResetX = 9f;

    private RewindBuffer<Snapshot> buffer;
    private Rigidbody2D body;
    private Collider2D bodyCollider;
    private SpriteRenderer spriteRenderer;
    private Vector3 spawnPosition;
    private bool rewindEndSimulatedState;

    public bool IsDead { get; private set; }

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        bodyCollider = GetComponent<Collider2D>();
        spriteRenderer = GetComponent<SpriteRenderer>();
        spawnPosition = transform.position;
        rewindEndSimulatedState = body.simulated;
        EnsureBuffer();
    }

    private void OnEnable()
    {
        var manager = TimeRewindManager.Instance;
        if (manager != null)
        {
            manager.Register(this);
            EnsureBuffer();
        }
    }

    private void OnDisable()
    {
        if (TimeRewindManager.Instance != null)
        {
            TimeRewindManager.Instance.Unregister(this);
        }
    }

    private void FixedUpdate()
    {
        var manager = TimeRewindManager.Instance;
        if ((manager != null && manager.IsRewindingFor(this)) || IsDead)
        {
            return;
        }

        if (transform.position.x < leftBoundary)
        {
            ResetToRightBoundary();
        }

        var velocity = body.linearVelocity;
        velocity.x = -moveSpeed;
        body.linearVelocity = velocity;
    }

    public void Die()
    {
        if (IsDead)
        {
            return;
        }

        IsDead = true;
        body.linearVelocity = Vector2.zero;
        body.angularVelocity = 0f;
        body.simulated = false;

        if (bodyCollider != null)
        {
            bodyCollider.enabled = false;
        }

        if (spriteRenderer != null)
        {
            spriteRenderer.enabled = false;
        }
    }

    public void CaptureSnapshot()
    {
        EnsureBuffer();
        if (buffer == null)
        {
            return;
        }

        buffer.Push(new Snapshot
        {
            Position = transform.position,
            Rotation = transform.rotation,
            LinearVelocity = body.linearVelocity,
            AngularVelocity = body.angularVelocity,
            IsDead = IsDead,
            Simulated = body.simulated,
            ColliderEnabled = bodyCollider != null && bodyCollider.enabled,
            SpriteVisible = spriteRenderer != null && spriteRenderer.enabled
        });
    }

    public void StepBackward()
    {
        if (buffer == null || !buffer.TryPop(out var snapshot))
        {
            return;
        }

        transform.position = snapshot.Position;
        transform.rotation = snapshot.Rotation;
        body.linearVelocity = snapshot.LinearVelocity;
        body.angularVelocity = snapshot.AngularVelocity;
        IsDead = snapshot.IsDead;
        rewindEndSimulatedState = snapshot.Simulated;
        body.simulated = false;

        if (bodyCollider != null)
        {
            bodyCollider.enabled = snapshot.ColliderEnabled;
        }

        if (spriteRenderer != null)
        {
            spriteRenderer.enabled = snapshot.SpriteVisible;
        }
    }

    public void OnRewindStart()
    {
        body.linearVelocity = Vector2.zero;
        body.angularVelocity = 0f;
        body.simulated = false;
    }

    public void OnRewindEnd()
    {
        body.simulated = rewindEndSimulatedState && !IsDead;
    }

    private void EnsureBuffer()
    {
        if (buffer != null)
        {
            return;
        }

        var manager = TimeRewindManager.Instance;
        if (manager != null)
        {
            buffer = new RewindBuffer<Snapshot>(manager.BufferCapacity);
        }
    }

    private void ResetToRightBoundary()
    {
        transform.position = new Vector3(rightResetX, spawnPosition.y, spawnPosition.z);
        body.linearVelocity = new Vector2(-moveSpeed, 0f);
        body.angularVelocity = 0f;
    }
}
