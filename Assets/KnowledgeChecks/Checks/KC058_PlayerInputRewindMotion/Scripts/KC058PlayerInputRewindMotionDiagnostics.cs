using UnityEngine;

[DisallowMultipleComponent]
public sealed class KC058PlayerInputRewindMotionDiagnostics : MonoBehaviour
{
    [SerializeField] private PlayerController player;
    [SerializeField] private Rigidbody2D playerBody;
    [SerializeField, Min(0f)] private float settleDuration = 0.35f;
    [SerializeField, Min(0f)] private float speedTolerance = 0.05f;

    private bool isObserving;
    private float observationStartedAt;
    private string phaseName;

    public string Summary { get; private set; } = "Ready. Use simulated input, release it, then start an observation phase.";

    public void Configure(PlayerController controller, Rigidbody2D body)
    {
        player = controller;
        playerBody = body;
    }

    public void BeginNoInputObservation(string phase)
    {
        phaseName = phase;
        observationStartedAt = Time.time;
        isObserving = true;
        Summary = $"{phaseName}: observing released-input motion.";
    }

    private void FixedUpdate()
    {
        if (!isObserving || player == null || playerBody == null)
        {
            return;
        }

        if (player.HasActiveHorizontalInput)
        {
            Fail("仍检测到水平输入，当前结果无效。");
            return;
        }

        if (Time.time - observationStartedAt < settleDuration)
        {
            return;
        }

        var isStopped = Mathf.Abs(player.PlayerDrivenHorizontalSpeed) <= speedTolerance &&
                        Mathf.Abs(playerBody.linearVelocity.x) <= speedTolerance &&
                        Mathf.Abs(player.AnimationHorizontalSpeed) <= speedTolerance;
        if (isStopped)
        {
            isObserving = false;
            Summary = $"PASS: {phaseName} 后无输入，主动 X 速度和跑步动画均已停止。";
            return;
        }

        Fail($"无输入后仍有运动：cache={player.PlayerDrivenHorizontalSpeed:F3}, " +
             $"bodyX={playerBody.linearVelocity.x:F3}, animation={player.AnimationHorizontalSpeed:F3}。");
    }

    private void OnGUI()
    {
        GUI.Box(new Rect(16f, 16f, 1000f, 74f), "KC058 - Player Input Release and Rewind Motion");
        GUI.Label(new Rect(30f, 45f, 970f, 22f), Summary);
    }

    private void Fail(string message)
    {
        isObserving = false;
        Summary = "FAIL: " + phaseName + " - " + message;
        Debug.LogError("KC058: " + Summary, this);
    }
}
