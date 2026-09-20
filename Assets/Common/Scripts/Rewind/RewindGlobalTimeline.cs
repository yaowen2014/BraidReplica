using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Directly-restorable global rewind history. Every ordinary-frame channel
/// payload is an absolute value relative to its segment keyframe, so resolving
/// a frame never replays an earlier difference chain.
/// </summary>
public sealed class RewindGlobalTimeline
{
    private sealed class Segment
    {
        public long KeyframeFrameId;
        public readonly Dictionary<long, RewindEntitySnapshot> Baselines = new();
        public readonly Dictionary<long, FrameDifference> DifferencesByFrame = new();
        public readonly List<RewindEntityLifecycleChange> LifecycleChanges = new();
        // This is the authoritative lifecycle projection used by restoration.
        // Keep the raw events for diagnostics, but never reconstruct existence
        // by replaying the event stream at every target-frame restore.
        public readonly Dictionary<long, List<RewindEntityExistenceInterval>> ExistenceIntervalsByEntity = new();
        /// <summary>Payload bytes retained by this segment (baselines plus differences).</summary>
        public long PayloadBytes;
    }

    private sealed class FrameDifference
    {
        public readonly Dictionary<long, RewindEntityDifference> EntityDifferences = new();
        /// <summary>Payload bytes stored by this frame's differences (see RetainedPayloadBytes).</summary>
        public long PayloadBytes;
    }

    private readonly List<Segment> segments = new();
    private long retainedPayloadBytes;

    public int SegmentCount => segments.Count;
    public long OldestFrameId => segments.Count > 0 ? segments[0].KeyframeFrameId : -1;
    public long NewestKeyframeFrameId => segments.Count > 0 ? segments[segments.Count - 1].KeyframeFrameId : -1;
    /// <summary>
    /// Payload bytes currently retained (keyframe baselines plus per-frame differences).
    /// Only channel payloads are counted; object headers and list overhead are not, so the
    /// managed heap footprint is roughly 1.5–2× this value.
    /// </summary>
    public long RetainedPayloadBytes => retainedPayloadBytes;

    public void CaptureKeyframe(long frameId, IEnumerable<RewindEntitySnapshot> entities)
    {
        if (frameId < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(frameId));
        }

        if (segments.Count > 0 && frameId <= segments[segments.Count - 1].KeyframeFrameId)
        {
            throw new InvalidOperationException("Global keyframes must be captured in strictly increasing frame order.");
        }

        var segment = new Segment { KeyframeFrameId = frameId };
        if (entities != null)
        {
            foreach (var entity in entities)
            {
                if (entity == null || entity.EntityId <= 0)
                {
                    throw new ArgumentException("Every keyframe entity requires a positive EntityId.", nameof(entities));
                }

                if (!segment.Baselines.TryAdd(entity.EntityId, entity.Clone()))
                {
                    throw new InvalidOperationException($"EntityId {entity.EntityId} appears more than once in keyframe {frameId}.");
                }

                segment.PayloadBytes += MeasureChannels(entity.Channels);
            }
        }

        RebuildExistenceIntervals(segment);
        segments.Add(segment);
        retainedPayloadBytes += segment.PayloadBytes;
    }

    /// <summary>
    /// Adds a runtime-created entity to the active segment before its Created
    /// lifecycle frame. Its baseline must be recorded as absent, while its
    /// channel data describes the creation-complete initial state.
    /// </summary>
    public void AddCreatedEntityBaseline(RewindEntitySnapshot entity)
    {
        if (entity == null || entity.EntityId <= 0)
        {
            throw new ArgumentException("A positive EntityId is required.", nameof(entity));
        }

        var segment = GetActiveSegment();
        if (segment.Baselines.ContainsKey(entity.EntityId))
        {
            throw new InvalidOperationException($"EntityId {entity.EntityId} already has a baseline in this segment.");
        }

        var baseline = entity.Clone();
        baseline.IsExist = false;
        segment.Baselines.Add(baseline.EntityId, baseline);
        RebuildExistenceIntervals(segment);
    }

    public void CaptureDifference(
        long frameId,
        IEnumerable<RewindEntityDifference> differences,
        IEnumerable<RewindEntityLifecycleChange> lifecycleChanges = null)
    {
        var segment = GetSegmentForFrame(frameId);
        if (frameId < segment.KeyframeFrameId)
        {
            throw new InvalidOperationException("A difference cannot precede its keyframe.");
        }

        if (!segment.DifferencesByFrame.TryGetValue(frameId, out var frameDifference))
        {
            frameDifference = new FrameDifference();
            segment.DifferencesByFrame.Add(frameId, frameDifference);
        }

        if (differences != null)
        {
            foreach (var difference in differences)
            {
                if (difference == null || difference.EntityId <= 0)
                {
                    throw new ArgumentException("Every entity difference requires a positive EntityId.", nameof(differences));
                }

                if (!segment.Baselines.ContainsKey(difference.EntityId))
                {
                    throw new InvalidOperationException($"EntityId {difference.EntityId} has no baseline in this keyframe segment.");
                }

                if (frameDifference.EntityDifferences.TryGetValue(difference.EntityId, out var replacedDifference))
                {
                    // Re-capturing the same entity in the same frame replaces the record; keep the
                    // byte accounting balanced instead of counting both copies.
                    var replacedBytes = MeasureChannels(replacedDifference.Channels);
                    frameDifference.PayloadBytes -= replacedBytes;
                    segment.PayloadBytes -= replacedBytes;
                    retainedPayloadBytes -= replacedBytes;
                }

                frameDifference.EntityDifferences[difference.EntityId] = difference.Clone();
                var differenceBytes = MeasureChannels(difference.Channels);
                frameDifference.PayloadBytes += differenceBytes;
                segment.PayloadBytes += differenceBytes;
                retainedPayloadBytes += differenceBytes;
            }
        }

        if (lifecycleChanges == null)
        {
            return;
        }

        foreach (var change in lifecycleChanges)
        {
            if (change.FrameId != frameId || change.EntityId <= 0 || !segment.Baselines.ContainsKey(change.EntityId))
            {
                throw new ArgumentException("Lifecycle changes must target a baseline entity at the captured frame.", nameof(lifecycleChanges));
            }

            segment.LifecycleChanges.Add(change);
        }

        RebuildExistenceIntervals(segment);
    }

    public bool TryResolveFrame(long frameId, out RewindResolvedFrame frame)
    {
        var segment = FindSegmentForFrame(frameId);
        if (segment == null)
        {
            frame = null;
            return false;
        }

        var resolvedEntities = new List<RewindResolvedEntityState>(segment.Baselines.Count);
        foreach (var baselinePair in segment.Baselines)
        {
            var baseline = baselinePair.Value;
            var channels = CloneChannels(baseline.Channels);
            var isExist = ResolveExistence(segment, baseline.EntityId, baseline.IsExist, frameId);

            if (segment.DifferencesByFrame.TryGetValue(frameId, out var frameDifference) &&
                frameDifference.EntityDifferences.TryGetValue(baseline.EntityId, out var difference))
            {
                ApplyAbsoluteChannels(channels, difference.Channels);
            }

            resolvedEntities.Add(new RewindResolvedEntityState(
                baseline.EntityId,
                isExist,
                baseline.GameObjectRef,
                baseline.RebuildRecipe,
                channels));
        }

        frame = new RewindResolvedFrame(frameId, segment.KeyframeFrameId, resolvedEntities);
        return true;
    }

    /// <summary>
    /// Produces a detached, read-only-oriented view of the data used to
    /// resolve one frame. This is intentionally a diagnostic API: every
    /// channel payload is cloned so Editor and runtime debugging tools can
    /// never mutate historical pages or the manager's live bookkeeping.
    /// </summary>
    public bool TryInspectFrame(long frameId, out RewindFrameInspection inspection)
    {
        var segment = FindSegmentForFrame(frameId);
        if (segment == null || !TryResolveFrame(frameId, out var resolvedFrame))
        {
            inspection = null;
            return false;
        }

        var resolvedByEntityId = new Dictionary<long, RewindResolvedEntityState>(resolvedFrame.Entities.Count);
        for (var i = 0; i < resolvedFrame.Entities.Count; i++)
        {
            var resolved = resolvedFrame.Entities[i];
            resolvedByEntityId.Add(resolved.EntityId, resolved);
        }

        segment.DifferencesByFrame.TryGetValue(frameId, out var frameDifference);
        var entities = new List<RewindEntityFrameInspection>(segment.Baselines.Count);
        foreach (var pair in segment.Baselines)
        {
            var baseline = pair.Value;
            RewindEntityDifference targetDifference = null;
            if (frameDifference != null)
            {
                frameDifference.EntityDifferences.TryGetValue(pair.Key, out targetDifference);
            }

            resolvedByEntityId.TryGetValue(pair.Key, out var resolved);
            var lifecycle = new List<RewindEntityLifecycleChange>();
            for (var lifecycleIndex = 0; lifecycleIndex < segment.LifecycleChanges.Count; lifecycleIndex++)
            {
                var change = segment.LifecycleChanges[lifecycleIndex];
                if (change.EntityId == pair.Key && change.FrameId <= frameId)
                {
                    lifecycle.Add(change);
                }
            }

            segment.ExistenceIntervalsByEntity.TryGetValue(pair.Key, out var existenceIntervals);

            entities.Add(new RewindEntityFrameInspection(
                baseline.EntityId,
                resolved != null && resolved.IsExist,
                baseline.GameObjectRef,
                baseline.RebuildRecipe,
                baseline.Channels,
                targetDifference?.Channels,
                resolved?.Channels,
                lifecycle,
                existenceIntervals));
        }

        inspection = new RewindFrameInspection(
            frameId,
            segment.KeyframeFrameId,
            frameId - segment.KeyframeFrameId,
            entities);
        return true;
    }

    public void DiscardAfter(long frameId)
    {
        for (var segmentIndex = segments.Count - 1; segmentIndex >= 0; segmentIndex--)
        {
            var segment = segments[segmentIndex];
            if (segment.KeyframeFrameId > frameId)
            {
                retainedPayloadBytes -= segment.PayloadBytes;
                segments.RemoveAt(segmentIndex);
                continue;
            }

            var framesToRemove = new List<long>();
            foreach (var pair in segment.DifferencesByFrame)
            {
                if (pair.Key > frameId)
                {
                    framesToRemove.Add(pair.Key);
                }
            }

            for (var i = 0; i < framesToRemove.Count; i++)
            {
                if (segment.DifferencesByFrame.TryGetValue(framesToRemove[i], out var removedFrame))
                {
                    segment.PayloadBytes -= removedFrame.PayloadBytes;
                    retainedPayloadBytes -= removedFrame.PayloadBytes;
                }

                segment.DifferencesByFrame.Remove(framesToRemove[i]);
            }

            segment.LifecycleChanges.RemoveAll(change => change.FrameId > frameId);
            RebuildExistenceIntervals(segment);
            break;
        }
    }

    /// <summary>
    /// Prunes complete leading keyframe segments. The caller receives the
    /// earliest recoverable keyframe after pruning.
    /// </summary>
    public long PruneBefore(long earliestFrameId)
    {
        while (segments.Count > 1 && segments[1].KeyframeFrameId <= earliestFrameId)
        {
            retainedPayloadBytes -= segments[0].PayloadBytes;
            segments.RemoveAt(0);
        }

        return OldestFrameId;
    }

    /// <summary>
    /// Drops the oldest segments until the retained payload fits <paramref name="targetBytes"/>,
    /// keeping at least one segment so rewind still has a usable window. Returns the new oldest
    /// frame id so the caller can keep its own frame list in sync.
    /// </summary>
    public long TrimToBytes(long targetBytes)
    {
        while (segments.Count > 1 && retainedPayloadBytes > targetBytes)
        {
            retainedPayloadBytes -= segments[0].PayloadBytes;
            segments.RemoveAt(0);
        }

        return OldestFrameId;
    }

    private static long MeasureChannels(IReadOnlyList<RewindChannelState> channels)
    {
        if (channels == null)
        {
            return 0L;
        }

        long total = 0L;
        for (var i = 0; i < channels.Count; i++)
        {
            total += channels[i]?.Payload?.LongLength ?? 0L;
        }

        return total;
    }

    private Segment GetActiveSegment()
    {
        if (segments.Count == 0)
        {
            throw new InvalidOperationException("Capture a global keyframe before recording entities or differences.");
        }

        return segments[segments.Count - 1];
    }

    private Segment GetSegmentForFrame(long frameId)
    {
        var segment = FindSegmentForFrame(frameId);
        if (segment == null)
        {
            throw new InvalidOperationException($"No global keyframe segment contains frame {frameId}.");
        }

        return segment;
    }

    private Segment FindSegmentForFrame(long frameId)
    {
        for (var i = segments.Count - 1; i >= 0; i--)
        {
            if (segments[i].KeyframeFrameId <= frameId)
            {
                return segments[i];
            }
        }

        return null;
    }

    /// <summary>
    /// Returns detached lifetime ranges for one entity in a retained keyframe
    /// segment. The ranges make a target frame's IsExist lookup independent of
    /// the number of intermediate lifecycle events.
    /// </summary>
    public bool TryGetExistenceIntervals(long frameId, long entityId, out IReadOnlyList<RewindEntityExistenceInterval> intervals)
    {
        var segment = FindSegmentForFrame(frameId);
        if (segment != null && segment.ExistenceIntervalsByEntity.TryGetValue(entityId, out var stored))
        {
            intervals = new List<RewindEntityExistenceInterval>(stored).AsReadOnly();
            return true;
        }

        intervals = Array.Empty<RewindEntityExistenceInterval>();
        return false;
    }

    private static bool ResolveExistence(Segment segment, long entityId, bool baselineExists, long frameId)
    {
        if (!segment.ExistenceIntervalsByEntity.TryGetValue(entityId, out var intervals))
        {
            return baselineExists;
        }

        for (var i = 0; i < intervals.Count; i++)
        {
            if (intervals[i].Contains(frameId))
            {
                return true;
            }
        }

        return false;
    }

    private static void RebuildExistenceIntervals(Segment segment)
    {
        segment.ExistenceIntervalsByEntity.Clear();
        foreach (var baselinePair in segment.Baselines)
        {
            segment.ExistenceIntervalsByEntity.Add(baselinePair.Key, new List<RewindEntityExistenceInterval>());
        }

        // Capture calls are chronological, but sorting also makes this
        // projection robust for editor-authored test histories.
        segment.LifecycleChanges.Sort((first, second) => first.FrameId.CompareTo(second.FrameId));
        foreach (var baselinePair in segment.Baselines)
        {
            var entityId = baselinePair.Key;
            var intervals = segment.ExistenceIntervalsByEntity[entityId];
            var exists = baselinePair.Value.IsExist;
            var startFrameId = exists ? segment.KeyframeFrameId : -1;
            for (var changeIndex = 0; changeIndex < segment.LifecycleChanges.Count; changeIndex++)
            {
                var change = segment.LifecycleChanges[changeIndex];
                if (change.EntityId != entityId)
                {
                    continue;
                }

                if (change.Kind == RewindEntityLifecycleKind.Created)
                {
                    if (!exists)
                    {
                        exists = true;
                        startFrameId = change.FrameId;
                    }

                    continue;
                }

                if (exists)
                {
                    // Destroyed and Deactivated both become absent on their
                    // recorded frame, so the preceding interval ends at -1.
                    if (change.FrameId > startFrameId)
                    {
                        intervals.Add(new RewindEntityExistenceInterval(startFrameId, change.FrameId - 1));
                    }

                    exists = false;
                    startFrameId = -1;
                }
            }

            if (exists)
            {
                intervals.Add(new RewindEntityExistenceInterval(startFrameId, long.MaxValue));
            }
        }
    }

    private static List<RewindChannelState> CloneChannels(IReadOnlyList<RewindChannelState> channels)
    {
        var clone = new List<RewindChannelState>(channels?.Count ?? 0);
        if (channels == null)
        {
            return clone;
        }

        for (var i = 0; i < channels.Count; i++)
        {
            clone.Add(channels[i].Clone());
        }

        return clone;
    }

    private static void ApplyAbsoluteChannels(List<RewindChannelState> target, IReadOnlyList<RewindChannelState> overrides)
    {
        if (overrides == null)
        {
            return;
        }

        for (var i = 0; i < overrides.Count; i++)
        {
            var replacement = overrides[i];
            var wasReplaced = false;
            for (var channelIndex = 0; channelIndex < target.Count; channelIndex++)
            {
                if (!string.Equals(target[channelIndex].ChannelId, replacement.ChannelId, StringComparison.Ordinal))
                {
                    continue;
                }

                target[channelIndex] = replacement.Clone();
                wasReplaced = true;
                break;
            }

            if (!wasReplaced)
            {
                target.Add(replacement.Clone());
            }
        }
    }
}

public enum RewindEntityLifecycleKind : byte
{
    Created,
    Destroyed,
    Deactivated
}

public readonly struct RewindEntityLifecycleChange
{
    public RewindEntityLifecycleChange(long frameId, long entityId, RewindEntityLifecycleKind kind)
    {
        FrameId = frameId;
        EntityId = entityId;
        Kind = kind;
    }

    public long FrameId { get; }
    public long EntityId { get; }
    public RewindEntityLifecycleKind Kind { get; }
}

/// <summary>Inclusive frame range during which one logical entity exists.</summary>
public readonly struct RewindEntityExistenceInterval
{
    public RewindEntityExistenceInterval(long startFrameId, long endFrameId)
    {
        if (startFrameId < 0 || endFrameId < startFrameId)
        {
            throw new ArgumentOutOfRangeException(nameof(endFrameId));
        }

        StartFrameId = startFrameId;
        EndFrameId = endFrameId;
    }

    public long StartFrameId { get; }
    public long EndFrameId { get; }
    public bool Contains(long frameId) => frameId >= StartFrameId && frameId <= EndFrameId;
}

public sealed class RewindChannelState
{
    public RewindChannelState(string channelId, int version, byte[] payload)
    {
        ChannelId = string.IsNullOrWhiteSpace(channelId) ? throw new ArgumentException("A channel ID is required.", nameof(channelId)) : channelId;
        Version = version;
        Payload = payload == null ? Array.Empty<byte>() : (byte[])payload.Clone();
    }

    public string ChannelId { get; }
    public int Version { get; }
    public byte[] Payload { get; }

    public RewindChannelState Clone() => new(ChannelId, Version, Payload);
}

public sealed class RewindEntitySnapshot
{
    public RewindEntitySnapshot(long entityId, bool isExist, RewindEntity gameObjectRef, RebuildRecipe rebuildRecipe, IReadOnlyList<RewindChannelState> channels)
    {
        EntityId = entityId;
        IsExist = isExist;
        GameObjectRef = gameObjectRef;
        RebuildRecipe = rebuildRecipe;
        Channels = CloneChannelList(channels);
    }

    public long EntityId { get; }
    public bool IsExist { get; internal set; }
    public RewindEntity GameObjectRef { get; }
    public RebuildRecipe RebuildRecipe { get; }
    public IReadOnlyList<RewindChannelState> Channels { get; }

    public RewindEntitySnapshot Clone() => new(EntityId, IsExist, GameObjectRef, RebuildRecipe, Channels);

    private static IReadOnlyList<RewindChannelState> CloneChannelList(IReadOnlyList<RewindChannelState> channels)
    {
        var result = new List<RewindChannelState>(channels?.Count ?? 0);
        if (channels != null)
        {
            for (var i = 0; i < channels.Count; i++) result.Add(channels[i].Clone());
        }

        return result;
    }
}

public sealed class RewindEntityDifference
{
    public RewindEntityDifference(long entityId, IReadOnlyList<RewindChannelState> channels)
    {
        EntityId = entityId;
        Channels = channels == null ? Array.Empty<RewindChannelState>() : CloneChannels(channels);
    }

    public long EntityId { get; }
    public IReadOnlyList<RewindChannelState> Channels { get; }

    public RewindEntityDifference Clone() => new(EntityId, Channels);

    private static IReadOnlyList<RewindChannelState> CloneChannels(IReadOnlyList<RewindChannelState> channels)
    {
        var result = new List<RewindChannelState>(channels.Count);
        for (var i = 0; i < channels.Count; i++) result.Add(channels[i].Clone());
        return result;
    }
}

public sealed class RewindResolvedEntityState
{
    internal RewindResolvedEntityState(long entityId, bool isExist, RewindEntity gameObjectRef, RebuildRecipe rebuildRecipe, IReadOnlyList<RewindChannelState> channels)
    {
        EntityId = entityId;
        IsExist = isExist;
        GameObjectRef = gameObjectRef;
        RebuildRecipe = rebuildRecipe;
        Channels = channels;
    }

    public long EntityId { get; }
    public bool IsExist { get; }
    public RewindEntity GameObjectRef { get; }
    public RebuildRecipe RebuildRecipe { get; }
    public IReadOnlyList<RewindChannelState> Channels { get; }
}

public sealed class RewindResolvedFrame
{
    internal RewindResolvedFrame(long frameId, long keyframeFrameId, IReadOnlyList<RewindResolvedEntityState> entities)
    {
        FrameId = frameId;
        KeyframeFrameId = keyframeFrameId;
        Entities = entities;
    }

    public long FrameId { get; }
    public long KeyframeFrameId { get; }
    public IReadOnlyList<RewindResolvedEntityState> Entities { get; }
}

/// <summary>
/// Detached diagnostic view of a resolved global frame. It contains the
/// keyframe baseline, the exact target-frame override and their resolved
/// result, without exposing mutable timeline storage.
/// </summary>
public sealed class RewindFrameInspection
{
    internal RewindFrameInspection(
        long frameId,
        long keyframeFrameId,
        long segmentOffset,
        IReadOnlyList<RewindEntityFrameInspection> entities)
    {
        FrameId = frameId;
        KeyframeFrameId = keyframeFrameId;
        SegmentOffset = segmentOffset;
        Entities = new List<RewindEntityFrameInspection>(entities).AsReadOnly();
    }

    public long FrameId { get; }
    public long KeyframeFrameId { get; }
    public long SegmentOffset { get; }
    public IReadOnlyList<RewindEntityFrameInspection> Entities { get; }
}

/// <summary>Detached diagnostic data for one entity at one inspected frame.</summary>
public sealed class RewindEntityFrameInspection
{
    internal RewindEntityFrameInspection(
        long entityId,
        bool isExist,
        RewindEntity gameObjectRef,
        RebuildRecipe rebuildRecipe,
        IReadOnlyList<RewindChannelState> baselineChannels,
        IReadOnlyList<RewindChannelState> targetDifferenceChannels,
        IReadOnlyList<RewindChannelState> resolvedChannels,
        IReadOnlyList<RewindEntityLifecycleChange> lifecycleChanges,
        IReadOnlyList<RewindEntityExistenceInterval> existenceIntervals)
    {
        EntityId = entityId;
        IsExist = isExist;
        GameObjectRef = gameObjectRef;
        RebuildRecipe = rebuildRecipe;
        BaselineChannels = CloneChannels(baselineChannels);
        TargetDifferenceChannels = CloneChannels(targetDifferenceChannels);
        ResolvedChannels = CloneChannels(resolvedChannels);
        LifecycleChanges = new List<RewindEntityLifecycleChange>(lifecycleChanges).AsReadOnly();
        ExistenceIntervals = new List<RewindEntityExistenceInterval>(existenceIntervals ?? Array.Empty<RewindEntityExistenceInterval>()).AsReadOnly();
    }

    public long EntityId { get; }
    public bool IsExist { get; }
    public RewindEntity GameObjectRef { get; }
    public RebuildRecipe RebuildRecipe { get; }
    public IReadOnlyList<RewindChannelState> BaselineChannels { get; }
    public IReadOnlyList<RewindChannelState> TargetDifferenceChannels { get; }
    public IReadOnlyList<RewindChannelState> ResolvedChannels { get; }
    public IReadOnlyList<RewindEntityLifecycleChange> LifecycleChanges { get; }
    public IReadOnlyList<RewindEntityExistenceInterval> ExistenceIntervals { get; }

    private static IReadOnlyList<RewindChannelState> CloneChannels(IReadOnlyList<RewindChannelState> channels)
    {
        var clone = new List<RewindChannelState>(channels?.Count ?? 0);
        if (channels != null)
        {
            for (var i = 0; i < channels.Count; i++)
            {
                clone.Add(channels[i].Clone());
            }
        }

        return clone.AsReadOnly();
    }
}
