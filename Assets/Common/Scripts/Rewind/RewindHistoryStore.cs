using System;

/// <summary>
/// Owns the centralized entity-level rewind history and its read-only
/// diagnostics. Component-owned participant records and payload pages are not
/// part of this store: every retained state belongs to <see cref="RewindGlobalTimeline"/>.
/// </summary>
public sealed class RewindHistoryStore
{
    public readonly struct Statistics
    {
        public readonly int GlobalSegmentCount;
        public readonly long OldestGlobalFrameId;
        public readonly long NewestGlobalKeyframeFrameId;
        public readonly long CapturedFrameCount;
        public readonly long RestoreCount;
        public readonly double TotalRestoreMilliseconds;
        public readonly double MaxRestoreMilliseconds;
        /// <summary>Channel payload bytes currently retained (see RewindGlobalTimeline.RetainedPayloadBytes).</summary>
        public readonly long RetainedPayloadBytes;

        internal Statistics(RewindHistoryStore store)
        {
            GlobalSegmentCount = store.globalTimeline.SegmentCount;
            OldestGlobalFrameId = store.globalTimeline.OldestFrameId;
            NewestGlobalKeyframeFrameId = store.globalTimeline.NewestKeyframeFrameId;
            CapturedFrameCount = store.capturedFrameCount;
            RestoreCount = store.restoreCount;
            TotalRestoreMilliseconds = store.totalRestoreMilliseconds;
            MaxRestoreMilliseconds = store.maxRestoreMilliseconds;
            RetainedPayloadBytes = store.globalTimeline.RetainedPayloadBytes;
        }
    }

    private readonly RewindGlobalTimeline globalTimeline = new();
    private long capturedFrameCount;
    private long restoreCount;
    private double totalRestoreMilliseconds;
    private double maxRestoreMilliseconds;

    public Statistics CurrentStatistics => new(this);

    /// <summary>Authoritative keyframe and absolute-difference history.</summary>
    public RewindGlobalTimeline GlobalTimeline => globalTimeline;

    /// <summary>
    /// Returns detached history data that is safe for debugger and test code to
    /// inspect without mutating retained snapshots.
    /// </summary>
    public bool TryInspectGlobalFrame(long frameId, out RewindFrameInspection inspection)
    {
        return globalTimeline.TryInspectFrame(frameId, out inspection);
    }

    public void BeginCaptureFrame(long frameId)
    {
        if (frameId >= 0)
        {
            capturedFrameCount++;
        }
    }

    public void RecordRestoreDuration(double milliseconds)
    {
        if (milliseconds < 0d)
        {
            return;
        }

        restoreCount++;
        totalRestoreMilliseconds += milliseconds;
        maxRestoreMilliseconds = Math.Max(maxRestoreMilliseconds, milliseconds);
    }

    public void PruneBefore(long earliestFrameId)
    {
        globalTimeline.PruneBefore(earliestFrameId);
    }

    public void DiscardAfter(long frameId)
    {
        globalTimeline.DiscardAfter(frameId);
    }
}
