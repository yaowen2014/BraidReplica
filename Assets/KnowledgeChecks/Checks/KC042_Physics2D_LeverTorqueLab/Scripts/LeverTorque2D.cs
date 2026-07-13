using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
public sealed class LeverTorque2D : MonoBehaviour
{
    [Header("Scene References")]
    [SerializeField] private Rigidbody2D leverBody;
    [SerializeField] private Transform pivot;
    [SerializeField] private Transform rightForcePoint;
    [SerializeField] private Camera sceneCamera;
    [SerializeField] private TextMesh statusLabel;

    [Header("Force Settings")]
    [SerializeField, Min(0.1f)] private float downwardForce = 22f;
    [SerializeField, Min(0.1f)] private float pointerRadius = 0.8f;
    [SerializeField, Min(0.1f)] private float raisedHeightThreshold = 0.35f;

    private float initialRotation;
    private Vector2 initialPosition;
    private bool wasRaised;

    private void Awake()
    {
        ResolveReferences();
        if (leverBody == null)
        {
            enabled = false;
            return;
        }

        initialPosition = leverBody.position;
        initialRotation = leverBody.rotation;
        UpdateStatus(false);
    }

    private void Update()
    {
        if (Keyboard.current != null && Keyboard.current.rKey.isPressed)
        {
            ResetLever();
        }

        UpdateStatus(IsApplyingInput());
    }

    private void FixedUpdate()
    {
        if (IsApplyingInput())
        {
            ApplyDownwardForce();
        }
    }

    [ContextMenu("Apply Downward Force")]
    public void ApplyDownwardForce()
    {
        if (leverBody == null || rightForcePoint == null)
        {
            return;
        }

        leverBody.AddForceAtPosition(Vector2.down * downwardForce, rightForcePoint.position, ForceMode2D.Force);
    }

    [ContextMenu("Reset Lever")]
    public void ResetLever()
    {
        if (leverBody == null)
        {
            return;
        }

        leverBody.position = initialPosition;
        leverBody.rotation = initialRotation;
        leverBody.linearVelocity = Vector2.zero;
        leverBody.angularVelocity = 0f;
        leverBody.transform.SetPositionAndRotation(initialPosition, Quaternion.Euler(0f, 0f, initialRotation));
        leverBody.Sleep();
        Physics2D.SyncTransforms();
        wasRaised = false;
        UpdateStatus(false);
    }

    private bool IsApplyingInput()
    {
        if (Keyboard.current != null && Keyboard.current.spaceKey.isPressed)
        {
            return true;
        }

        if (Mouse.current == null || !Mouse.current.leftButton.isPressed || sceneCamera == null || rightForcePoint == null)
        {
            return false;
        }

        var screenPosition = Mouse.current.position.ReadValue();
        var pointerPosition = sceneCamera.ScreenToWorldPoint(screenPosition);
        return Vector2.Distance(pointerPosition, rightForcePoint.position) <= pointerRadius;
    }

    private void UpdateStatus(bool applyingForce)
    {
        if (statusLabel == null || leverBody == null || pivot == null)
        {
            return;
        }

        var leftEndIsRaised = leverBody.transform.TransformPoint(Vector3.left * rightForcePoint.localPosition.x).y
            > pivot.position.y + raisedHeightThreshold;

        wasRaised |= leftEndIsRaised;
        if (applyingForce)
        {
            statusLabel.text = "Applying downward force on the right end";
        }
        else if (wasRaised)
        {
            statusLabel.text = "Success: the left end is raised by torque";
        }
        else
        {
            statusLabel.text = "Ready: apply force to the highlighted right end";
        }
    }

    private void ResolveReferences()
    {
        leverBody ??= GetComponent<Rigidbody2D>();
        sceneCamera ??= Camera.main;
    }
}
