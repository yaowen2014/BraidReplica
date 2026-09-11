using NUnit.Framework;

public sealed class RewindHistoryStoreTests
{
    [Test]
    public void StatePayloadsArePagedAndTheLatestPayloadCanBeRestored()
    {
        var store = new RewindHistoryStore();
        var rewindable = new StubRewindable();
        var objectId = store.Register(rewindable, 1);
        store.SetCodec(rewindable, "test.codec", 2);

        Assert.That(store.WriteState(rewindable, 1, RewindHistoryStore.StateRecordKind.Keyframe, new byte[] { 1, 2 }), Is.True);
        Assert.That(store.WriteState(rewindable, 3, RewindHistoryStore.StateRecordKind.Difference, new byte[] { 3, 4, 5 }), Is.True);

        Assert.That(store.TryGetLatestStateInfo(objectId, 2, out var firstInfo), Is.True);
        Assert.That(firstInfo.Kind, Is.EqualTo(RewindHistoryStore.StateRecordKind.Keyframe));
        Assert.That(store.TryCopyLatestPayload(objectId, 3, out var latestInfo, out var payload), Is.True);
        Assert.That(latestInfo.CodecVersion, Is.EqualTo(2));
        Assert.That(payload, Is.EqualTo(new byte[] { 3, 4, 5 }));

        var stats = store.CurrentStatistics;
        Assert.That(stats.PayloadPageCount, Is.EqualTo(1));
        Assert.That(stats.RetainedPayloadBytes, Is.EqualTo(5));
    }

    [Test]
    public void PruningAndFutureBranchDiscardReleaseStateRecords()
    {
        var store = new RewindHistoryStore();
        var rewindable = new StubRewindable();
        var objectId = store.Register(rewindable, 1);
        store.WriteState(objectId, 1, RewindHistoryStore.StateRecordKind.Keyframe, new byte[] { 1 });
        store.WriteState(objectId, 2, RewindHistoryStore.StateRecordKind.Difference, new byte[] { 2 });
        store.WriteState(objectId, 3, RewindHistoryStore.StateRecordKind.Difference, new byte[] { 3 });

        store.DiscardAfter(2);
        Assert.That(store.StateRecordCount, Is.EqualTo(2));
        Assert.That(store.TryCopyLatestPayload(objectId, 3, out _, out var branchPayload), Is.True);
        Assert.That(branchPayload, Is.EqualTo(new byte[] { 2 }));

        store.PruneBefore(2);
        Assert.That(store.StateRecordCount, Is.EqualTo(1));
        Assert.That(store.CurrentStatistics.RetainedPayloadBytes, Is.EqualTo(1));
        Assert.That(store.CurrentStatistics.PrunedStateRecordCount, Is.EqualTo(1));
        Assert.That(store.CurrentStatistics.DiscardedStateRecordCount, Is.EqualTo(1));
    }

    [Test]
    public void UnregisteredParticipantMetadataLeavesWithItsHistoryWindow()
    {
        var store = new RewindHistoryStore();
        var rewindable = new StubRewindable();
        var objectId = store.Register(rewindable, 1);
        store.Unregister(rewindable, 2);

        store.PruneBefore(3);

        Assert.That(store.TryGetParticipantInfo(objectId, out _), Is.False);
        Assert.That(store.CurrentStatistics.RetainedParticipantCount, Is.EqualTo(0));
    }

    [Test]
    public void StateTimelineWritesKeyframesBidirectionalDifferencesAndMergedContinuousRuns()
    {
        var store = new RewindHistoryStore();
        var rewindable = new StubRewindable();
        store.Register(rewindable, 1);
        var timeline = new RewindStateTimeline<int>(rewindable, store, new IntCodec());

        RewindTimelineFrameContext.BeginCapture(1);
        timeline.Capture(1);
        RewindTimelineFrameContext.BeginCapture(2);
        timeline.Capture(1);
        RewindTimelineFrameContext.BeginCapture(3);
        timeline.Capture(4);

        Assert.That(store.TryGetObjectId(rewindable, out var objectId), Is.True);
        Assert.That(store.TryGetStatePayloadAt(objectId, 1, out var keyframe, out _), Is.True);
        Assert.That(store.TryGetStatePayloadAt(objectId, 2, out var continuous, out _), Is.True);
        Assert.That(store.TryGetStatePayloadAt(objectId, 3, out var difference, out _), Is.True);
        Assert.That(keyframe.Kind, Is.EqualTo(RewindHistoryStore.StateRecordKind.Keyframe));
        Assert.That(continuous.Kind, Is.EqualTo(RewindHistoryStore.StateRecordKind.Continuous));
        Assert.That(difference.Kind, Is.EqualTo(RewindHistoryStore.StateRecordKind.Difference));

        var state = 4;
        timeline.BeginRestore(3);
        RewindTimelineFrameContext.BeginRestore(2);
        Assert.That(timeline.Restore(stepBackward: true, ref state), Is.True);
        Assert.That(state, Is.EqualTo(1));
        RewindTimelineFrameContext.BeginRestore(3);
        Assert.That(timeline.Restore(stepBackward: false, ref state), Is.True);
        Assert.That(state, Is.EqualTo(4));
    }

    [Test]
    public void DifferenceRestoreKeepsUnchangedFieldsFromTheHistoricalBaseline()
    {
        var store = new RewindHistoryStore();
        var rewindable = new StubRewindable();
        store.Register(rewindable, 1);
        var timeline = new RewindStateTimeline<MotionState>(rewindable, store, new MotionStateCodec());

        RewindTimelineFrameContext.BeginCapture(1);
        timeline.Capture(new MotionState { Position = 0, Simulated = true });
        RewindTimelineFrameContext.BeginCapture(2);
        timeline.Capture(new MotionState { Position = 1, Simulated = true });

        // OnRewindStart is allowed to pause the real rigidbody before the first
        // difference is restored. The unchanged Simulated field must still be
        // read from the historical frame, not from this transient value.
        timeline.BeginRestore(2);
        var pausedRuntimeState = new MotionState { Position = 1, Simulated = false };
        RewindTimelineFrameContext.BeginRestore(1);
        Assert.That(timeline.Restore(stepBackward: true, ref pausedRuntimeState), Is.True);
        Assert.That(pausedRuntimeState.Position, Is.EqualTo(0));
        Assert.That(pausedRuntimeState.Simulated, Is.True);
    }

    private sealed class IntCodec : IRewindStateCodec<int>
    {
        public string CodecId => "test.int/v1";
        public int Version => 1;
        public int KeyframeInterval => 10;
        public bool StatesEqual(in int before, in int after) => before == after;
        public void WriteKeyframe(in int before, in int after, RewindStateWriter writer) { writer.WriteInt32(before); writer.WriteInt32(after); }
        public void WriteDifference(in int before, in int after, RewindStateWriter writer) { writer.WriteInt32(before); writer.WriteInt32(after); }
        public void ApplyKeyframe(ref int state, ref RewindStateReader reader, bool forward) => state = ReadPair(ref reader, forward);
        public void ApplyDifference(ref int state, ref RewindStateReader reader, bool forward) => state = ReadPair(ref reader, forward);
        private static int ReadPair(ref RewindStateReader reader, bool forward) { var before = reader.ReadInt32(); var after = reader.ReadInt32(); return forward ? after : before; }
    }

    private struct MotionState
    {
        public int Position;
        public bool Simulated;
    }

    private sealed class MotionStateCodec : IRewindStateCodec<MotionState>
    {
        private const byte PositionMask = 1;
        private const byte SimulatedMask = 2;

        public string CodecId => "test.motion/v1";
        public int Version => 1;
        public int KeyframeInterval => 10;
        public bool StatesEqual(in MotionState before, in MotionState after) => before.Position == after.Position && before.Simulated == after.Simulated;
        public void WriteKeyframe(in MotionState before, in MotionState after, RewindStateWriter writer) { WriteState(before, writer); WriteState(after, writer); }
        public void WriteDifference(in MotionState before, in MotionState after, RewindStateWriter writer)
        {
            var mask = (byte)0;
            if (before.Position != after.Position) mask |= PositionMask;
            if (before.Simulated != after.Simulated) mask |= SimulatedMask;
            writer.WriteByte(mask);
            if ((mask & PositionMask) != 0) { writer.WriteInt32(before.Position); writer.WriteInt32(after.Position); }
            if ((mask & SimulatedMask) != 0) { writer.WriteBool(before.Simulated); writer.WriteBool(after.Simulated); }
        }
        public void ApplyKeyframe(ref MotionState state, ref RewindStateReader reader, bool forward) { var before = ReadState(ref reader); var after = ReadState(ref reader); state = forward ? after : before; }
        public void ApplyDifference(ref MotionState state, ref RewindStateReader reader, bool forward)
        {
            var mask = reader.ReadByte();
            if ((mask & PositionMask) != 0) { var before = reader.ReadInt32(); var after = reader.ReadInt32(); state.Position = forward ? after : before; }
            if ((mask & SimulatedMask) != 0) { var before = reader.ReadBool(); var after = reader.ReadBool(); state.Simulated = forward ? after : before; }
        }
        private static void WriteState(MotionState state, RewindStateWriter writer) { writer.WriteInt32(state.Position); writer.WriteBool(state.Simulated); }
        private static MotionState ReadState(ref RewindStateReader reader) => new() { Position = reader.ReadInt32(), Simulated = reader.ReadBool() };
    }

    private sealed class StubRewindable : IRewindable
    {
        public void CaptureSnapshot() { }
        public void StepBackward() { }
        public void StepForward() { }
        public void OnRewindStart() { }
        public void OnRewindEnd() { }
    }
}
