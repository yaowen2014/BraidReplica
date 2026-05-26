using UnityEngine;

[DefaultExecutionOrder(1000)]
[DisallowMultipleComponent]
public sealed class KC002MovementTraceEmitter : MonoBehaviour
{
    private const float MinMoveDistance = 0.001f;

    private Vector3 lastPosition;
    private bool hasLastPosition;

    private void OnEnable()
    {
        lastPosition = transform.position;
        hasLastPosition = true;
    }

    private void OnDisable()
    {
        hasLastPosition = false;
    }

    private void LateUpdate()
    {
        var currentPosition = transform.position;

        if (!hasLastPosition)
        {
            lastPosition = currentPosition;
            hasLastPosition = true;
            return;
        }

        if (!KC002MovementTraceDebug.IsEnabled)
        {
            lastPosition = currentPosition;
            return;
        }

        if ((currentPosition - lastPosition).sqrMagnitude < MinMoveDistance * MinMoveDistance)
        {
            return;
        }

        var manager = TimeRewindManager.Instance;
        var color = manager != null && manager.IsRewinding ? Color.green : Color.red;
        KC002MovementTraceDebug.Record(currentPosition, color);
        lastPosition = currentPosition;
    }
}
