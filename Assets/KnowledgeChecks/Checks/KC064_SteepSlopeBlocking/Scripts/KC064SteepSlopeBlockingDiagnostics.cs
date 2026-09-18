using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// KC064 acceptance driver. Press a number key to drop the player in front of that
/// station, then hold right. Walkable stations must be climbed; stations steeper than
/// maxWalkableSlopeAngle must not raise the player at all.
/// </summary>
[DisallowMultipleComponent]
public sealed class KC064SteepSlopeBlockingDiagnostics : MonoBehaviour
{
    private const float SteepRiseTolerance = 0.15f;

    [SerializeField] private PlayerController player;
    [SerializeField] private Rigidbody2D playerBody;

    private readonly float[] maxY = new float[KC064SteepSlopeBlockingLayout.StationCount];
    private readonly bool[] hasResult = new bool[KC064SteepSlopeBlockingLayout.StationCount];
    private readonly bool[] passed = new bool[KC064SteepSlopeBlockingLayout.StationCount];

    public void Configure(PlayerController controller, Rigidbody2D body)
    {
        player = controller;
        playerBody = body;
        ResetResults();
    }

    public void ResetResults()
    {
        for (var i = 0; i < maxY.Length; i++)
        {
            maxY[i] = float.NegativeInfinity;
            hasResult[i] = false;
            passed[i] = false;
        }
    }

    public string GetSummary()
    {
        var summary = new StringBuilder();
        for (var i = 0; i < KC064SteepSlopeBlockingLayout.StationCount; i++)
        {
            var label = KC064SteepSlopeBlockingLayout.Labels[i];
            if (summary.Length > 0)
            {
                summary.Append("  ");
            }

            if (!hasResult[i])
            {
                summary.Append($"{i + 1}:{label} -");
                continue;
            }

            var peak = float.IsNegativeInfinity(maxY[i]) ? 0f : maxY[i];
            summary.Append($"{i + 1}:{label} {(passed[i] ? "PASS" : "FAIL")}(y={peak:F2})");
        }

        return summary.ToString();
    }

    private void Update()
    {
        var keyboard = Keyboard.current;
        if (keyboard == null)
        {
            return;
        }

        if (keyboard.digit0Key.wasPressedThisFrame)
        {
            ResetResults();
            return;
        }

        for (var i = 0; i < KC064SteepSlopeBlockingLayout.StationCount; i++)
        {
            if (WasStationKeyPressed(keyboard, i))
            {
                TeleportToStation(i);
                return;
            }
        }
    }

    private static bool WasStationKeyPressed(Keyboard keyboard, int stationIndex)
    {
        return stationIndex switch
        {
            0 => keyboard.digit1Key.wasPressedThisFrame,
            1 => keyboard.digit2Key.wasPressedThisFrame,
            2 => keyboard.digit3Key.wasPressedThisFrame,
            3 => keyboard.digit4Key.wasPressedThisFrame,
            4 => keyboard.digit5Key.wasPressedThisFrame,
            5 => keyboard.digit6Key.wasPressedThisFrame,
            _ => false
        };
    }

    private void TeleportToStation(int index)
    {
        if (playerBody == null)
        {
            return;
        }

        var start = KC064SteepSlopeBlockingLayout.PlayerStart(index);
        // Rigidbody2D.position writes are dropped while the body is asleep, so move the
        // transform and push the change into the physics world explicitly.
        playerBody.transform.position = new Vector3(start.x, start.y, 0f);
        Physics2D.SyncTransforms();
        playerBody.linearVelocity = Vector2.zero;
        playerBody.angularVelocity = 0f;
        playerBody.WakeUp();
        maxY[index] = start.y;
        hasResult[index] = false;
    }

    private void FixedUpdate()
    {
        if (playerBody == null)
        {
            return;
        }

        var position = playerBody.position;
        for (var i = 0; i < KC064SteepSlopeBlockingLayout.StationCount; i++)
        {
            if (position.x < KC064SteepSlopeBlockingLayout.WindowMinX(i) ||
                position.x > KC064SteepSlopeBlockingLayout.WindowMaxX(i))
            {
                continue;
            }

            if (float.IsNegativeInfinity(maxY[i]))
            {
                maxY[i] = position.y;
            }
            else
            {
                maxY[i] = Mathf.Max(maxY[i], position.y);
            }

            var startY = KC064SteepSlopeBlockingLayout.PlayerStart(i).y;
            var climbed = maxY[i] >= KC064SteepSlopeBlockingLayout.ClimbedY(i);
            var rose = maxY[i] > startY + SteepRiseTolerance;
            passed[i] = KC064SteepSlopeBlockingLayout.ExpectClimbable[i] ? climbed : !rose;
            hasResult[i] = true;
        }
    }

    private void OnGUI()
    {
        GUI.Box(new Rect(16f, 16f, 900f, 106f), "KC064 - Steep Slope Blocking");
        GUI.Label(
            new Rect(30f, 42f, 880f, 22f),
            "Press 1-6 to place the player before a station, then hold D/Right. Press 0 to clear results.");
        GUI.Label(new Rect(30f, 66f, 880f, 22f), "30 and 45 must be climbed. 55, 70, 88 and the 90 wall must not raise the player.");
        GUI.Label(new Rect(30f, 90f, 880f, 22f), GetSummary());
    }
}
