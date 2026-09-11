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
        public float GravityScale;
        public bool Simulated;
        public bool Active;
    }

    private sealed class SnapshotCodec : IRewindStateCodec<Snapshot>
    {
        private const int PositionMask = 1;
        private const int RotationMask = 2;
        private const int LinearVelocityMask = 4;
        private const int AngularVelocityMask = 8;
        private const int SimulatedMask = 16;
        private const int ActiveMask = 32;
        private const int GravityScaleMask = 64;

        public string CodecId => "rigidbody-2d/v2";
        public int Version => 2;
        public int KeyframeInterval => 120;

        public bool StatesEqual(in Snapshot before, in Snapshot after)
        {
            return before.Position == after.Position && before.Rotation == after.Rotation &&
                before.LinearVelocity == after.LinearVelocity && before.AngularVelocity == after.AngularVelocity &&
                before.GravityScale == after.GravityScale && before.Simulated == after.Simulated && before.Active == after.Active;
        }

        public void WriteKeyframe(in Snapshot before, in Snapshot after, RewindStateWriter writer)
        {
            WriteSnapshot(in before, writer);
            WriteSnapshot(in after, writer);
        }

        public void WriteDifference(in Snapshot before, in Snapshot after, RewindStateWriter writer)
        {
            var mask = 0;
            if (before.Position != after.Position) mask |= PositionMask;
            if (before.Rotation != after.Rotation) mask |= RotationMask;
            if (before.LinearVelocity != after.LinearVelocity) mask |= LinearVelocityMask;
            if (before.AngularVelocity != after.AngularVelocity) mask |= AngularVelocityMask;
            if (before.GravityScale != after.GravityScale) mask |= GravityScaleMask;
            if (before.Simulated != after.Simulated) mask |= SimulatedMask;
            if (before.Active != after.Active) mask |= ActiveMask;
            writer.WriteByte((byte)mask);
            if ((mask & PositionMask) != 0) WritePair(before.Position, after.Position, writer);
            if ((mask & RotationMask) != 0) WritePair(before.Rotation, after.Rotation, writer);
            if ((mask & LinearVelocityMask) != 0) WritePair(before.LinearVelocity, after.LinearVelocity, writer);
            if ((mask & AngularVelocityMask) != 0) WritePair(before.AngularVelocity, after.AngularVelocity, writer);
            if ((mask & GravityScaleMask) != 0) WritePair(before.GravityScale, after.GravityScale, writer);
            if ((mask & SimulatedMask) != 0) WritePair(before.Simulated, after.Simulated, writer);
            if ((mask & ActiveMask) != 0) WritePair(before.Active, after.Active, writer);
        }

        public void ApplyKeyframe(ref Snapshot state, ref RewindStateReader reader, bool forward)
        {
            var before = ReadSnapshot(ref reader);
            var after = ReadSnapshot(ref reader);
            state = forward ? after : before;
        }

        public void ApplyDifference(ref Snapshot state, ref RewindStateReader reader, bool forward)
        {
            var mask = reader.ReadByte();
            if ((mask & PositionMask) != 0) state.Position = ReadPairVector3(ref reader, forward);
            if ((mask & RotationMask) != 0) state.Rotation = ReadPairQuaternion(ref reader, forward);
            if ((mask & LinearVelocityMask) != 0) state.LinearVelocity = ReadPairVector2(ref reader, forward);
            if ((mask & AngularVelocityMask) != 0) state.AngularVelocity = ReadPairSingle(ref reader, forward);
            if ((mask & GravityScaleMask) != 0) state.GravityScale = ReadPairSingle(ref reader, forward);
            if ((mask & SimulatedMask) != 0) state.Simulated = ReadPairBool(ref reader, forward);
            if ((mask & ActiveMask) != 0) state.Active = ReadPairBool(ref reader, forward);
        }

        private static void WriteSnapshot(in Snapshot value, RewindStateWriter writer)
        {
            writer.WriteVector3(value.Position); writer.WriteQuaternion(value.Rotation); writer.WriteVector2(value.LinearVelocity);
            writer.WriteSingle(value.AngularVelocity); writer.WriteSingle(value.GravityScale); writer.WriteBool(value.Simulated); writer.WriteBool(value.Active);
        }

        private static Snapshot ReadSnapshot(ref RewindStateReader reader) => new()
        {
            Position = reader.ReadVector3(), Rotation = reader.ReadQuaternion(), LinearVelocity = reader.ReadVector2(),
            AngularVelocity = reader.ReadSingle(), GravityScale = reader.ReadSingle(), Simulated = reader.ReadBool(), Active = reader.ReadBool()
        };

        private static void WritePair(Vector3 before, Vector3 after, RewindStateWriter writer) { writer.WriteVector3(before); writer.WriteVector3(after); }
        private static void WritePair(Quaternion before, Quaternion after, RewindStateWriter writer) { writer.WriteQuaternion(before); writer.WriteQuaternion(after); }
        private static void WritePair(Vector2 before, Vector2 after, RewindStateWriter writer) { writer.WriteVector2(before); writer.WriteVector2(after); }
        private static void WritePair(float before, float after, RewindStateWriter writer) { writer.WriteSingle(before); writer.WriteSingle(after); }
        private static void WritePair(bool before, bool after, RewindStateWriter writer) { writer.WriteBool(before); writer.WriteBool(after); }
        private static Vector3 ReadPairVector3(ref RewindStateReader reader, bool forward) { var before = reader.ReadVector3(); var after = reader.ReadVector3(); return forward ? after : before; }
        private static Quaternion ReadPairQuaternion(ref RewindStateReader reader, bool forward) { var before = reader.ReadQuaternion(); var after = reader.ReadQuaternion(); return forward ? after : before; }
        private static Vector2 ReadPairVector2(ref RewindStateReader reader, bool forward) { var before = reader.ReadVector2(); var after = reader.ReadVector2(); return forward ? after : before; }
        private static float ReadPairSingle(ref RewindStateReader reader, bool forward) { var before = reader.ReadSingle(); var after = reader.ReadSingle(); return forward ? after : before; }
        private static bool ReadPairBool(ref RewindStateReader reader, bool forward) { var before = reader.ReadBool(); var after = reader.ReadBool(); return forward ? after : before; }
    }

    private Rigidbody2D body;
    private RewindStateTimeline<Snapshot> history;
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
            GravityScale = body.gravityScale,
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
        body.gravityScale = snapshot.GravityScale;
        rewindEndSimulatedState = snapshot.Simulated;
        body.simulated = false;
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

    private bool IsPatrolEnemyControlled()
    {
        if (enemyPatrol == null)
        {
            enemyPatrol = GetComponent<EnemyPatrol>();
        }

        return enemyPatrol != null;
    }
}
