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

    private sealed class SnapshotCodec : IRewindStateCodec<Snapshot>
    { public string CodecId=>"rewindable-transform/v1"; public int Version=>1; public int KeyframeInterval=>300; public bool StatesEqual(in Snapshot a,in Snapshot b)=>a.Position==b.Position&&a.Rotation==b.Rotation&&a.Scale==b.Scale&&a.Active==b.Active; public void WriteKeyframe(in Snapshot a,in Snapshot b,RewindStateWriter w){W(in a,w);W(in b,w);} public void WriteDifference(in Snapshot a,in Snapshot b,RewindStateWriter w)=>WriteKeyframe(in a,in b,w); public void ApplyKeyframe(ref Snapshot s,ref RewindStateReader r,bool f){var a=R(ref r);var b=R(ref r);s=f?b:a;} public void ApplyDifference(ref Snapshot s,ref RewindStateReader r,bool f)=>ApplyKeyframe(ref s,ref r,f); private static void W(in Snapshot s,RewindStateWriter w){w.WriteVector3(s.Position);w.WriteQuaternion(s.Rotation);w.WriteVector3(s.Scale);w.WriteBool(s.Active);} private static Snapshot R(ref RewindStateReader r)=>new(){Position=r.ReadVector3(),Rotation=r.ReadQuaternion(),Scale=r.ReadVector3(),Active=r.ReadBool()}; }

    private RewindStateTimeline<Snapshot> history;

    private void Awake()
    {
        EnsureHistory();
    }

    private void OnEnable()
    {
        var manager = TimeRewindManager.Instance;
        if (manager != null)
        {
            manager.Register(this);
            EnsureHistory();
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
        EnsureHistory(); if (history == null)
        {
            return;
        }

        history.Capture(CreateSnapshot());
    }

    public void StepBackward()
    {
        var snapshot=CreateSnapshot(); if (history == null || !history.Restore(true,ref snapshot))
        {
            return;
        }

        ApplySnapshot(snapshot);
    }

    public void StepForward()
    {
        var snapshot=CreateSnapshot(); if (history == null || !history.Restore(false,ref snapshot))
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
        if (gameObject.activeSelf != snapshot.Active)
        {
            gameObject.SetActive(snapshot.Active);
        }

        transform.SetPositionAndRotation(snapshot.Position, snapshot.Rotation);
        transform.localScale = snapshot.Scale;
    }

    private Snapshot CreateSnapshot()=>new(){Position=transform.position,Rotation=transform.rotation,Scale=transform.localScale,Active=gameObject.activeSelf};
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
