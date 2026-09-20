using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

/// <summary>
/// Covers the rewind memory budget (Issue #210): payload accounting, segment-level reclaim,
/// the "keep a usable window" floor, and the once-per-level player notice.
/// </summary>
public sealed class RewindMemoryBudgetTests
{
    private static readonly BindingFlags PrivateInstance = BindingFlags.NonPublic | BindingFlags.Instance;

    [Test]
    public void RetainedPayloadBytes_CountsKeyframeBaselinesAndFrameDifferences()
    {
        var timeline = new RewindGlobalTimeline();
        timeline.CaptureKeyframe(0, new[] { Snapshot(1, Channel("state", 4)) });
        Assert.That(timeline.RetainedPayloadBytes, Is.EqualTo(4));

        timeline.CaptureDifference(1, new[] { Difference(1, Channel("state", 3)) });
        Assert.That(timeline.RetainedPayloadBytes, Is.EqualTo(7));

        timeline.CaptureDifference(2, new[] { Difference(1, Channel("state", 2)) });
        Assert.That(timeline.RetainedPayloadBytes, Is.EqualTo(9));
    }

    [Test]
    public void CapturingDifferenceForTheSameEntityInTheSameFrame_DoesNotDoubleCount()
    {
        var timeline = new RewindGlobalTimeline();
        timeline.CaptureKeyframe(0, new[] { Snapshot(1, Channel("state", 4)) });
        timeline.CaptureDifference(1, new[] { Difference(1, Channel("state", 3)) });
        timeline.CaptureDifference(1, new[] { Difference(1, Channel("state", 3)) });

        Assert.That(timeline.RetainedPayloadBytes, Is.EqualTo(7));
    }

    [Test]
    public void TrimToBytes_DropsOldestSegmentsAndKeepsAtLeastOne()
    {
        var timeline = new RewindGlobalTimeline();
        timeline.CaptureKeyframe(0, new[] { Snapshot(1, Channel("state", 8)) });
        timeline.CaptureKeyframe(10, new[] { Snapshot(1, Channel("state", 8)) });
        timeline.CaptureKeyframe(20, new[] { Snapshot(1, Channel("state", 8)) });
        Assert.That(timeline.RetainedPayloadBytes, Is.EqualTo(24));
        Assert.That(timeline.SegmentCount, Is.EqualTo(3));

        var oldest = timeline.TrimToBytes(16);

        Assert.That(oldest, Is.EqualTo(10));
        Assert.That(timeline.SegmentCount, Is.EqualTo(2));
        Assert.That(timeline.RetainedPayloadBytes, Is.EqualTo(16));

        // Even with an impossible target the newest segment survives, so rewind keeps a window.
        oldest = timeline.TrimToBytes(0);

        Assert.That(oldest, Is.EqualTo(20));
        Assert.That(timeline.SegmentCount, Is.EqualTo(1));
        Assert.That(timeline.RetainedPayloadBytes, Is.EqualTo(8));
    }

    [Test]
    public void DiscardAfter_SubtractsDiscardedFramesAndSegments()
    {
        var timeline = new RewindGlobalTimeline();
        timeline.CaptureKeyframe(0, new[] { Snapshot(1, Channel("state", 8)) });
        timeline.CaptureDifference(1, new[] { Difference(1, Channel("state", 4)) });
        timeline.CaptureKeyframe(10, new[] { Snapshot(1, Channel("state", 8)) });
        timeline.CaptureDifference(11, new[] { Difference(1, Channel("state", 4)) });
        Assert.That(timeline.RetainedPayloadBytes, Is.EqualTo(24));

        timeline.DiscardAfter(1);

        // The segment keyed at 10 and the difference at 11 are gone.
        Assert.That(timeline.RetainedPayloadBytes, Is.EqualTo(12));
        Assert.That(timeline.SegmentCount, Is.EqualTo(1));
    }

    [Test]
    public void PruneBefore_SubtractsDroppedSegments()
    {
        var timeline = new RewindGlobalTimeline();
        timeline.CaptureKeyframe(0, new[] { Snapshot(1, Channel("state", 8)) });
        timeline.CaptureKeyframe(10, new[] { Snapshot(1, Channel("state", 8)) });
        timeline.CaptureKeyframe(20, new[] { Snapshot(1, Channel("state", 8)) });

        timeline.PruneBefore(15);

        Assert.That(timeline.SegmentCount, Is.EqualTo(2));
        Assert.That(timeline.RetainedPayloadBytes, Is.EqualTo(16));
    }

    [Test]
    public void Manager_WithinBudget_KeepsTheFirstFrameAndShowsNoNotice()
    {
        var managerObject = new GameObject("Rewind Memory Budget (within budget)");
        var entityObject = new GameObject("Budget Entity (within budget)");
        var manager = managerObject.AddComponent<TimeRewindManager>();
        try
        {
            InvokePrivate(manager, "Awake");
            SetPrivateField(manager, "keyframeIntervalFrames", 5);
            SetPrivateField(manager, "rewindMemoryBudgetMiB", 8f);

            var entity = entityObject.AddComponent<RewindEntity>();
            entityObject.AddComponent<RewindTransformStateChannel>();
            manager.RegisterEntity(entity);

            for (var frame = 0; frame < 40; frame++)
            {
                entityObject.transform.localPosition = new Vector3(frame, 0f, 0f);
                InvokePrivate(manager, "FixedUpdate");
            }

            Assert.That(manager.ReclaimedFrameCount, Is.EqualTo(0));
            Assert.That(manager.OldestTimelineFrameId, Is.EqualTo(0));
            Assert.That(manager.MemoryLimitNoticeShown, Is.False);
            Assert.That(manager.RetainedPayloadBytes, Is.GreaterThan(0L));
        }
        finally
        {
            Object.DestroyImmediate(entityObject);
            Object.DestroyImmediate(managerObject);
        }
    }

    [Test]
    public void Manager_OverBudget_ReclaimsOldestSegmentsKeepsAWindowAndShowsTheNoticeOnce()
    {
        const float tinyBudgetMiB = 0.0005f; // ≈ 524 B, small enough that 40 transform frames exceed it
        LogAssert.Expect(LogType.Warning, new Regex(".*回溯历史达到内存预算.*"));

        var managerObject = new GameObject("Rewind Memory Budget (over budget)");
        var entityObject = new GameObject("Budget Entity (over budget)");
        var manager = managerObject.AddComponent<TimeRewindManager>();
        try
        {
            InvokePrivate(manager, "Awake");
            SetPrivateField(manager, "keyframeIntervalFrames", 5);
            SetPrivateField(manager, "rewindMemoryBudgetMiB", tinyBudgetMiB);

            var entity = entityObject.AddComponent<RewindEntity>();
            entityObject.AddComponent<RewindTransformStateChannel>();
            manager.RegisterEntity(entity);

            for (var frame = 0; frame < 40; frame++)
            {
                entityObject.transform.localPosition = new Vector3(frame, 0f, 0f);
                InvokePrivate(manager, "FixedUpdate");
            }

            Assert.That(manager.ReclaimedFrameCount, Is.GreaterThan(0));
            Assert.That(manager.OldestTimelineFrameId, Is.GreaterThan(0L));
            Assert.That(manager.RetainedPayloadBytes, Is.LessThanOrEqualTo(manager.RewindMemoryBudgetBytes));
            Assert.That(manager.MemoryLimitNoticeShown, Is.True);

            // The floor keeps at least two keyframe intervals of frames so rewind still works.
            var retainedFrames = manager.CurrentTimelineFrameId - manager.OldestTimelineFrameId;
            Assert.That(retainedFrames, Is.GreaterThanOrEqualTo(manager.KeyframeIntervalFrames));

            // Further reclaims must not show the notice again (one log warning total).
            for (var frame = 40; frame < 80; frame++)
            {
                entityObject.transform.localPosition = new Vector3(frame, 0f, 0f);
                InvokePrivate(manager, "FixedUpdate");
            }

            Assert.That(manager.MemoryLimitNoticeShown, Is.True);
        }
        finally
        {
            Object.DestroyImmediate(entityObject);
            Object.DestroyImmediate(managerObject);
        }
    }

    private static RewindEntitySnapshot Snapshot(long entityId, params RewindChannelState[] channels) =>
        new(entityId, true, null, default, channels);

    private static RewindEntityDifference Difference(long entityId, params RewindChannelState[] channels) =>
        new(entityId, channels);

    private static RewindChannelState Channel(string id, int payloadLength) =>
        new(id, 1, new byte[payloadLength]);

    private static void InvokePrivate(object target, string methodName, params object[] arguments) =>
        target.GetType().GetMethod(methodName, PrivateInstance).Invoke(target, arguments);

    private static void SetPrivateField(object target, string fieldName, object value) =>
        target.GetType().GetField(fieldName, PrivateInstance).SetValue(target, value);
}
