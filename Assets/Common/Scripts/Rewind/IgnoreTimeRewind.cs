using UnityEngine;

public sealed class IgnoreTimeRewind : MonoBehaviour
{
    private void Awake()
    {
        EnsureVisualComponent();
    }

    private void OnEnable()
    {
        EnsureVisualComponent();
    }

    private void OnDisable()
    {
        var visual = GetComponent<IgnoreTimeRewindVisual>();
        if (visual == null)
        {
            return;
        }

        visual.RestoreOriginalColorsImmediate();
    }

    private void Reset()
    {
        EnsureVisualComponent();
    }

    private void OnValidate()
    {
        EnsureVisualComponent();
    }

    private void EnsureVisualComponent()
    {
        var visual = GetComponent<IgnoreTimeRewindVisual>();
        if (visual != null)
        {
            visual.enabled = true;
            return;
        }

        gameObject.AddComponent<IgnoreTimeRewindVisual>();
    }
}
