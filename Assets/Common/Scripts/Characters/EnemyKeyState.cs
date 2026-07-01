using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(EnemyPatrol))]
public sealed class EnemyKeyState : MonoBehaviour, IRewindable
{
    private struct Snapshot
    {
        public KeyPickup HeldRewindableKey;
    }

    [SerializeField] private EnemyHeldKeyVisual heldKeyVisual;

    private RewindBuffer<Snapshot> buffer;
    private KeyPickup heldRewindableKey;
    private KeyPickup heldIgnoreTimeRewindKey;

    public bool HasKey => HeldKey != null;
    public KeyPickup HeldKey => heldIgnoreTimeRewindKey != null ? heldIgnoreTimeRewindKey : heldRewindableKey;

    private void Awake()
    {
        ResolveHeldKeyVisual();
        EnsureBuffer();
        ApplyVisuals();
    }

    private void OnEnable()
    {
        ResolveHeldKeyVisual();

        var manager = TimeRewindManager.Instance;
        if (manager != null)
        {
            manager.Register(this);
            EnsureBuffer();
        }

        ApplyVisuals();
    }

    private void OnDisable()
    {
        if (TimeRewindManager.Instance != null)
        {
            TimeRewindManager.Instance.Unregister(this);
        }
    }

    public bool TryAcquireKey(KeyPickup keyPickup, bool ignoreTimeRewind)
    {
        if (keyPickup == null || HasKey)
        {
            return false;
        }

        if (ignoreTimeRewind)
        {
            heldIgnoreTimeRewindKey = keyPickup;
            heldRewindableKey = null;
        }
        else
        {
            heldRewindableKey = keyPickup;
        }

        ApplyVisuals();
        return true;
    }

    public bool DropHeldKey(Vector3 worldPosition)
    {
        var keyPickup = HeldKey;
        if (keyPickup == null)
        {
            return false;
        }

        heldIgnoreTimeRewindKey = null;
        heldRewindableKey = null;
        keyPickup.ReleaseToScene(worldPosition);
        ApplyVisuals();
        return true;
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
            HeldRewindableKey = heldRewindableKey
        });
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

    private void ApplySnapshot(in Snapshot snapshot)
    {
        heldRewindableKey = heldIgnoreTimeRewindKey != null ? null : snapshot.HeldRewindableKey;
        ApplyVisuals();
    }

    private void ResolveHeldKeyVisual()
    {
        if (heldKeyVisual == null)
        {
            heldKeyVisual = GetComponent<EnemyHeldKeyVisual>();
        }

        if (heldKeyVisual == null && Application.isPlaying)
        {
            heldKeyVisual = gameObject.AddComponent<EnemyHeldKeyVisual>();
        }
    }

    private void ApplyVisuals()
    {
        ResolveHeldKeyVisual();
        if (heldKeyVisual == null)
        {
            return;
        }

        var heldKey = HeldKey;
        if (heldKey != null)
        {
            heldKeyVisual.SyncAppearanceFromKey(heldKey);
        }

        heldKeyVisual.SetVisible(heldKey != null);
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
