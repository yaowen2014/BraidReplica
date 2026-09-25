using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// KC066（只验算术）：kinematic 探针 + 自写积分器，验证"局部时钟场"三条式子
///   dτ = f·dt；dx = v_proper·f·dt；dv_proper = g·f·dt
/// 位移仍由 Rigidbody2D 承担（kinematic），但不由物理解算，因此探针自己是唯一的运动权威。
///
/// 关键点：三条式子合起来等价于"在固有时间 τ 里做标准的抛物运动"，
/// 所以本脚本按 τ 推进并用梯形法积分——对常加速度精确，残差只来自浮点误差。
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody2D))]
public sealed class KC066TimeDilationProbe : MonoBehaviour
{
    private const float ProbeHeight = 1f;

    [SerializeField] private TimeDilationRingField field;
    [SerializeField, Min(0.1f)] private float properSpeedX = 6f;
    [SerializeField, Min(0f)] private float gravity = 9.81f;
    [SerializeField, Min(0.05f)] private float probeSize = 0.35f;
    [SerializeField] private int startPreset;

    private static readonly string[] PresetNames = { "环外起点（穿过整环）", "环边缘起点", "环心起点（最慢处）" };

    private Rigidbody2D body;
    private SpriteRenderer spriteRenderer;
    private Vector2 startPosition;
    private Vector2 position;
    private Vector2 properVelocity;
    private float properTime;
    private float worldTime;
    private float factor = 1f;
    private bool wasInside;
    private readonly StringBuilder hud = new StringBuilder();
    private string cachedHud = string.Empty;
    private string lastCrossingSummary = "<尚未完成一次穿越>";

    public string PresetName => PresetNames[Mathf.Clamp(startPreset, 0, PresetNames.Length - 1)];
    public Vector2 Position => position;
    public Vector2 StartPosition => startPosition;
    public Vector2 ProperVelocity => properVelocity;
    public float Factor => factor;
    public float ProperTime => properTime;
    public float WorldTime => worldTime;
    public float Radius => field != null ? Vector2.Distance(position, field.Center) : 0f;
    public string LastCrossingSummary => lastCrossingSummary;

    /// <summary>解析残差 1：(x - x0) - v0x·τ，应恒为 0（水平方向固有速度恒定）。</summary>
    public float LinearResidual => (position.x - startPosition.x) - properSpeedX * properTime;

    /// <summary>解析残差 2：(y0 - y) - ½·g·τ²，应恒为 0（固有时间里的标准抛物运动）。</summary>
    public float ParabolaResidual => (startPosition.y - position.y) - 0.5f * gravity * properTime * properTime;

    public string HudText => cachedHud;

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        body.bodyType = RigidbodyType2D.Kinematic;
        body.simulated = true;
        body.gravityScale = 0f;
        spriteRenderer = GetComponent<SpriteRenderer>();
        if (spriteRenderer == null)
        {
            spriteRenderer = gameObject.AddComponent<SpriteRenderer>();
        }

        spriteRenderer.sprite = CreateSquareSprite();
        spriteRenderer.color = new Color(1f, 0.86f, 0.25f, 1f);
        spriteRenderer.sortingOrder = 10;
        ApplyPreset(startPreset);
    }

    private void Update()
    {
        var keyboard = Keyboard.current;
        if (keyboard == null)
        {
            return;
        }

        if (keyboard.rKey.wasPressedThisFrame)
        {
            ApplyPreset(startPreset);
        }

        if (keyboard.digit1Key.wasPressedThisFrame)
        {
            ApplyPreset(0);
        }

        if (keyboard.digit2Key.wasPressedThisFrame)
        {
            ApplyPreset(1);
        }

        if (keyboard.digit3Key.wasPressedThisFrame)
        {
            ApplyPreset(2);
        }
    }

    private void FixedUpdate()
    {
        var dt = Time.fixedDeltaTime;
        factor = field != null ? field.GetFactor(position) : 1f;

        // dτ = f·dt
        var deltaTau = factor * dt;
        properTime += deltaTau;
        worldTime += dt;

        // dv_proper = g·dτ（固有时间里就是标准重力）
        var velocityBefore = properVelocity;
        properVelocity.y -= gravity * deltaTau;
        var velocityAfter = properVelocity;

        // dx = v_proper·dτ；竖直用梯形法，对常加速度精确
        position.x += velocityBefore.x * deltaTau;
        position.y += 0.5f * (velocityBefore.y + velocityAfter.y) * deltaTau;
        body.position = position;

        var inside = field != null && Radius <= field.Radius;
        if (wasInside && !inside)
        {
            lastCrossingSummary = string.Format(
                "preset={0} 穿越用时 t={1:0.###}s τ={2:0.###}s v_proper.x={3:0.###} 残差 x-v0τ={4:E2} y-parabola={5:E2}",
                PresetName, worldTime, properTime, properVelocity.x, LinearResidual, ParabolaResidual);
            Debug.Log("[KC066] " + lastCrossingSummary);
        }

        wasInside = inside;
        BuildHud();
    }

    private void ApplyPreset(int preset)
    {
        startPreset = Mathf.Clamp(preset, 0, PresetNames.Length - 1);
        var center = field != null ? field.Center : Vector2.zero;
        var ringRadius = field != null ? field.Radius : 3f;
        var offsetX = startPreset switch
        {
            0 => -(ringRadius + 2f),
            1 => -ringRadius,
            _ => 0f
        };

        startPosition = center + new Vector2(offsetX, ProbeHeight);
        position = startPosition;
        properVelocity = new Vector2(properSpeedX, 0f);
        properTime = 0f;
        worldTime = 0f;
        factor = field != null ? field.GetFactor(position) : 1f;
        wasInside = field != null && Radius <= field.Radius;
        lastCrossingSummary = "<尚未完成一次穿越>";
        body.position = position;
        BuildHud();
    }

    private void BuildHud()
    {
        hud.Clear();
        hud.AppendLine("KC066 · 时间减速环：只验算术（kinematic 探针 + 自写积分器）");
        hud.Append("起点：").Append(PresetName).Append("　按键 1/2/3 切换起点，R 重置").AppendLine();
        if (field != null)
        {
            hud.Append("环半径 R=").Append(field.Radius.ToString("0.###"))
               .Append("　环心系数 f=").Append(field.CenterFactor.ToString("0.###"))
               .Append("　曲线=").Append(field.Mode == TimeDilationRingField.CurveMode.Linear ? "线性" : "中心平台 + smoothstep")
               .AppendLine();
        }

        hud.Append("r=").Append(Radius.ToString("0.###"))
           .Append("　f=").Append(factor.ToString("0.###"))
           .Append("　v_proper=(").Append(properVelocity.x.ToString("0.###"))
           .Append(", ").Append(properVelocity.y.ToString("0.###")).Append(")")
           .AppendLine();
        hud.Append("τ（固有时间）=").Append(properTime.ToString("0.###"))
           .Append("s　t（世界时间）=").Append(worldTime.ToString("0.###")).Append("s")
           .Append("　τ/t=").Append(worldTime > 0.001f ? (properTime / worldTime).ToString("0.###") : "-")
           .AppendLine();
        hud.Append("解析残差（应≈0）：x−v0x·τ = ").Append(LinearResidual.ToString("E2"))
           .Append("　y−抛物 = ").Append(ParabolaResidual.ToString("E2")).AppendLine();
        hud.Append("最近一次穿出环：").Append(lastCrossingSummary).AppendLine();
        hud.AppendLine("判据：两条残差应≈0；同一段距离在环内用掉的世界时间 t 应明显大于环外");
        cachedHud = hud.ToString();
    }

    private void OnGUI()
    {
        GUI.Label(new Rect(12f, 12f, 900f, 240f), cachedHud);
    }

    private Sprite CreateSquareSprite()
    {
        var size = Mathf.Max(1, Mathf.RoundToInt(probeSize * 32f));
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        var pixels = new Color32[size * size];
        for (var i = 0; i < pixels.Length; i++)
        {
            pixels[i] = new Color32(255, 255, 255, 255);
        }

        texture.SetPixels32(pixels);
        texture.Apply();
        return Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 32f);
    }
}
