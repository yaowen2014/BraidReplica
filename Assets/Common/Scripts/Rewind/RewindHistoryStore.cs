using System;
using System.Collections.Generic;

/// <summary>
/// Owns structural and encoded state history for one rewind timeline. Existing
/// IRewindable components may keep their compatibility buffers while codecs
/// migrate their payloads here incrementally.
/// </summary>
public sealed class RewindHistoryStore
{
    private const int DefaultPayloadPageSize = 16 * 1024;

    public enum LifecycleKind : byte { Registered, Spawned, Deactivated, Reclaimed, Unregistered }
    public enum StateRecordKind : byte { Keyframe, Difference, Continuous, Compatibility }

    public readonly struct LifecycleEvent
    {
        public readonly long FrameId;
        public readonly long ObjectId;
        public readonly LifecycleKind Kind;

        public LifecycleEvent(long frameId, long objectId, LifecycleKind kind)
        {
            FrameId = frameId;
            ObjectId = objectId;
            Kind = kind;
        }
    }

    public readonly struct StateRecordInfo
    {
        public readonly long FrameId;
        public readonly long ObjectId;
        public readonly StateRecordKind Kind;
        public readonly int CodecVersion;
        public readonly int PayloadLength;

        public StateRecordInfo(long frameId, long objectId, StateRecordKind kind, int codecVersion, int payloadLength)
        {
            FrameId = frameId;
            ObjectId = objectId;
            Kind = kind;
            CodecVersion = codecVersion;
            PayloadLength = payloadLength;
        }
    }

    public readonly struct ParticipantInfo
    {
        public readonly long ObjectId;
        public readonly string CodecId;
        public readonly int CodecVersion;
        public readonly long BirthFrameId;
        public readonly long EndFrameId;
        public readonly bool IsActive;

        internal ParticipantInfo(long objectId, string codecId, int codecVersion, long birthFrameId, long endFrameId, bool isActive)
        {
            ObjectId = objectId;
            CodecId = codecId;
            CodecVersion = codecVersion;
            BirthFrameId = birthFrameId;
            EndFrameId = endFrameId;
            IsActive = isActive;
        }
    }

    public readonly struct Statistics
    {
        public readonly int ParticipantCount;
        public readonly int RetainedParticipantCount;
        public readonly int LifecycleEventCount;
        public readonly int StateRecordCount;
        public readonly int PayloadPageCount;
        public readonly int ReusablePayloadPageCount;
        public readonly long RetainedPayloadBytes;
        public readonly long ReservedPayloadBytes;
        public readonly long PrunedStateRecordCount;
        public readonly long DiscardedStateRecordCount;
        public readonly long PrunedLifecycleEventCount;
        public readonly long DiscardedLifecycleEventCount;
        public readonly long CapturedFrameCount;
        public readonly long RestoreCount;
        public readonly double TotalRestoreMilliseconds;
        public readonly double MaxRestoreMilliseconds;

        internal Statistics(RewindHistoryStore store)
        {
            ParticipantCount = store.objectIds.Count;
            RetainedParticipantCount = store.participantsById.Count;
            LifecycleEventCount = store.lifecycleEvents.Count;
            StateRecordCount = store.stateRecords.Count;
            PayloadPageCount = store.payloadPages.Count;
            ReusablePayloadPageCount = store.payloadPagePool.Count;
            RetainedPayloadBytes = store.retainedPayloadBytes;
            ReservedPayloadBytes = store.reservedPayloadBytes;
            PrunedStateRecordCount = store.prunedStateRecordCount;
            DiscardedStateRecordCount = store.discardedStateRecordCount;
            PrunedLifecycleEventCount = store.prunedLifecycleEventCount;
            DiscardedLifecycleEventCount = store.discardedLifecycleEventCount;
            CapturedFrameCount = store.capturedFrameCount;
            RestoreCount = store.restoreCount;
            TotalRestoreMilliseconds = store.totalRestoreMilliseconds;
            MaxRestoreMilliseconds = store.maxRestoreMilliseconds;
        }
    }

    private sealed class ParticipantMetadata
    {
        public long ObjectId;
        public string CodecId;
        public int CodecVersion;
        public long BirthFrameId;
        public long EndFrameId = -1;
        public bool IsActive;
    }

    private sealed class PayloadPage
    {
        public byte[] Bytes;
        public int Used;
        public long FirstFrameId = -1;
        public long LastFrameId = -1;
    }

    private readonly struct StateRecord
    {
        public readonly long FrameId;
        public readonly long ObjectId;
        public readonly StateRecordKind Kind;
        public readonly int CodecVersion;
        public readonly PayloadPage Page;
        public readonly int Offset;
        public readonly int Length;

        public StateRecord(long frameId, long objectId, StateRecordKind kind, int codecVersion, PayloadPage page, int offset, int length)
        {
            FrameId = frameId;
            ObjectId = objectId;
            Kind = kind;
            CodecVersion = codecVersion;
            Page = page;
            Offset = offset;
            Length = length;
        }

        public StateRecordInfo ToInfo() => new(FrameId, ObjectId, Kind, CodecVersion, Length);
    }

    private readonly Dictionary<IRewindable, long> objectIds = new();
    private readonly Dictionary<long, IRewindable> rewindablesById = new();
    private readonly Dictionary<long, ParticipantMetadata> participantsById = new();
    private readonly List<LifecycleEvent> lifecycleEvents = new();
    private readonly List<StateRecord> stateRecords = new();
    private readonly List<PayloadPage> payloadPages = new();
    private readonly Stack<PayloadPage> payloadPagePool = new();
    private readonly RewindGlobalTimeline globalTimeline = new();
    private long nextObjectId = 1;
    private long retainedPayloadBytes;
    private long reservedPayloadBytes;
    private long prunedStateRecordCount;
    private long discardedStateRecordCount;
    private long prunedLifecycleEventCount;
    private long discardedLifecycleEventCount;
    private long capturedFrameCount;
    private long restoreCount;
    private double totalRestoreMilliseconds;
    private double maxRestoreMilliseconds;

    public int ParticipantCount => objectIds.Count;
    public int LifecycleEventCount => lifecycleEvents.Count;
    public int StateRecordCount => stateRecords.Count;
    public Statistics CurrentStatistics => new(this);
    /// <summary>
    /// New entity-level timeline used during the staged migration. The legacy
    /// component record APIs above remain available until all channels move.
    /// </summary>
    public RewindGlobalTimeline GlobalTimeline => globalTimeline;

    /// <summary>
    /// Read-only diagnostic access to one global frame. The returned data is
    /// detached from this store and is safe for debugger UI consumption.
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

    public long Register(IRewindable rewindable, long frameId)
    {
        if (rewindable == null)
        {
            return 0;
        }

        if (!objectIds.TryGetValue(rewindable, out var objectId))
        {
            objectId = nextObjectId++;
            objectIds.Add(rewindable, objectId);
            rewindablesById.Add(objectId, rewindable);
            participantsById.Add(objectId, new ParticipantMetadata
            {
                ObjectId = objectId,
                CodecId = $"compatibility:{rewindable.GetType().FullName}",
                CodecVersion = 0,
                BirthFrameId = frameId,
                IsActive = true
            });
            lifecycleEvents.Add(new LifecycleEvent(frameId, objectId, LifecycleKind.Registered));
        }

        return objectId;
    }

    public bool TryGetObjectId(IRewindable rewindable, out long objectId)
    {
        if (rewindable != null && objectIds.TryGetValue(rewindable, out objectId))
        {
            return true;
        }

        objectId = 0;
        return false;
    }

    public bool TryGetRewindable(long objectId, out IRewindable rewindable)
    {
        return rewindablesById.TryGetValue(objectId, out rewindable);
    }

    public bool TryGetParticipantInfo(long objectId, out ParticipantInfo participant)
    {
        if (participantsById.TryGetValue(objectId, out var metadata))
        {
            participant = ToParticipantInfo(metadata);
            return true;
        }

        participant = default;
        return false;
    }

    public void SetCodec(IRewindable rewindable, string codecId, int codecVersion)
    {
        if (string.IsNullOrWhiteSpace(codecId) || !TryGetObjectId(rewindable, out var objectId) ||
            !participantsById.TryGetValue(objectId, out var metadata))
        {
            return;
        }

        metadata.CodecId = codecId;
        metadata.CodecVersion = Math.Max(0, codecVersion);
    }

    public void RecordLifecycle(IRewindable rewindable, long frameId, LifecycleKind kind)
    {
        if (rewindable != null && objectIds.TryGetValue(rewindable, out var objectId))
        {
            lifecycleEvents.Add(new LifecycleEvent(frameId, objectId, kind));
        }
    }

    public bool WriteState(IRewindable rewindable, long frameId, StateRecordKind kind, byte[] payload, int payloadOffset = 0, int payloadLength = -1)
    {
        return TryGetObjectId(rewindable, out var objectId) &&
            WriteState(objectId, frameId, kind, payload, payloadOffset, payloadLength);
    }

    public bool WriteState(long objectId, long frameId, StateRecordKind kind, byte[] payload, int payloadOffset = 0, int payloadLength = -1)
    {
        if (!participantsById.TryGetValue(objectId, out var metadata) || frameId < 0 || payload == null)
        {
            return false;
        }

        if (payloadLength < 0)
        {
            payloadLength = payload.Length - payloadOffset;
        }

        if (payloadOffset < 0 || payloadLength < 0 || payloadOffset > payload.Length - payloadLength)
        {
            throw new ArgumentOutOfRangeException(nameof(payloadLength));
        }

        var page = AcquireWritablePage(frameId, payloadLength);
        var offset = page.Used;
        Buffer.BlockCopy(payload, payloadOffset, page.Bytes, offset, payloadLength);
        page.Used += payloadLength;
        page.LastFrameId = frameId;
        stateRecords.Add(new StateRecord(frameId, objectId, kind, metadata.CodecVersion, page, offset, payloadLength));
        retainedPayloadBytes += payloadLength;
        return true;
    }

    public bool TryGetLatestStateInfo(long objectId, long frameId, out StateRecordInfo record)
    {
        for (var i = stateRecords.Count - 1; i >= 0; i--)
        {
            var candidate = stateRecords[i];
            if (candidate.ObjectId == objectId && candidate.FrameId <= frameId)
            {
                record = candidate.ToInfo();
                return true;
            }
        }

        record = default;
        return false;
    }

    public bool TryCopyLatestPayload(long objectId, long frameId, out StateRecordInfo record, out byte[] payload)
    {
        for (var i = stateRecords.Count - 1; i >= 0; i--)
        {
            var candidate = stateRecords[i];
            if (candidate.ObjectId != objectId || candidate.FrameId > frameId)
            {
                continue;
            }

            record = candidate.ToInfo();
            payload = new byte[candidate.Length];
            Buffer.BlockCopy(candidate.Page.Bytes, candidate.Offset, payload, 0, candidate.Length);
            return true;
        }

        record = default;
        payload = null;
        return false;
    }

    /// <summary>
    /// Returns the exact transition record for a frame without allocating a
    /// temporary byte array. The segment stays valid until this store prunes or
    /// discards history, so callers must consume it immediately.
    /// </summary>
    public bool TryGetStatePayloadAt(IRewindable rewindable, long frameId, out StateRecordInfo record, out ArraySegment<byte> payload)
    {
        if (!TryGetObjectId(rewindable, out var objectId))
        {
            record = default;
            payload = default;
            return false;
        }

        return TryGetStatePayloadAt(objectId, frameId, out record, out payload);
    }

    public bool TryGetStatePayloadAt(long objectId, long frameId, out StateRecordInfo record, out ArraySegment<byte> payload)
    {
        for (var i = stateRecords.Count - 1; i >= 0; i--)
        {
            var candidate = stateRecords[i];
            if (candidate.ObjectId != objectId || candidate.FrameId != frameId)
            {
                continue;
            }

            record = candidate.ToInfo();
            payload = new ArraySegment<byte>(candidate.Page.Bytes, candidate.Offset, candidate.Length);
            return true;
        }

        record = default;
        payload = default;
        return false;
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

    public void Unregister(IRewindable rewindable, long frameId)
    {
        if (rewindable != null && objectIds.TryGetValue(rewindable, out var objectId))
        {
            lifecycleEvents.Add(new LifecycleEvent(frameId, objectId, LifecycleKind.Unregistered));
            objectIds.Remove(rewindable);
            rewindablesById.Remove(objectId);
            if (participantsById.TryGetValue(objectId, out var metadata))
            {
                metadata.IsActive = false;
                metadata.EndFrameId = frameId;
            }
        }
    }

    public void PruneBefore(long earliestFrameId)
    {
        globalTimeline.PruneBefore(earliestFrameId);

        var lifecycleCount = CountBefore(lifecycleEvents, earliestFrameId);
        if (lifecycleCount > 0)
        {
            lifecycleEvents.RemoveRange(0, lifecycleCount);
            prunedLifecycleEventCount += lifecycleCount;
        }

        var stateCount = CountStateBefore(earliestFrameId);
        if (stateCount > 0)
        {
            for (var i = 0; i < stateCount; i++)
            {
                retainedPayloadBytes -= stateRecords[i].Length;
            }

            stateRecords.RemoveRange(0, stateCount);
            prunedStateRecordCount += stateCount;
        }

        ReleaseUnreferencedLeadingPages();
        PruneExpiredParticipants(earliestFrameId);
    }

    public void DiscardAfter(long frameId)
    {
        globalTimeline.DiscardAfter(frameId);

        var lifecycleCount = CountLifecycleAfter(frameId);
        if (lifecycleCount > 0)
        {
            lifecycleEvents.RemoveRange(lifecycleEvents.Count - lifecycleCount, lifecycleCount);
            discardedLifecycleEventCount += lifecycleCount;
        }

        var stateCount = CountStateAfter(frameId);
        if (stateCount > 0)
        {
            var firstRemoved = stateRecords.Count - stateCount;
            for (var i = firstRemoved; i < stateRecords.Count; i++)
            {
                retainedPayloadBytes -= stateRecords[i].Length;
            }

            stateRecords.RemoveRange(firstRemoved, stateCount);
            discardedStateRecordCount += stateCount;
        }

        RewindPayloadPagesToLastRecord();
        PruneParticipantsDiscardedByBranch(frameId);
    }

    private PayloadPage AcquireWritablePage(long frameId, int requiredBytes)
    {
        if (payloadPages.Count > 0)
        {
            var current = payloadPages[payloadPages.Count - 1];
            if (current.Bytes.Length - current.Used >= requiredBytes)
            {
                return current;
            }
        }

        var minimumSize = Math.Max(DefaultPayloadPageSize, requiredBytes);
        PayloadPage page = null;
        while (payloadPagePool.Count > 0 && page == null)
        {
            var candidate = payloadPagePool.Pop();
            if (candidate.Bytes.Length >= minimumSize)
            {
                page = candidate;
            }
        }

        if (page == null)
        {
            page = new PayloadPage { Bytes = new byte[minimumSize] };
            reservedPayloadBytes += page.Bytes.Length;
        }

        page.Used = 0;
        page.FirstFrameId = frameId;
        page.LastFrameId = frameId;
        payloadPages.Add(page);
        return page;
    }

    private void ReleaseUnreferencedLeadingPages()
    {
        while (payloadPages.Count > 0 && !IsPageReferenced(payloadPages[0]))
        {
            var page = payloadPages[0];
            payloadPages.RemoveAt(0);
            ResetAndPoolPage(page);
        }
    }

    private void RewindPayloadPagesToLastRecord()
    {
        if (stateRecords.Count == 0)
        {
            for (var i = payloadPages.Count - 1; i >= 0; i--)
            {
                ResetAndPoolPage(payloadPages[i]);
            }

            payloadPages.Clear();
            return;
        }

        var last = stateRecords[stateRecords.Count - 1];
        while (payloadPages.Count > 0 && payloadPages[payloadPages.Count - 1] != last.Page)
        {
            var page = payloadPages[payloadPages.Count - 1];
            payloadPages.RemoveAt(payloadPages.Count - 1);
            ResetAndPoolPage(page);
        }

        last.Page.Used = last.Offset + last.Length;
        last.Page.LastFrameId = last.FrameId;
    }

    private void PruneExpiredParticipants(long earliestFrameId)
    {
        var ids = new List<long>();
        foreach (var pair in participantsById)
        {
            var metadata = pair.Value;
            if (!metadata.IsActive && metadata.EndFrameId >= 0 && metadata.EndFrameId < earliestFrameId && !HasRetainedRecords(metadata.ObjectId))
            {
                ids.Add(metadata.ObjectId);
            }
        }

        for (var i = 0; i < ids.Count; i++)
        {
            participantsById.Remove(ids[i]);
        }
    }

    private void PruneParticipantsDiscardedByBranch(long frameId)
    {
        var ids = new List<long>();
        foreach (var pair in participantsById)
        {
            var metadata = pair.Value;
            if (!metadata.IsActive && metadata.BirthFrameId > frameId && !HasRetainedRecords(metadata.ObjectId))
            {
                ids.Add(metadata.ObjectId);
            }
            else if (!metadata.IsActive && metadata.EndFrameId > frameId)
            {
                metadata.EndFrameId = -1;
                metadata.IsActive = true;
            }
        }

        for (var i = 0; i < ids.Count; i++)
        {
            participantsById.Remove(ids[i]);
        }
    }

    private bool HasRetainedRecords(long objectId)
    {
        for (var i = stateRecords.Count - 1; i >= 0; i--)
        {
            if (stateRecords[i].ObjectId == objectId)
            {
                return true;
            }
        }

        for (var i = lifecycleEvents.Count - 1; i >= 0; i--)
        {
            if (lifecycleEvents[i].ObjectId == objectId)
            {
                return true;
            }
        }

        return false;
    }

    private bool IsPageReferenced(PayloadPage page)
    {
        for (var i = stateRecords.Count - 1; i >= 0; i--)
        {
            if (stateRecords[i].Page == page)
            {
                return true;
            }
        }

        return false;
    }

    private void ResetAndPoolPage(PayloadPage page)
    {
        page.Used = 0;
        page.FirstFrameId = -1;
        page.LastFrameId = -1;
        payloadPagePool.Push(page);
    }

    private static int CountBefore(List<LifecycleEvent> records, long frameId)
    {
        var count = 0;
        while (count < records.Count && records[count].FrameId < frameId)
        {
            count++;
        }

        return count;
    }

    private int CountStateBefore(long frameId)
    {
        var count = 0;
        while (count < stateRecords.Count && stateRecords[count].FrameId < frameId)
        {
            count++;
        }

        return count;
    }

    private int CountLifecycleAfter(long frameId)
    {
        var count = 0;
        for (var i = lifecycleEvents.Count - 1; i >= 0 && lifecycleEvents[i].FrameId > frameId; i--)
        {
            count++;
        }

        return count;
    }

    private int CountStateAfter(long frameId)
    {
        var count = 0;
        for (var i = stateRecords.Count - 1; i >= 0 && stateRecords[i].FrameId > frameId; i--)
        {
            count++;
        }

        return count;
    }

    private static ParticipantInfo ToParticipantInfo(ParticipantMetadata metadata)
    {
        return new ParticipantInfo(metadata.ObjectId, metadata.CodecId, metadata.CodecVersion,
            metadata.BirthFrameId, metadata.EndFrameId, metadata.IsActive);
    }
}
