using UnityEngine;

public sealed class IgnoreTimeRewind : MonoBehaviour
{
    private void Awake()
    {
        EnsureVisualComponent();
        SyncLinkedObjects();
    }

    private void OnEnable()
    {
        EnsureVisualComponent();
        SyncLinkedObjects();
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
        SyncLinkedObjects();
    }

    private void OnValidate()
    {
        EnsureVisualComponent();
        SyncLinkedObjects();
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

    private void SyncLinkedObjects()
    {
        IgnoreTimeRewindInheritanceUtility.ApplyForLinkedObjects(this);
    }
}
