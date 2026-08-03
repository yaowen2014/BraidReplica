using UnityEngine;

[RequireComponent(typeof(Rigidbody2D))]
public sealed class RewindableRigidbody2D : MonoBehaviour, IRewindable
{
    private struct Snapshot
    {
        public Vector3 Position;
        public Quaternion Rotation;
        public Vector2 LinearVelocity;
        public float AngularVelocity;
        public bool Simulated;
        public bool Active;
    }

    private Rigidbody2D body;
    private RewindBuffer<Snapshot> buffer;
    private bool rewindEndSimulatedState;
    private EnemyPatrol enemyPatrol;

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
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

    public void CaptureSnapshot()
    {
        EnsureBuffer();
        if (buffer == null)
        {
            return;
        }

        buffer.Push(CreateSnapshot());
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
        if (IsPatrolEnemyControlled())
        {
            return;
        }

        body.linearVelocity = Vector2.zero;
        body.angularVelocity = 0f;
        body.simulated = false;
    }

    public void OnRewindEnd()
    {
        if (IsPatrolEnemyControlled() || !gameObject.activeInHierarchy)
        {
            return;
        }

        var manager = TimeRewindManager.Instance;
        body.simulated = rewindEndSimulatedState &&
            (manager == null || manager.ShouldAdvanceWorldSimulation(this));
    }

    private Snapshot CreateSnapshot()
    {
        return new Snapshot
        {
            Position = transform.position,
            Rotation = transform.rotation,
            LinearVelocity = body.linearVelocity,
            AngularVelocity = body.angularVelocity,
            Simulated = body.simulated,
            Active = gameObject.activeSelf
        };
    }

    private void ApplySnapshot(in Snapshot snapshot)
    {
        if (gameObject.activeSelf != snapshot.Active)
        {
            gameObject.SetActive(snapshot.Active);
        }

        transform.SetPositionAndRotation(snapshot.Position, snapshot.Rotation);
        body.linearVelocity = snapshot.LinearVelocity;
        body.angularVelocity = snapshot.AngularVelocity;
        rewindEndSimulatedState = snapshot.Simulated;
        body.simulated = false;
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

    private bool IsPatrolEnemyControlled()
    {
        if (enemyPatrol == null)
        {
            enemyPatrol = GetComponent<EnemyPatrol>();
        }

        return enemyPatrol != null;
    }
}
