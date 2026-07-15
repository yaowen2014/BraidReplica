using System;
using System.Collections.Generic;

/// <summary>
/// Shared frame context supplied by <see cref="TimeRewindManager"/>.
/// Frame identifiers describe simulation snapshots, not render frames or wall-clock time.
/// </summary>
public static class RewindTimelineFrameContext
{
    public static long CaptureFrameId { get; private set; } = -1;
    public static long RestoreFrameId { get; private set; } = -1;

    public static void BeginCapture(long frameId)
    {
        CaptureFrameId = frameId;
    }

    public static void BeginRestore(long frameId)
    {
        RestoreFrameId = frameId;
    }
}

public sealed class RewindBuffer<T>
{
    private struct TimelineSample
    {
        public long FrameId;
        public T State;
    }

    private readonly int capacity;
    private readonly List<TimelineSample> items;
    private int currentIndex = -1;

    public RewindBuffer(int capacity)
    {
        if (capacity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(capacity));
        }

        this.capacity = capacity;
        items = new List<TimelineSample>(capacity);
    }

    public int Count => items.Count;
    public int Capacity => capacity;
    public int CurrentIndex => currentIndex;
    public bool CanStepBackward => currentIndex > 0;
    public bool CanStepForward => currentIndex >= 0 && currentIndex < items.Count - 1;

    public void Clear()
    {
        items.Clear();
        currentIndex = -1;
    }

    public void Push(in T item)
    {
        var frameId = RewindTimelineFrameContext.CaptureFrameId;
        if (frameId < 0)
        {
            throw new InvalidOperationException("Rewind snapshots must be captured with a global timeline FrameId.");
        }

        if (CanStepForward)
        {
            items.RemoveRange(currentIndex + 1, items.Count - currentIndex - 1);
        }

        items.Add(new TimelineSample
        {
            FrameId = frameId,
            State = item
        });
        if (items.Count > capacity)
        {
            items.RemoveAt(0);
        }

        currentIndex = items.Count - 1;
    }

    public bool TryStepBackward(out T item)
    {
        return TryRestoreCurrentTimelineFrame(out item);
    }

    public bool TryStepForward(out T item)
    {
        return TryRestoreCurrentTimelineFrame(out item);
    }

    private bool TryRestoreCurrentTimelineFrame(out T item)
    {
        var frameId = RewindTimelineFrameContext.RestoreFrameId;
        if (frameId < 0)
        {
            item = default;
            return false;
        }

        for (var i = items.Count - 1; i >= 0; i--)
        {
            if (items[i].FrameId != frameId)
            {
                continue;
            }

            currentIndex = i;
            item = items[i].State;
            return true;
        }

        // Runtime-created objects do not have snapshots before their birth frame.
        // Keep their cursor outside the active timeline until their first FrameId arrives.
        currentIndex = -1;
        item = default;
        return false;
    }
}
