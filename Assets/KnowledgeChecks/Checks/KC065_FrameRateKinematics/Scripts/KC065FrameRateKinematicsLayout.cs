using UnityEngine;

/// <summary>
/// Shared geometry and measurement constants for KC065. The builder and the runtime probe both
/// read this table so the scene layout and the thresholds cannot drift apart.
///
/// Concept under test: does the render frame rate change the player's actual per-second horizontal
/// travel and jump apex? Only the frame rate may vary between the two conditions.
/// </summary>
public static class KC065FrameRateKinematicsLayout
{
    // --- scene geometry (deliberately minimal: one flat floor, one fixed camera) ---
    public const float GroundWidth = 300f;
    public const float GroundThickness = 2f;
    public const float GroundTopY = 0f;

    /// <summary>Player start X. The whole 2 s run stays inside the fixed camera's view.</summary>
    public const float PlayerStartX = -7f;
    public const float PlayerStartHeight = 0.45f;

    public static Vector2 PlayerStart => new Vector2(PlayerStartX, GroundTopY + PlayerStartHeight);

    public const float CameraCenterY = 2f;
    public const float CameraOrthographicSize = 4.5f;
    public const float CameraZ = -10f;

    // --- measurement plan ---
    /// <summary>Render frame rates compared in this check. -1 means uncapped.</summary>
    public static readonly int[] ConditionFrameRates = { 60, -1 };

    public static string ConditionLabel(int targetFrameRate)
    {
        return targetFrameRate == -1 ? "uncapped(~250)" : targetFrameRate + "fps";
    }

    public const int RoundCount = 5;
    public const float RunSeconds = 2.0f;
    public const float SettleSeconds = 1.0f;
    public const float MaxJumpSeconds = 4.0f;

    /// <summary>Below this size, a difference between two conditions counts as "no difference".</summary>
    public const float NoDifferenceRatio = 0.02f;

    /// <summary>Above this size, a per-second displacement difference points at time advancement.</summary>
    public const float TimeAdvanceRatio = 0.05f;
}
