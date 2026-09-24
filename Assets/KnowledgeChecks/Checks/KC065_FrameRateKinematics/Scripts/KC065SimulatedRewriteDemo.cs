using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// KC065 附加场景：用与游戏业务无关的朴素逻辑，单独证明
/// 「每个固定步重复写 `Rigidbody2D.simulated = true`」会削掉位移。
///
/// 两个刚体完全对等：同样每步写线性速度 3.4、同样开启插值 `Interpolate`、同样的碰撞体与渲染器、
/// 同样静止在各自的地面上。唯一差别：
///
/// - 下 lane（A，朴素写法）：**每个固定步都写** `simulated = true`；
/// - 上 lane（B，边沿写法）：**只在值与当前不同时写**（因此实际上从不写）。
///
/// 预期（60 FPS）：A 的每秒位移约为 B 的 58%。相机跟随 B，因此 A 会肉眼可见地落在后面。
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(1000)]
public sealed class KC065SimulatedRewriteDemo : MonoBehaviour
{
    [SerializeField] private Rigidbody2D naiveBody;
    [SerializeField] private Rigidbody2D guardedBody;
    [SerializeField] private Camera demoCamera;
    [SerializeField] private float speed = 3.4f;
    [SerializeField] private float requiredSpeedRatio = 0.8f;

    private bool running;
    private float startRealTime;
    private float naiveStartX;
    private float guardedStartX;
    private float naivePerSecond;
    private float guardedPerSecond;
    private int appliedFrameRate = -1;
    private float measuredFps;
    private int fpsFrames;
    private float fpsWindowStart;
    private readonly StringBuilder hud = new StringBuilder(512);

    public bool IsRunning => running;
    public float NaivePerSecond => naivePerSecond;
    public float GuardedPerSecond => guardedPerSecond;

    public void Configure(Rigidbody2D naive, Rigidbody2D guarded, Camera sceneCamera, Vector2 naiveStart, Vector2 guardedStart)
    {
        naiveBody = naive;
        guardedBody = guarded;
        demoCamera = sceneCamera;
        naiveStartPosition = naiveStart;
        guardedStartPosition = guardedStart;
        ResetDemo();
    }

    private Vector2 naiveStartPosition = new Vector2(-7f, 0.45f);
    private Vector2 guardedStartPosition = new Vector2(-7f, 5.45f);

    public string GetReport()
    {
        var ratio = guardedPerSecond > 0.001f ? naivePerSecond / guardedPerSecond : 0f;
        var verdict = !running
            ? "未运行"
            : IsLowFrameRateCondition
                ? (IsFailureReproduced() ? "PASS(已复现差异)" : "FAIL(未见差异)")
                : "高帧率档：差异收窄（预期，不计入判定）";
        return string.Format(
            "A(每步写 simulated)={0:F3} 单位/秒  B(仅在变化时写)={1:F3} 单位/秒  比值={2:P0}  判定={3}",
            naivePerSecond,
            guardedPerSecond,
            ratio,
            verdict);
    }

    public bool IsFailureReproduced()
    {
        return running &&
               guardedPerSecond > 0.001f &&
               naivePerSecond <= guardedPerSecond * requiredSpeedRatio;
    }

    /// <summary>只有低帧率档（&lt;80 FPS）才要求复现明显差异；高帧率档差异收窄属预期。</summary>
    public bool IsLowFrameRateCondition => measuredFps > 0f && measuredFps < 80f;

    public void StartDemo(int targetFrameRate)
    {
        ResetDemo();
        appliedFrameRate = targetFrameRate;
        Application.targetFrameRate = targetFrameRate;
        running = true;
        startRealTime = Time.unscaledTime;
        naiveStartX = naiveBody != null ? naiveBody.position.x : 0f;
        guardedStartX = guardedBody != null ? guardedBody.position.x : 0f;
    }

    public void ResetDemo()
    {
        running = false;
        naivePerSecond = 0f;
        guardedPerSecond = 0f;
        PlaceBody(naiveBody, naiveStartPosition, true);
        PlaceBody(guardedBody, guardedStartPosition, true);
    }

    private static void PlaceBody(Rigidbody2D body, Vector2 position, bool interpolate)
    {
        if (body == null)
        {
            return;
        }

        body.position = position;
        body.transform.position = new Vector3(position.x, position.y, 0f);
        body.linearVelocity = Vector2.zero;
        body.angularVelocity = 0f;
        body.interpolation = interpolate ? RigidbodyInterpolation2D.Interpolate : RigidbodyInterpolation2D.None;
        Physics2D.SyncTransforms();
    }

    private void Update()
    {
        var keyboard = Keyboard.current;
        if (keyboard != null)
        {
            if (keyboard.digit1Key.wasPressedThisFrame)
            {
                StartDemo(60);
            }
            else if (keyboard.digit2Key.wasPressedThisFrame)
            {
                StartDemo(-1);
            }
            else if (keyboard.digit0Key.wasPressedThisFrame)
            {
                ResetDemo();
            }
        }

        if (!running)
        {
            return;
        }

        var elapsed = Time.unscaledTime - startRealTime;
        CountFps();
        if (elapsed < 0.1f)
        {
            return;
        }

        naivePerSecond = ((naiveBody != null ? naiveBody.position.x : 0f) - naiveStartX) / elapsed;
        guardedPerSecond = ((guardedBody != null ? guardedBody.position.x : 0f) - guardedStartX) / elapsed;
    }

    private void CountFps()
    {
        fpsFrames++;
        var now = Time.unscaledTime;
        if (fpsWindowStart <= 0f)
        {
            fpsWindowStart = now;
            return;
        }

        var window = now - fpsWindowStart;
        if (window < 1f)
        {
            return;
        }

        measuredFps = fpsFrames / window;
        fpsFrames = 0;
        fpsWindowStart = now;
    }

    private void FixedUpdate()
    {
        if (naiveBody != null)
        {
            naiveBody.linearVelocity = new Vector2(speed, 0f);
            // 朴素写法：值没变也写。
            naiveBody.simulated = true;
        }

        if (guardedBody != null)
        {
            guardedBody.linearVelocity = new Vector2(speed, 0f);
            // 边沿写法：只在值不同时写（本场景里因此从不写）。
            if (guardedBody.simulated != true)
            {
                guardedBody.simulated = true;
            }
        }
    }

    private void LateUpdate()
    {
        if (demoCamera == null || guardedBody == null)
        {
            return;
        }

        // 跟随 B（正确写法的一侧），A 的落后会直接暴露在画面里。
        var position = demoCamera.transform.position;
        demoCamera.transform.position = new Vector3(guardedBody.position.x, position.y, position.z);
    }

    private void OnGUI()
    {
        hud.Clear();
        hud.AppendLine("KC065 - simulated 反复赋值对照（与游戏业务无关的朴素两体）");
        hud.AppendLine("1 = 开始（锁 60 FPS）   2 = 开始（不限帧）   0 = 复位");
        hud.AppendLine(string.Format("targetFrameRate={0}   实测FPS={1:F1}   插值=Interpolate", appliedFrameRate, measuredFps));
        hud.AppendLine("A（下）每固定步写 simulated = true；B（上）仅在值不同时写");
        hud.AppendLine(GetReport());
        GUI.Box(new Rect(16f, 16f, 760f, 116f), string.Empty);
        GUI.Label(new Rect(28f, 26f, 740f, 100f), hud.ToString());
    }
}
