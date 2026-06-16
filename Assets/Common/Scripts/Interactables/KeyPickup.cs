using UnityEngine;

[RequireComponent(typeof(Collider2D), typeof(SpriteRenderer))]
public sealed class KeyPickup : MonoBehaviour, IRewindable
{
    private struct Snapshot
    {
        public bool IsCollected;
        public bool ColliderEnabled;
        public bool SpriteVisible;
    }

    private RewindBuffer<Snapshot> buffer;
    private Collider2D triggerCollider;
    private SpriteRenderer spriteRenderer;

    public bool IsCollected { get; private set; }

    private void Awake()
    {
        triggerCollider = GetComponent<Collider2D>();
        spriteRenderer = GetComponent<SpriteRenderer>();

        if (triggerCollider != null)
        {
            triggerCollider.isTrigger = true;
        }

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
            SpriteVisible = spriteRenderer != null && spriteRenderer.enabled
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

    private void ApplySnapshot(in Snapshot snapshot)
    {
        IsCollected = snapshot.IsCollected;

        if (triggerCollider != null)
        {
            triggerCollider.enabled = snapshot.ColliderEnabled;
        }

        if (spriteRenderer != null)
        {
            spriteRenderer.enabled = snapshot.SpriteVisible;
        }
    }

    public void OnRewindStart()
    {
    }

    public void OnRewindEnd()
    {
    }

    private void TryCollect(Collider2D other)
    {
        var manager = TimeRewindManager.Instance;
        if ((manager != null && !manager.ShouldAdvanceWorldSimulation(this)) || IsCollected)
        {
            return;
        }

        var keyState = ResolvePlayerKeyState(other);
        var ignoreTimeRewind = GetComponent<IgnoreTimeRewind>() != null;
        if (keyState == null || !keyState.TryAcquireKey(ignoreTimeRewind))
        {
            return;
        }

        IsCollected = true;

        if (triggerCollider != null)
        {
            triggerCollider.enabled = false;
        }

        if (spriteRenderer != null)
        {
            spriteRenderer.enabled = false;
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
