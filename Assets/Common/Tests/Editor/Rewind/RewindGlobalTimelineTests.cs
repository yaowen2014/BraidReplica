using NUnit.Framework;

public sealed class RewindGlobalTimelineTests
{
    [Test]
    public void ResolveUsesKeyframeAndOnlyTheTargetFramesAbsoluteDifference()
    {
        var timeline = new RewindGlobalTimeline();
        timeline.CaptureKeyframe(0, new[]
        {
            Snapshot(1, true, Channel("position", 0))
        });
        timeline.CaptureDifference(1, new[]
        {
            Difference(1, Channel("position", 1))
        });
        timeline.CaptureDifference(2, new[]
        {
            Difference(1, Channel("position", 1))
        });

        Assert.That(timeline.TryResolveFrame(2, out var resolved), Is.True);
        Assert.That(resolved.KeyframeFrameId, Is.EqualTo(0));
        Assert.That(ReadValue(resolved.Entities[0], "position"), Is.EqualTo(1));
    }

    [Test]
    public void CreatedEntityIsAbsentBeforeItsLifecycleFrameAndPresentAfterward()
    {
        var timeline = new RewindGlobalTimeline();
        timeline.CaptureKeyframe(0, new[] { Snapshot(1, true, Channel("state", 10)) });
        timeline.AddCreatedEntityBaseline(Snapshot(2, true, Channel("state", 20)));
        timeline.CaptureDifference(3, null, new[]
        {
            new RewindEntityLifecycleChange(3, 2, RewindEntityLifecycleKind.Created)
        });

        Assert.That(timeline.TryResolveFrame(2, out var beforeCreate), Is.True);
        Assert.That(Find(beforeCreate, 2).IsExist, Is.False);
        Assert.That(timeline.TryResolveFrame(3, out var atCreate), Is.True);
        Assert.That(Find(atCreate, 2).IsExist, Is.True);
        Assert.That(ReadValue(Find(atCreate, 2), "state"), Is.EqualTo(20));
    }

    [Test]
    public void DiscardAfterRemovesFutureDifferencesAndLifecycleChanges()
    {
        var timeline = new RewindGlobalTimeline();
        timeline.CaptureKeyframe(0, new[] { Snapshot(1, true, Channel("state", 0)) });
        timeline.CaptureDifference(1, new[] { Difference(1, Channel("state", 1)) });
        timeline.CaptureDifference(2, new[] { Difference(1, Channel("state", 2)) }, new[]
        {
            new RewindEntityLifecycleChange(2, 1, RewindEntityLifecycleKind.Destroyed)
        });

        timeline.DiscardAfter(1);

        Assert.That(timeline.TryResolveFrame(2, out var resolved), Is.True);
        Assert.That(ReadValue(resolved.Entities[0], "state"), Is.EqualTo(0));
        Assert.That(resolved.Entities[0].IsExist, Is.True);
    }

    [Test]
    public void ResolveDoesNotReplayEarlierDifferencesWhenTheTargetHasItsOwnAbsoluteValue()
    {
        var timeline = new RewindGlobalTimeline();
        timeline.CaptureKeyframe(0, new[]
        {
            Snapshot(1, true, Channel("position", 10), Channel("velocity", 2))
        });
        timeline.CaptureDifference(1, new[]
        {
            Difference(1, Channel("position", 20))
        });
        timeline.CaptureDifference(2, new[]
        {
            Difference(1, Channel("position", 30))
        });

        Assert.That(timeline.TryResolveFrame(2, out var resolved), Is.True);
        var state = Find(resolved, 1);
        Assert.That(resolved.KeyframeFrameId, Is.EqualTo(0));
        Assert.That(ReadValue(state, "position"), Is.EqualTo(30));
        Assert.That(ReadValue(state, "velocity"), Is.EqualTo(2));
    }

    [Test]
    public void LifecycleTransitionsResolveAgainstTheRequestedFrameOnly()
    {
        var timeline = new RewindGlobalTimeline();
        timeline.CaptureKeyframe(0, new[] { Snapshot(1, false, Channel("state", 1)) });
        timeline.CaptureDifference(2, null, new[]
        {
            new RewindEntityLifecycleChange(2, 1, RewindEntityLifecycleKind.Created)
        });
        timeline.CaptureDifference(4, null, new[]
        {
            new RewindEntityLifecycleChange(4, 1, RewindEntityLifecycleKind.Deactivated)
        });
        timeline.CaptureDifference(6, null, new[]
        {
            new RewindEntityLifecycleChange(6, 1, RewindEntityLifecycleKind.Created)
        });
        timeline.CaptureDifference(8, null, new[]
        {
            new RewindEntityLifecycleChange(8, 1, RewindEntityLifecycleKind.Destroyed)
        });

        Assert.That(IsPresentAt(timeline, 1), Is.False);
        Assert.That(IsPresentAt(timeline, 2), Is.True);
        Assert.That(IsPresentAt(timeline, 4), Is.False);
        Assert.That(IsPresentAt(timeline, 6), Is.True);
        Assert.That(IsPresentAt(timeline, 8), Is.False);
    }

    [Test]
    public void LifecycleIntervalsProvideDirectExistenceLookupWithoutReplayingPriorEvents()
    {
        var timeline = new RewindGlobalTimeline();
        timeline.CaptureKeyframe(0, new[] { Snapshot(1, false, Channel("state", 1)) });
        timeline.CaptureDifference(2, null, new[]
        {
            new RewindEntityLifecycleChange(2, 1, RewindEntityLifecycleKind.Created)
        });
        timeline.CaptureDifference(4, null, new[]
        {
            new RewindEntityLifecycleChange(4, 1, RewindEntityLifecycleKind.Destroyed)
        });
        timeline.CaptureDifference(6, null, new[]
        {
            new RewindEntityLifecycleChange(6, 1, RewindEntityLifecycleKind.Created)
        });

        Assert.That(timeline.TryGetExistenceIntervals(7, 1, out var intervals), Is.True);
        Assert.That(intervals, Has.Count.EqualTo(2));
        Assert.That(intervals[0].StartFrameId, Is.EqualTo(2));
        Assert.That(intervals[0].EndFrameId, Is.EqualTo(3));
        Assert.That(intervals[1].StartFrameId, Is.EqualTo(6));
        Assert.That(intervals[1].EndFrameId, Is.EqualTo(long.MaxValue));
        Assert.That(IsPresentAt(timeline, 3), Is.True);
        Assert.That(IsPresentAt(timeline, 4), Is.False);
        Assert.That(IsPresentAt(timeline, 6), Is.True);
    }

    [Test]
    public void DiscardAfterRebuildsLifecycleIntervalsForTheRetainedBranch()
    {
        var timeline = new RewindGlobalTimeline();
        timeline.CaptureKeyframe(0, new[] { Snapshot(1, false, Channel("state", 1)) });
        timeline.CaptureDifference(2, null, new[]
        {
            new RewindEntityLifecycleChange(2, 1, RewindEntityLifecycleKind.Created)
        });
        timeline.CaptureDifference(4, null, new[]
        {
            new RewindEntityLifecycleChange(4, 1, RewindEntityLifecycleKind.Destroyed)
        });

        timeline.DiscardAfter(2);

        Assert.That(timeline.TryGetExistenceIntervals(2, 1, out var intervals), Is.True);
        Assert.That(intervals, Has.Count.EqualTo(1));
        Assert.That(intervals[0].StartFrameId, Is.EqualTo(2));
        Assert.That(intervals[0].EndFrameId, Is.EqualTo(long.MaxValue));
        Assert.That(IsPresentAt(timeline, 4), Is.True);
    }

    [Test]
    public void PruningDropsOnlyCompleteLeadingSegmentsAndKeepsTheNewOldestKeyframeRecoverable()
    {
        var timeline = new RewindGlobalTimeline();
        timeline.CaptureKeyframe(0, new[] { Snapshot(1, true, Channel("state", 0)) });
        timeline.CaptureDifference(1, new[] { Difference(1, Channel("state", 1)) });
        timeline.CaptureKeyframe(3, new[] { Snapshot(1, true, Channel("state", 3)) });
        timeline.CaptureDifference(4, new[] { Difference(1, Channel("state", 4)) });

        Assert.That(timeline.PruneBefore(3), Is.EqualTo(3));
        Assert.That(timeline.SegmentCount, Is.EqualTo(1));
        Assert.That(timeline.TryResolveFrame(1, out _), Is.False);
        Assert.That(timeline.TryResolveFrame(3, out var keyframe), Is.True);
        Assert.That(ReadValue(Find(keyframe, 1), "state"), Is.EqualTo(3));
        Assert.That(timeline.TryResolveFrame(4, out var difference), Is.True);
        Assert.That(ReadValue(Find(difference, 1), "state"), Is.EqualTo(4));
    }

    private static RewindEntitySnapshot Snapshot(long entityId, bool isExist, params RewindChannelState[] channels) =>
        new(entityId, isExist, null, default, channels);

    private static RewindEntityDifference Difference(long entityId, params RewindChannelState[] channels) =>
        new(entityId, channels);

    private static RewindChannelState Channel(string id, int value) =>
        new(id, 1, new[] { (byte)value });

    private static int ReadValue(RewindResolvedEntityState state, string channelId)
    {
        for (var i = 0; i < state.Channels.Count; i++)
        {
            if (state.Channels[i].ChannelId == channelId) return state.Channels[i].Payload[0];
        }

        Assert.Fail($"Missing channel {channelId}.");
        return -1;
    }

    private static RewindResolvedEntityState Find(RewindResolvedFrame frame, long entityId)
    {
        for (var i = 0; i < frame.Entities.Count; i++)
        {
            if (frame.Entities[i].EntityId == entityId) return frame.Entities[i];
        }

        Assert.Fail($"Missing EntityId {entityId}.");
        return null;
    }

    private static bool IsPresentAt(RewindGlobalTimeline timeline, long frameId)
    {
        Assert.That(timeline.TryResolveFrame(frameId, out var frame), Is.True);
        return Find(frame, 1).IsExist;
    }
}
