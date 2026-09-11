using UnityEngine;

[RequireComponent(typeof(PlayerController))]
public sealed class PlayerKeyState : MonoBehaviour, IRewindable
{
    private struct Snapshot
    {
        public bool HasRewindableKey;
    }

    private sealed class SnapshotCodec : IRewindStateCodec<Snapshot>
    {
        public string CodecId => "player-key-state/v1";
        public int Version => 1;
        public int KeyframeInterval => 600;
        public bool StatesEqual(in Snapshot before, in Snapshot after) => before.HasRewindableKey == after.HasRewindableKey;
        public void WriteKeyframe(in Snapshot before, in Snapshot after, RewindStateWriter writer) { writer.WriteBool(before.HasRewindableKey); writer.WriteBool(after.HasRewindableKey); }
        public void WriteDifference(in Snapshot before, in Snapshot after, RewindStateWriter writer) { WriteKeyframe(in before, in after, writer); }
        public void ApplyKeyframe(ref Snapshot state, ref RewindStateReader reader, bool forward) { var before = reader.ReadBool(); var after = reader.ReadBool(); state.HasRewindableKey = forward ? after : before; }
        public void ApplyDifference(ref Snapshot state, ref RewindStateReader reader, bool forward) => ApplyKeyframe(ref state, ref reader, forward);
    }

    [SerializeField] private PlayerHeldKeyVisual heldKeyVisual;

    private RewindStateTimeline<Snapshot> history;
    private bool hasRewindableKey;
    private bool hasIgnoreTimeRewindKey;

    public bool HasKey => hasRewindableKey || hasIgnoreTimeRewindKey;

    private void Awake()
    {
        ResolveHeldKeyVisual();
        EnsureHistory();
        ApplyVisuals();
    }

    private void OnEnable()
    {
        ResolveHeldKeyVisual();

        var manager = TimeRewindManager.Instance;
        if (manager != null)
        {
            manager.Register(this);
            EnsureHistory();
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
        EnsureHistory();
        if (history == null)
        {
            return;
        }

        var snapshot = new Snapshot
        {
            HasRewindableKey = hasRewindableKey
        };
        history.Capture(snapshot);
    }

    public void StepBackward()
    {
        var snapshot = CreateSnapshot();
        if (history == null || !history.Restore(stepBackward: true, ref snapshot))
        {
            return;
        }

        ApplySnapshot(snapshot);
    }

    public void StepForward()
    {
        var snapshot = CreateSnapshot();
        if (history == null || !history.Restore(stepBackward: false, ref snapshot))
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
        history?.BeginRestore(TimeRewindManager.Instance != null ? TimeRewindManager.Instance.CurrentTimelineFrameId : -1);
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

    private Snapshot CreateSnapshot() => new() { HasRewindableKey = hasRewindableKey };

    private void EnsureHistory()
    {
        if (history != null)
        {
            return;
        }

        var manager = TimeRewindManager.Instance;
        if (manager != null)
        {
            history = new RewindStateTimeline<Snapshot>(this, manager.HistoryStore, new SnapshotCodec());
        }
    }
}
