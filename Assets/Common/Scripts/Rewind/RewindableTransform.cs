using UnityEngine;

public sealed class RewindableTransform : MonoBehaviour, IRewindable
{
    private struct Snapshot
    {
        public Vector3 Position;
        public Quaternion Rotation;
        public Vector3 Scale;
        public bool Active;
    }

    private RewindBuffer<Snapshot> buffer;

    private void Awake()
    {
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
        buffer.Push(new Snapshot
        {
            Position = transform.position,
            Rotation = transform.rotation,
            Scale = transform.localScale,
            Active = gameObject.activeSelf
        });
    }

    public void StepBackward()
    {
        if (!buffer.TryPop(out var snapshot))
        {
            return;
        }

        if (gameObject.activeSelf != snapshot.Active)
        {
            gameObject.SetActive(snapshot.Active);
        }

        transform.SetPositionAndRotation(snapshot.Position, snapshot.Rotation);
        transform.localScale = snapshot.Scale;
    }

    public void OnRewindStart()
    {
    }

    public void OnRewindEnd()
    {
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
