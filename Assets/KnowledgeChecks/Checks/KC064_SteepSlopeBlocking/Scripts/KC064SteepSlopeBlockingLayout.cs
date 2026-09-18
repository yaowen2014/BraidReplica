using UnityEngine;

/// <summary>
/// Shared geometry for KC064. The builder and the runtime diagnostics both read this
/// table so the scene layout and the acceptance thresholds cannot drift apart.
/// </summary>
public static class KC064SteepSlopeBlockingLayout
{
    public const int StationCount = 6;
    public const float FloorTopY = 0f;
    public const float FloorWidth = 30f;
    public const float FloorThickness = 1f;
    public const float RampLength = 1.8f;
    public const float RampThickness = 0.7f;
    public const float StationSpacing = 4.5f;

    /// <summary>Slope angles in station order, shallowest first.</summary>
    public static readonly float[] Angles = { 30f, 45f, 55f, 70f, 88f, 90f };

    /// <summary>Whether production expects the player to walk up the station.</summary>
    public static readonly bool[] ExpectClimbable = { true, true, false, false, false, false };

    public static readonly string[] Labels = { "30", "45", "55", "70", "88", "90 wall" };

    public static float StationX(int index)
    {
        return (index - (StationCount - 1) * 0.5f) * StationSpacing;
    }

    public static float RampTopY(int index)
    {
        return RampLength * Mathf.Sin(Angles[index] * Mathf.Deg2Rad);
    }

    /// <summary>World centre of the station ramp box; its upper surface starts at the station X.</summary>
    public static Vector2 RampCenter(int index)
    {
        var radians = Angles[index] * Mathf.Deg2Rad;
        var tangent = new Vector2(Mathf.Cos(radians), Mathf.Sin(radians));
        var normal = new Vector2(-tangent.y, tangent.x);
        var basePoint = new Vector2(StationX(index), FloorTopY);
        return basePoint + tangent * (RampLength * 0.5f) - normal * (RampThickness * 0.5f);
    }

    public static Vector2 PlayerStart(int index)
    {
        return new Vector2(StationX(index) - 1f, FloorTopY + 0.45f);
    }

    public static float WindowMinX(int index)
    {
        return StationX(index) - 1.7f;
    }

    public static float WindowMaxX(int index)
    {
        return StationX(index) + 1.5f;
    }

    /// <summary>A station counts as climbed once the player reaches this height.</summary>
    public static float ClimbedY(int index)
    {
        return FloorTopY + RampTopY(index) - 0.3f;
    }
}
