public interface IRewindable
{
    void CaptureSnapshot();
    void StepBackward();
    void StepForward();
    void OnRewindStart();
    void OnRewindEnd();
}

/// <summary>
/// Optional restore ordering for state that determines whether other rewindables
/// exist in the target timeline frame. Lower values restore first.
/// </summary>
public interface IRewindRestorePriority
{
    int RestorePriority { get; }
}
