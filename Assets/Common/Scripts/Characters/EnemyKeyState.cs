using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(EnemyPatrol))]
public sealed class EnemyKeyState : MonoBehaviour, IRewindable
{
    private struct Snapshot
    {
        public long HeldRewindableKeyObjectId;
    }

    private sealed class SnapshotCodec : IRewindStateCodec<Snapshot>
    {
        public string CodecId => "enemy-key-state/v1";
        public int Version => 1;
        public int KeyframeInterval => 600;

        public bool StatesEqual(in Snapshot before, in Snapshot after) =>
            before.HeldRewindableKeyObjectId == after.HeldRewindableKeyObjectId;

        public void WriteKeyframe(in Snapshot before, in Snapshot after, RewindStateWriter writer)
        {
            writer.WriteInt64(before.HeldRewindableKeyObjectId);
            writer.WriteInt64(after.HeldRewindableKeyObjectId);
        }

        public void WriteDifference(in Snapshot before, in Snapshot after, RewindStateWriter writer)
        {
            writer.WriteInt64(before.HeldRewindableKeyObjectId);
            writer.WriteInt64(after.HeldRewindableKeyObjectId);
        }

        public void ApplyKeyframe(ref Snapshot state, ref RewindStateReader reader, bool forward) =>
            state.HeldRewindableKeyObjectId = ReadPair(ref reader, forward);

        public void ApplyDifference(ref Snapshot state, ref RewindStateReader reader, bool forward) =>
            state.HeldRewindableKeyObjectId = ReadPair(ref reader, forward);

        private static long ReadPair(ref RewindStateReader reader, bool forward)
        {
            var before = reader.ReadInt64();
            var after = reader.ReadInt64();
            return forward ? after : before;
        }
    }

    [SerializeField] private EnemyHeldKeyVisual heldKeyVisual;

    private RewindStateTimeline<Snapshot> history;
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
        if (history == null)
        {
            return;
        }

        history.Capture(CreateSnapshot());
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

    public void OnRewindStart()
    {
        history?.BeginRestore(TimeRewindManager.Instance != null ? TimeRewindManager.Instance.CurrentTimelineFrameId : -1);
    }

    public void OnRewindEnd()
    {
    }

    private void ApplySnapshot(in Snapshot snapshot)
    {
        heldRewindableKey = heldIgnoreTimeRewindKey != null ? null : ResolveRewindableKey(snapshot.HeldRewindableKeyObjectId);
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

    private Snapshot CreateSnapshot()
    {
        var manager = TimeRewindManager.Instance;
        var objectId = 0L;
        if (heldRewindableKey != null && manager != null)
        {
            manager.HistoryStore.TryGetObjectId(heldRewindableKey, out objectId);
        }

        return new Snapshot { HeldRewindableKeyObjectId = objectId };
    }

    private static KeyPickup ResolveRewindableKey(long objectId)
    {
        var manager = TimeRewindManager.Instance;
        return manager != null && objectId != 0 && manager.HistoryStore.TryGetRewindable(objectId, out var rewindable)
            ? rewindable as KeyPickup
            : null;
    }
}
