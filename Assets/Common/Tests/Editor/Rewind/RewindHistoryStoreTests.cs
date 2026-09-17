using System.Linq;
using NUnit.Framework;

public sealed class RewindHistoryStoreTests
{
    [Test]
    public void TargetDifferenceOverridesOnlyChangedChannelAndKeepsKeyframeBaseline()
    {
        var store = new RewindHistoryStore();
        store.GlobalTimeline.CaptureKeyframe(10, new[]
        {
            Snapshot(1, true, Channel("state/a", 1), Channel("state/b", 2))
        });
        store.GlobalTimeline.CaptureDifference(11, new[]
        {
            new RewindEntityDifference(1, new[] { Channel("state/a", 3) })
        });

        Assert.That(store.GlobalTimeline.TryResolveFrame(11, out var resolved), Is.True);
        var entity = resolved.Entities.Single();
        Assert.That(PayloadValue(entity, "state/a"), Is.EqualTo(3));
        Assert.That(PayloadValue(entity, "state/b"), Is.EqualTo(2));
    }

    [Test]
    public void LifecycleIntervalsResolveCreatedAndDestroyedEntityWithoutFrameReplay()
    {
        var store = new RewindHistoryStore();
        store.GlobalTimeline.CaptureKeyframe(10, new[] { Snapshot(7, false, Channel("state", 1)) });
        store.GlobalTimeline.CaptureDifference(12, null, new[]
        {
            new RewindEntityLifecycleChange(12, 7, RewindEntityLifecycleKind.Created)
        });
        store.GlobalTimeline.CaptureDifference(15, null, new[]
        {
            new RewindEntityLifecycleChange(15, 7, RewindEntityLifecycleKind.Destroyed)
        });

        Assert.That(ExistsAt(store, 11), Is.False);
        Assert.That(ExistsAt(store, 12), Is.True);
        Assert.That(ExistsAt(store, 14), Is.True);
        Assert.That(ExistsAt(store, 15), Is.False);
    }

    [Test]
    public void DiscardAfterRemovesFutureDifferenceAndLifecycleRecords()
    {
        var store = new RewindHistoryStore();
        store.GlobalTimeline.CaptureKeyframe(10, new[] { Snapshot(1, true, Channel("state", 1)) });
        store.GlobalTimeline.CaptureDifference(11, new[]
        {
            new RewindEntityDifference(1, new[] { Channel("state", 2) })
        });
        store.GlobalTimeline.CaptureDifference(12, null, new[]
        {
            new RewindEntityLifecycleChange(12, 1, RewindEntityLifecycleKind.Destroyed)
        });

        store.DiscardAfter(11);

        Assert.That(store.GlobalTimeline.TryResolveFrame(11, out var retained), Is.True);
        Assert.That(PayloadValue(retained.Entities.Single(), "state"), Is.EqualTo(2));
        Assert.That(store.GlobalTimeline.TryResolveFrame(12, out var future), Is.True);
        Assert.That(future.Entities.Single().IsExist, Is.True);
    }

    [Test]
    public void PruningKeepsTheNearestRecoverableKeyframeSegment()
    {
        var store = new RewindHistoryStore();
        store.GlobalTimeline.CaptureKeyframe(0, new[] { Snapshot(1, true, Channel("state", 0)) });
        store.GlobalTimeline.CaptureKeyframe(10, new[] { Snapshot(1, true, Channel("state", 10)) });
        store.GlobalTimeline.CaptureKeyframe(20, new[] { Snapshot(1, true, Channel("state", 20)) });

        store.PruneBefore(15);

        Assert.That(store.GlobalTimeline.OldestFrameId, Is.EqualTo(10));
        Assert.That(store.GlobalTimeline.TryResolveFrame(9, out _), Is.False);
        Assert.That(store.GlobalTimeline.TryResolveFrame(15, out var retained), Is.True);
        Assert.That(PayloadValue(retained.Entities.Single(), "state"), Is.EqualTo(10));
    }

    [Test]
    public void InspectionIsDetachedFromRetainedGlobalPayloads()
    {
        var store = new RewindHistoryStore();
        store.GlobalTimeline.CaptureKeyframe(10, new[] { Snapshot(1, true, Channel("state", 4)) });

        Assert.That(store.TryInspectGlobalFrame(10, out var inspection), Is.True);
        inspection.Entities.Single().ResolvedChannels.Single().Payload[0] = 99;

        Assert.That(store.GlobalTimeline.TryResolveFrame(10, out var resolved), Is.True);
        Assert.That(PayloadValue(resolved.Entities.Single(), "state"), Is.EqualTo(4));
    }

    [Test]
    public void StatisticsDescribeOnlyTheCentralizedGlobalTimeline()
    {
        var store = new RewindHistoryStore();
        store.BeginCaptureFrame(10);
        store.GlobalTimeline.CaptureKeyframe(10, new[] { Snapshot(1, true, Channel("state", 4)) });
        store.RecordRestoreDuration(1.25d);

        var stats = store.CurrentStatistics;
        Assert.That(stats.GlobalSegmentCount, Is.EqualTo(1));
        Assert.That(stats.OldestGlobalFrameId, Is.EqualTo(10));
        Assert.That(stats.CapturedFrameCount, Is.EqualTo(1));
        Assert.That(stats.RestoreCount, Is.EqualTo(1));
    }

    private static RewindEntitySnapshot Snapshot(long id, bool exists, params RewindChannelState[] channels)
    {
        return new RewindEntitySnapshot(id, exists, null, default, channels);
    }

    private static RewindChannelState Channel(string id, byte value)
    {
        return new RewindChannelState(id, 1, new[] { value });
    }

    private static bool ExistsAt(RewindHistoryStore store, long frameId)
    {
        Assert.That(store.GlobalTimeline.TryResolveFrame(frameId, out var frame), Is.True);
        return frame.Entities.Single().IsExist;
    }

    private static byte PayloadValue(RewindResolvedEntityState entity, string channelId)
    {
        return entity.Channels.Single(channel => channel.ChannelId == channelId).Payload[0];
    }
}
