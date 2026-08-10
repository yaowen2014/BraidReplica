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
    private int groundedSamples;
    private int airborneSamples;
    private int groundStepTraversalCountAtReset;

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
        groundedSamples = 0;
        airborneSamples = 0;
        groundStepTraversalCountAtReset = player != null ? player.GroundStepTraversalCount : 0;
    }

    public string GetSummary()
    {
        var totalSamples = groundedSamples + airborneSamples;
        var groundedRatio = totalSamples == 0 ? 0f : (float)groundedSamples / totalSamples;
        var stepTraversals = player != null
            ? player.GroundStepTraversalCount - groundStepTraversalCountAtReset
            : 0;
        return $"grounded={groundedRatio:P0}, steps={stepTraversals}, max |ΔY|={maxFrameVerticalDisplacement:F3}, max |Vy|={maxVerticalSpeed:F3}";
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

        previousY = playerBody.position.y;
        hasPreviousY = true;
    }

    private void OnGUI()
    {
        GUI.Box(new Rect(16f, 16f, 710f, 82f), "KC050 - Player Slope Traversal");
        GUI.Label(new Rect(30f, 42f, 680f, 22f), "Hold A/D or ←/→: cross the 10.893° and 25° ramps in both directions.");
        GUI.Label(new Rect(30f, 66f, 580f, 22f), GetSummary());
    }
}
