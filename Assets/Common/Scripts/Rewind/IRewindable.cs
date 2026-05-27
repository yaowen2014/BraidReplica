public interface IRewindable
{
    void CaptureSnapshot();
    void StepBackward();
    void StepForward();
    void OnRewindStart();
    void OnRewindEnd();
}
