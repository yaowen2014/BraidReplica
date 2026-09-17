/// <summary>
/// Shared global frame context supplied by <see cref="TimeRewindManager"/>.
/// Frame identifiers describe simulation snapshots, not render frames or
/// wall-clock time.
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
