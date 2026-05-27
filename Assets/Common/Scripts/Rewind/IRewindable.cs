public interface IRewindable
{
    void CaptureSnapshot();
    void StepBackward();
    void OnRewindStart();
    void OnRewindEnd();
}
