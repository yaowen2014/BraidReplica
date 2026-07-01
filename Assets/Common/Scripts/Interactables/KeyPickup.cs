using UnityEngine;

[RequireComponent(typeof(Collider2D), typeof(SpriteRenderer))]
public sealed class KeyPickup : MonoBehaviour, IRewindable
{
    private struct Snapshot
    {
        public bool IsCollected;
        public bool ColliderEnabled;
        public bool SpriteVisible;
        public Vector3 Position;
        public Quaternion Rotation;
        public EnemyKeyState EnemyHolder;
    }

    [SerializeField, Min(0f)] private float dropGroundSearchDistance = 8f;
    [SerializeField, Min(0f)] private float dropGroundProbeHeight = 0.5f;
    [SerializeField, Min(0f)] private float dropGroundSurfacePadding = 0.02f;

    private RewindBuffer<Snapshot> buffer;
    private Collider2D triggerCollider;
    private SpriteRenderer spriteRenderer;
    private EnemyKeyState enemyHolder;

    public bool IsCollected { get; private set; }
    public EnemyKeyState EnemyHolder => enemyHolder;

    private void Awake()
    {
        ResolveReferences();
        EnsureBuffer();
    }

    private void OnEnable()
    {
        ResolveReferences();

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

    private void OnTriggerEnter2D(Collider2D other)
    {
        TryCollect(other);
    }

    private void OnTriggerStay2D(Collider2D other)
    {
        TryCollect(other);
    }

    public void CaptureSnapshot()
    {
        EnsureBuffer();
        if (buffer == null)
        {
            return;
        }

        var snapshot = new Snapshot
        {
            IsCollected = IsCollected,
            ColliderEnabled = triggerCollider != null && triggerCollider.enabled,
            SpriteVisible = spriteRenderer != null && spriteRenderer.enabled,
            Position = transform.position,
            Rotation = transform.rotation,
            EnemyHolder = enemyHolder
        };
        buffer.Push(in snapshot);
    }

    public void StepBackward()
    {
        if (buffer == null || !buffer.TryStepBackward(out var snapshot))
        {
            return;
        }

        ApplySnapshot(snapshot);
    }

    public void StepForward()
    {
        if (buffer == null || !buffer.TryStepForward(out var snapshot))
        {
            return;
        }

        ApplySnapshot(snapshot);
    }

    public void OnRewindStart()
    {
    }

    public void OnRewindEnd()
    {
    }

    public void ReleaseToScene(Vector3 preferredWorldPosition)
    {
        enemyHolder = null;
        IsCollected = false;
        transform.SetPositionAndRotation(ResolveDropPosition(preferredWorldPosition), Quaternion.identity);

        if (triggerCollider != null)
        {
            triggerCollider.enabled = true;
            triggerCollider.isTrigger = true;
        }

        if (spriteRenderer != null)
        {
            spriteRenderer.enabled = true;
        }
    }

    private void ApplySnapshot(in Snapshot snapshot)
    {
        IsCollected = snapshot.IsCollected;
        enemyHolder = snapshot.EnemyHolder;
        transform.SetPositionAndRotation(snapshot.Position, snapshot.Rotation);

        if (triggerCollider != null)
        {
            triggerCollider.enabled = snapshot.ColliderEnabled;
            triggerCollider.isTrigger = true;
        }

        if (spriteRenderer != null)
        {
            spriteRenderer.enabled = snapshot.SpriteVisible;
        }
    }

    private void TryCollect(Collider2D other)
    {
        var manager = TimeRewindManager.Instance;
        if ((manager != null && !manager.ShouldAdvanceWorldSimulation(this)) || IsCollected)
        {
            return;
        }

        var ignoreTimeRewind = GetComponent<IgnoreTimeRewind>() != null;

        var playerKeyState = ResolvePlayerKeyState(other);
        if (playerKeyState != null && playerKeyState.TryAcquireKey(ignoreTimeRewind))
        {
            CollectForPlayer();
            return;
        }

        var enemyKeyState = ResolveEnemyKeyState(other);
        if (enemyKeyState == null || !enemyKeyState.TryAcquireKey(this, ignoreTimeRewind))
        {
            return;
        }

        CollectForEnemy(enemyKeyState);
    }

    private void CollectForPlayer()
    {
        IsCollected = true;
        enemyHolder = null;

        if (triggerCollider != null)
        {
            triggerCollider.enabled = false;
        }

        if (spriteRenderer != null)
        {
            spriteRenderer.enabled = false;
        }
    }

    private void CollectForEnemy(EnemyKeyState keyState)
    {
        IsCollected = true;
        enemyHolder = keyState;

        if (triggerCollider != null)
        {
            triggerCollider.enabled = false;
        }

        if (spriteRenderer != null)
        {
            spriteRenderer.enabled = false;
        }
    }

    private Vector3 ResolveDropPosition(Vector3 preferredWorldPosition)
    {
        ResolveReferences();

        var resolvedPosition = preferredWorldPosition;
        resolvedPosition.z = transform.position.z;

        var origin = preferredWorldPosition + Vector3.up * dropGroundProbeHeight;
        var hit = Physics2D.Raycast(origin, Vector2.down, dropGroundSearchDistance + dropGroundProbeHeight);
        if (hit.collider == null || hit.collider == triggerCollider || hit.collider.isTrigger)
        {
            return resolvedPosition;
        }

        var halfHeight = 0f;
        if (triggerCollider != null)
        {
            halfHeight = Mathf.Max(halfHeight, triggerCollider.bounds.extents.y);
        }

        if (spriteRenderer != null)
        {
            halfHeight = Mathf.Max(halfHeight, spriteRenderer.bounds.extents.y);
        }

        resolvedPosition.y = hit.point.y + halfHeight + dropGroundSurfacePadding;
        return resolvedPosition;
    }

    private void ResolveReferences()
    {
        if (triggerCollider == null)
        {
            triggerCollider = GetComponent<Collider2D>();
        }

        if (spriteRenderer == null)
        {
            spriteRenderer = GetComponent<SpriteRenderer>();
        }

        if (triggerCollider != null)
        {
            triggerCollider.isTrigger = true;
        }
    }

    private static PlayerKeyState ResolvePlayerKeyState(Collider2D other)
    {
        if (other == null)
        {
            return null;
        }

        var keyState = other.GetComponent<PlayerKeyState>();
        if (keyState != null)
        {
            return keyState;
        }

        var attachedBody = other.attachedRigidbody;
        if (attachedBody != null)
        {
            keyState = attachedBody.GetComponent<PlayerKeyState>();
            if (keyState != null)
            {
                return keyState;
            }
        }

        return other.GetComponentInParent<PlayerKeyState>();
    }

    private static EnemyKeyState ResolveEnemyKeyState(Collider2D other)
    {
        if (other == null)
        {
            return null;
        }

        var keyState = other.GetComponent<EnemyKeyState>();
        if (keyState != null)
        {
            return keyState;
        }

        var attachedBody = other.attachedRigidbody;
        if (attachedBody != null)
        {
            keyState = attachedBody.GetComponent<EnemyKeyState>();
            if (keyState != null)
            {
                return keyState;
            }
        }

        keyState = other.GetComponentInParent<EnemyKeyState>();
        if (keyState != null)
        {
            return keyState;
        }

        var enemyPatrol = other.GetComponent<EnemyPatrol>();
        if (enemyPatrol == null && attachedBody != null)
        {
            enemyPatrol = attachedBody.GetComponent<EnemyPatrol>();
        }

        if (enemyPatrol == null)
        {
            enemyPatrol = other.GetComponentInParent<EnemyPatrol>();
        }

        return enemyPatrol != null && Application.isPlaying
            ? enemyPatrol.gameObject.AddComponent<EnemyKeyState>()
            : null;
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
}
