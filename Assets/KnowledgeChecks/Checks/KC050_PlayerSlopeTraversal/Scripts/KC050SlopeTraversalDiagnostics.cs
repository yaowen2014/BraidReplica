using UnityEngine;

[DisallowMultipleComponent]
public sealed class KC050SlopeTraversalDiagnostics : MonoBehaviour
{
    [SerializeField] private PlayerController player;
    [SerializeField] private Rigidbody2D playerBody;
    [SerializeField] private float stationarySpeedThreshold = 0.05f;

    private float previousY;
    private bool hasPreviousY;
    private float maxFrameVerticalDisplacement;
    private float maxVerticalSpeed;
    private float stationaryGroundedDuration;
    private float maxStationaryHorizontalDrift;
    private int groundedSamples;
    private int airborneSamples;
    private int groundStepTraversalCountAtReset;
    private bool isTrackingStationaryPosition;
    private float stationaryStartX;

    public void Configure(PlayerController controller, Rigidbody2D body)
    {
        player = controller;
        playerBody = body;
        ResetMetrics();
    }

    public void ResetMetrics()
    {
        hasPreviousY = false;
        maxFrameVerticalDisplacement = 0f;
        maxVerticalSpeed = 0f;
        stationaryGroundedDuration = 0f;
        maxStationaryHorizontalDrift = 0f;
        groundedSamples = 0;
        airborneSamples = 0;
        groundStepTraversalCountAtReset = player != null ? player.GroundStepTraversalCount : 0;
        isTrackingStationaryPosition = false;
        stationaryStartX = 0f;
    }

    public string GetSummary()
    {
        var totalSamples = groundedSamples + airborneSamples;
        var groundedRatio = totalSamples == 0 ? 0f : (float)groundedSamples / totalSamples;
        var stepTraversals = player != null
            ? player.GroundStepTraversalCount - groundStepTraversalCountAtReset
            : 0;
        return $"grounded={groundedRatio:P0}, steps={stepTraversals}, idle={stationaryGroundedDuration:F1}s, " +
               $"idle |ΔX|={maxStationaryHorizontalDrift:F3}, max |ΔY|={maxFrameVerticalDisplacement:F3}, max |Vy|={maxVerticalSpeed:F3}";
    }

    private void FixedUpdate()
    {
        if (playerBody == null || player == null)
        {
            return;
        }

        if (player.HasGroundMovementSupport)
        {
            groundedSamples++;
        }
        else
        {
            airborneSamples++;
        }

        if (hasPreviousY && Mathf.Abs(playerBody.linearVelocity.x) > stationarySpeedThreshold)
        {
            maxFrameVerticalDisplacement = Mathf.Max(
                maxFrameVerticalDisplacement,
                Mathf.Abs(playerBody.position.y - previousY));
            maxVerticalSpeed = Mathf.Max(maxVerticalSpeed, Mathf.Abs(playerBody.linearVelocity.y));
        }

        var isStationaryOnGround = player.HasGroundMovementSupport &&
                                   Mathf.Abs(playerBody.linearVelocity.x) <= stationarySpeedThreshold &&
                                   Mathf.Abs(playerBody.linearVelocity.y) <= stationarySpeedThreshold;
        if (isStationaryOnGround)
        {
            if (!isTrackingStationaryPosition)
            {
                isTrackingStationaryPosition = true;
                stationaryStartX = playerBody.position.x;
            }

            stationaryGroundedDuration += Time.fixedDeltaTime;
            maxStationaryHorizontalDrift = Mathf.Max(
                maxStationaryHorizontalDrift,
                Mathf.Abs(playerBody.position.x - stationaryStartX));
        }
        else
        {
            isTrackingStationaryPosition = false;
        }

        previousY = playerBody.position.y;
        hasPreviousY = true;
    }

    private void OnGUI()
    {
        GUI.Box(new Rect(16f, 16f, 850f, 82f), "KC050 - Player Slope Traversal");
        GUI.Label(new Rect(30f, 42f, 820f, 22f), "Hold A/D or ←/→ to traverse. Release input on a slope or platform edge to check idle drift.");
        GUI.Label(new Rect(30f, 66f, 580f, 22f), GetSummary());
    }
}
