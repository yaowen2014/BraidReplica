using UnityEngine;

[RequireComponent(typeof(PlayerController))]
public sealed class PlayerKeyState : MonoBehaviour, IRewindable
{
    private struct Snapshot
    {
        public bool HasRewindableKey;
    }

    [SerializeField] private PlayerHeldKeyVisual heldKeyVisual;

    private RewindBuffer<Snapshot> buffer;
    private bool hasRewindableKey;
    private bool hasIgnoreTimeRewindKey;

    public bool HasKey => hasRewindableKey || hasIgnoreTimeRewindKey;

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

    public bool TryAcquireKey(bool ignoreTimeRewind)
    {
        if (HasKey)
        {
            return false;
        }

        if (ignoreTimeRewind)
        {
            hasIgnoreTimeRewindKey = true;
            hasRewindableKey = false;
        }
        else
        {
            hasRewindableKey = true;
        }

        ApplyVisuals();
        return true;
    }

    public bool TryConsumeKey(out bool consumedIgnoreTimeRewind)
    {
        consumedIgnoreTimeRewind = false;

        if (hasIgnoreTimeRewindKey)
        {
            consumedIgnoreTimeRewind = true;
            hasIgnoreTimeRewindKey = false;
            hasRewindableKey = false;
            ApplyVisuals();
            return true;
        }

        if (!hasRewindableKey)
        {
            return false;
        }

        hasRewindableKey = false;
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

        var snapshot = new Snapshot
        {
            HasRewindableKey = hasRewindableKey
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
        hasRewindableKey = hasIgnoreTimeRewindKey ? false : snapshot.HasRewindableKey;
        ApplyVisuals();
    }

    public void OnRewindStart()
    {
    }

    public void OnRewindEnd()
    {
    }

    private void ResolveHeldKeyVisual()
    {
        if (heldKeyVisual == null)
        {
            heldKeyVisual = GetComponent<PlayerHeldKeyVisual>();
        }
    }

    private void ApplyVisuals()
    {
        ResolveHeldKeyVisual();
        if (heldKeyVisual == null)
        {
            return;
        }

        if (HasKey)
        {
            heldKeyVisual.SyncAppearanceFromSceneKey();
        }

        heldKeyVisual.SetVisible(HasKey);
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
