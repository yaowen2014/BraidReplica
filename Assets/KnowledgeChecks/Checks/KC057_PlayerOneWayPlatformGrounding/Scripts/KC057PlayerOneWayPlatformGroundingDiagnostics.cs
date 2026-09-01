using UnityEngine;

[DisallowMultipleComponent]
public sealed class KC057PlayerOneWayPlatformGroundingDiagnostics : MonoBehaviour
{
    [SerializeField] private PlayerController player;
    [SerializeField] private Rigidbody2D playerBody;
    [SerializeField] private Collider2D playerCollider;
    [SerializeField] private EdgeCollider2D oneWayPlatformEdge;
    [SerializeField, Min(0f)] private float launchVelocityY = 9.5f;
    [SerializeField] private float traversalVelocityX = 0.5f;

    // EdgeCollider2D contact separation leaves the capsule fractionally below the
    // mathematical edge, so use a small tolerance for the final landing sample.
    private const float SurfaceClearance = 0.05f;
    private const float LandingVelocityTolerance = 0.1f;
    private const float SpawnGroundingTimeout = 2f;

    private static readonly int GroundedHash = Animator.StringToHash("Grounded");

    private bool launched;
    private bool overlappedPlatformFromBelow;
    private bool finished;
    private bool passed;
    private string failure;
    private float launchTime;
    private Animator playerAnimator;
    private float defaultGravityScale;

    public string Summary { get; private set; } = "Waiting to launch the player.";

    public void Configure(
        PlayerController controller,
        Rigidbody2D body,
        Collider2D collider,
        EdgeCollider2D platformEdge)
    {
        player = controller;
        playerBody = body;
        playerCollider = collider;
        oneWayPlatformEdge = platformEdge;
        playerAnimator = controller != null ? controller.GetComponent<Animator>() : null;
        defaultGravityScale = body != null ? body.gravityScale : 0f;
    }

    private System.Collections.IEnumerator Start()
    {
        var deadline = Time.time + SpawnGroundingTimeout;
        while (player != null && !player.IsGrounded && Time.time < deadline)
        {
            yield return new WaitForFixedUpdate();
        }

        if (player == null || playerBody == null || !player.IsGrounded)
        {
            Fail("玩家未能在出生位置落到 SafetyGround，无法开始直接起跳验证。");
            yield break;
        }

        Launch();
    }

    private void FixedUpdate()
    {
        if (!launched || finished || player == null || playerBody == null || playerCollider == null || oneWayPlatformEdge == null)
        {
            return;
        }

        var surfaceY = GetSurfaceY();
        var bounds = playerCollider.bounds;
        var overlapsPlatformFromBelow = bounds.min.y < surfaceY - SurfaceClearance &&
                                       bounds.max.y > surfaceY + SurfaceClearance;
        if (overlapsPlatformFromBelow)
        {
            overlappedPlatformFromBelow = true;
            if (player.IsGrounded)
            {
                Fail("玩家下边界仍在单向平台下方时提前获得了地面移动支撑。");
                return;
            }

            if (playerAnimator != null && playerAnimator.GetBool(GroundedHash))
            {
                Fail("玩家下边界仍在单向平台下方时 Animator Grounded 提前为 True。");
                return;
            }

            if (playerBody.gravityScale < defaultGravityScale - 0.001f)
            {
                Fail("玩家下边界仍在单向平台下方时重力被提前冻结。");
                return;
            }

            // Drive lateral movement through the sensitive overlap window. This is
            // the movement that previously made a premature Walking state visible.
            playerBody.linearVelocity = new Vector2(traversalVelocityX, playerBody.linearVelocity.y);
        }

        var hasLandedOnTop = Time.time - launchTime > 0.25f &&
                              player.IsGrounded &&
                              bounds.min.y >= surfaceY - SurfaceClearance &&
                              Mathf.Abs(playerBody.linearVelocity.y) <= LandingVelocityTolerance;
        if (hasLandedOnTop)
        {
            finished = true;
            passed = overlappedPlatformFromBelow;
            Summary = passed
                ? "PASS: 穿越期间保持 Airborne，落到平台上方后才获得地面支撑。"
                : "FAIL: 本次发射未覆盖从平台下方穿越的接触窗口。";
            if (!passed)
            {
                Debug.LogError("KC057: " + Summary, this);
            }

            return;
        }

        if (Time.time - launchTime > 6f)
        {
            Fail("玩家未在限定时间内落到单向平台上方。");
            return;
        }

        Summary = overlappedPlatformFromBelow
            ? "Player 正从单向平台下方穿越：应保持 Airborne。"
            : "Player 正在上升，等待进入单向平台的下方接触窗口。";
    }

    private void OnGUI()
    {
        GUI.Box(new Rect(16f, 16f, 980f, 76f), "KC057 - Player One-Way Platform Grounding");
        GUI.Label(new Rect(30f, 45f, 950f, 22f), Summary);
    }

    private void Launch()
    {
        if (playerBody == null)
        {
            Fail("缺少玩家 Rigidbody2D，无法执行验证。");
            return;
        }

        playerBody.linearVelocity = new Vector2(traversalVelocityX, launchVelocityY);
        playerBody.WakeUp();
        launched = true;
        launchTime = Time.time;
    }

    private float GetSurfaceY()
    {
        var points = oneWayPlatformEdge.points;
        var surfaceY = float.NegativeInfinity;
        foreach (var point in points)
        {
            surfaceY = Mathf.Max(surfaceY, oneWayPlatformEdge.transform.TransformPoint(point + oneWayPlatformEdge.offset).y);
        }

        return surfaceY;
    }

    private void Fail(string message)
    {
        finished = true;
        failure = message;
        Summary = "FAIL: " + failure;
        Debug.LogError("KC057: " + failure, this);
    }
}
