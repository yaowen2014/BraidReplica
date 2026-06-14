using UnityEngine;

[RequireComponent(typeof(Collider2D), typeof(SpriteRenderer))]
public sealed class KeyDoor : MonoBehaviour, IRewindable
{
    private struct Snapshot
    {
        public bool IsOpen;
        public bool ColliderEnabled;
        public bool SpriteVisible;
    }

    private RewindBuffer<Snapshot> buffer;
    private Collider2D doorCollider;
    private SpriteRenderer spriteRenderer;

    public bool IsOpen { get; private set; }

    private void Awake()
    {
        doorCollider = GetComponent<Collider2D>();
        spriteRenderer = GetComponent<SpriteRenderer>();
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

    private void OnCollisionEnter2D(Collision2D collision)
    {
        TryOpen(collision.gameObject, collision.rigidbody);
    }

    private void OnCollisionStay2D(Collision2D collision)
    {
        TryOpen(collision.gameObject, collision.rigidbody);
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
            IsOpen = IsOpen,
            ColliderEnabled = doorCollider != null && doorCollider.enabled,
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
        IsOpen = snapshot.IsOpen;

        if (doorCollider != null)
        {
            doorCollider.enabled = snapshot.ColliderEnabled;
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

    private void TryOpen(GameObject other, Rigidbody2D otherBody)
    {
        var manager = TimeRewindManager.Instance;
        if ((manager != null && !manager.ShouldAdvanceWorldSimulation(this)) || IsOpen)
        {
            return;
        }

        var keyState = ResolvePlayerKeyState(other, otherBody);
        if (keyState == null || !keyState.ConsumeKey())
        {
            return;
        }

        IsOpen = true;

        if (doorCollider != null)
        {
            doorCollider.enabled = false;
        }

        if (spriteRenderer != null)
        {
            spriteRenderer.enabled = false;
        }
    }

    private static PlayerKeyState ResolvePlayerKeyState(GameObject other, Rigidbody2D otherBody)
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

        if (otherBody != null)
        {
            keyState = otherBody.GetComponent<PlayerKeyState>();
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
