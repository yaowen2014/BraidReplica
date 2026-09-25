using UnityEngine;

/// <summary>
/// 时间减速环：一个**只读**的时间场，只回答"这个世界坐标处的时间系数 f 是多少"。
/// 它不写任何 Transform / Rigidbody2D，符合 Movement Authority Rule。
///
/// 语义（见 Docs/ImplementationPlans/TimeDilationRingField... 计划文档）：
///   f = 1 - 减速百分比；环边缘 f = 1，环中心最慢。
/// 曲线：
///   Linear               —— f(r) = 中心系数 + (1 - 中心系数) · r/R，便于对上计划文档 §6.6 的数值走查表
///   PlateauSmoothstep    —— r < plateauRatio·R 恒为中心系数，再用 smoothstep 升到边缘，
///                           中心有明显的"最慢平台"，边缘无折点
/// </summary>
[DisallowMultipleComponent]
public sealed class TimeDilationRingField : MonoBehaviour
{
    public enum CurveMode
    {
        Linear = 0,
        PlateauSmoothstep = 1
    }

    [SerializeField, Min(0.01f)] private float radius = 3f;
    [SerializeField, Range(0f, 0.99f)] private float centerSlowdown = 0.9f;
    [SerializeField, Range(0f, 0.99f)] private float plateauRatio = 0.7f;
    [SerializeField] private CurveMode curveMode = CurveMode.PlateauSmoothstep;
    [SerializeField, Min(0.0001f)] private float minimumFactor = 0.01f;

    public float Radius => radius;
    public float CenterFactor => Mathf.Max(minimumFactor, 1f - centerSlowdown);
    public float PlateauRadius => Mathf.Clamp(plateauRatio, 0f, 0.99f) * radius;
    public CurveMode Mode => curveMode;

    public Vector2 Center => transform.position;

    /// <summary>世界坐标处的时间系数 f（1 = 正常，0.1 = 慢十倍）。</summary>
    public float GetFactor(Vector2 worldPosition)
    {
        return GetFactorAtRadius(Vector2.Distance(worldPosition, Center));
    }

    /// <summary>离环心 r 处的时间系数 f。</summary>
    public float GetFactorAtRadius(float distanceFromCenter)
    {
        var factor = curveMode == CurveMode.Linear
            ? EvaluateLinear(distanceFromCenter)
            : EvaluatePlateauSmoothstep(distanceFromCenter);
        return Mathf.Clamp(factor, minimumFactor, 1f);
    }

    private float EvaluateLinear(float distanceFromCenter)
    {
        var t = Mathf.Clamp01(distanceFromCenter / radius);
        return Mathf.Lerp(CenterFactor, 1f, t);
    }

    private float EvaluatePlateauSmoothstep(float distanceFromCenter)
    {
        if (distanceFromCenter <= PlateauRadius)
        {
            return CenterFactor;
        }

        if (distanceFromCenter >= radius)
        {
            return 1f;
        }

        var t = Mathf.InverseLerp(PlateauRadius, radius, distanceFromCenter);
        var smooth = t * t * (3f - 2f * t);
        return Mathf.Lerp(CenterFactor, 1f, smooth);
    }

    private void OnDrawGizmos()
    {
        var center = (Vector3)Center;
        Gizmos.color = new Color(0.3f, 0.8f, 1f, 0.9f);
        DrawCircleGizmo(center, radius);
        Gizmos.color = new Color(0.3f, 0.8f, 1f, 0.35f);
        DrawCircleGizmo(center, PlateauRadius);
    }

    private static void DrawCircleGizmo(Vector3 center, float circleRadius)
    {
        const int segments = 64;
        var previous = center + new Vector3(circleRadius, 0f, 0f);
        for (var i = 1; i <= segments; i++)
        {
            var angle = i / (float)segments * Mathf.PI * 2f;
            var current = center + new Vector3(Mathf.Cos(angle) * circleRadius, Mathf.Sin(angle) * circleRadius, 0f);
            Gizmos.DrawLine(previous, current);
            previous = current;
        }
    }
}
