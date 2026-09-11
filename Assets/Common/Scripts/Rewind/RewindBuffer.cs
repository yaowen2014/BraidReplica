using System;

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
    // A 128-sample page keeps first-use allocations small for runtime-created
    // rewindables (especially projectiles), while still providing O(1) access
    // to any logical slot in the bounded ring buffer.
    private const int SamplesPerPage = 128;

    private struct TimelineSample
    {
        public long FrameId;
        public T State;
    }

    private readonly int capacity;
    private readonly TimelineSample[][] pages;
    private int head;
    private int count;
    private int currentIndex = -1;

    public RewindBuffer(int capacity)
    {
        if (capacity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(capacity));
        }

        this.capacity = capacity;
        pages = new TimelineSample[(capacity + SamplesPerPage - 1) / SamplesPerPage][];
    }

    public int Count => count;
    public int Capacity => capacity;
    public int CurrentIndex => currentIndex;
    public bool CanStepBackward => currentIndex > 0;
    public bool CanStepForward => currentIndex >= 0 && currentIndex < count - 1;

    public void Clear()
    {
        head = 0;
        count = 0;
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
            count = currentIndex + 1;
        }

        var physicalIndex = (head + count) % capacity;
        if (count == capacity)
        {
            physicalIndex = head;
            head = (head + 1) % capacity;
        }
        else
        {
            count++;
        }

        SetSample(physicalIndex, new TimelineSample
        {
            FrameId = frameId,
            State = item
        });

        currentIndex = count - 1;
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

        for (var i = count - 1; i >= 0; i--)
        {
            var sample = GetSample(i);
            if (sample.FrameId != frameId)
            {
                continue;
            }

            currentIndex = i;
            item = sample.State;
            return true;
        }

        // Runtime-created objects do not have snapshots before their birth frame.
        // Keep their cursor outside the active timeline until their first FrameId arrives.
        currentIndex = -1;
        item = default;
        return false;
    }

    private TimelineSample GetSample(int logicalIndex)
    {
        var physicalIndex = (head + logicalIndex) % capacity;
        var pageIndex = physicalIndex / SamplesPerPage;
        return pages[pageIndex][physicalIndex % SamplesPerPage];
    }

    private void SetSample(int physicalIndex, in TimelineSample sample)
    {
        var pageIndex = physicalIndex / SamplesPerPage;
        var page = pages[pageIndex];
        if (page == null)
        {
            page = new TimelineSample[SamplesPerPage];
            pages[pageIndex] = page;
        }

        page[physicalIndex % SamplesPerPage] = sample;
    }
}
