using NUnit.Framework;

public sealed class RewindGlobalTimelineInspectionTests
{
    [Test]
    public void InspectionReturnsBaselineTargetDifferenceAndResolvedStateWithoutMutatingHistory()
    {
        var timeline = new RewindGlobalTimeline();
        timeline.CaptureKeyframe(10, new[]
        {
            Snapshot(7, true, Channel("position", 10), Channel("velocity", 2))
        });
        timeline.CaptureDifference(12, new[]
        {
            Difference(7, Channel("position", 12))
        }, new[]
        {
            new RewindEntityLifecycleChange(12, 7, RewindEntityLifecycleKind.Deactivated)
        });

        Assert.That(timeline.TryInspectFrame(12, out var inspection), Is.True);
        Assert.That(inspection.KeyframeFrameId, Is.EqualTo(10));
        Assert.That(inspection.SegmentOffset, Is.EqualTo(2));
        Assert.That(inspection.Entities.Count, Is.EqualTo(1));
        var entity = inspection.Entities[0];
        Assert.That(entity.IsExist, Is.False);
        Assert.That(ReadValue(entity.BaselineChannels, "position"), Is.EqualTo(10));
        Assert.That(ReadValue(entity.TargetDifferenceChannels, "position"), Is.EqualTo(12));
        Assert.That(ReadValue(entity.ResolvedChannels, "position"), Is.EqualTo(12));
        Assert.That(ReadValue(entity.ResolvedChannels, "velocity"), Is.EqualTo(2));
        Assert.That(entity.LifecycleChanges.Count, Is.EqualTo(1));

        // The inspection payload must be detached: mutating it cannot change
        // a later history resolve.
        entity.ResolvedChannels[0].Payload[0] = 99;
        Assert.That(timeline.TryResolveFrame(12, out var resolved), Is.True);
        Assert.That(ReadValue(resolved.Entities[0].Channels, "position"), Is.EqualTo(12));
    }

    private static RewindEntitySnapshot Snapshot(long entityId, bool isExist, params RewindChannelState[] channels) =>
        new(entityId, isExist, null, default, channels);

    private static RewindEntityDifference Difference(long entityId, params RewindChannelState[] channels) =>
        new(entityId, channels);

    private static RewindChannelState Channel(string id, int value) => new(id, 1, new[] { (byte)value });

    private static int ReadValue(System.Collections.Generic.IReadOnlyList<RewindChannelState> channels, string id)
    {
        for (var i = 0; i < channels.Count; i++)
        {
            if (channels[i].ChannelId == id)
            {
                return channels[i].Payload[0];
            }
        }

        Assert.Fail($"Missing channel '{id}'.");
        return -1;
    }
}
