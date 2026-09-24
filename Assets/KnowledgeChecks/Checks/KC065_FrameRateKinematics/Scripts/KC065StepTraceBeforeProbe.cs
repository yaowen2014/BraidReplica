using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

/// <summary>
/// E1 helper for KC065: samples the player rigidbody at the START of every fixed step, i.e. before
/// <see cref="PlayerController"/> writes its velocity for that step (this component runs at execution
/// order -1000, the probe runs at +1000).
///
/// Comparing these rows with the probe's post-controller rows answers the question the E2 test left
/// open: which velocity did the physics simulation actually integrate for each step?
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(-1000)]
public sealed class KC065StepTraceBeforeProbe : MonoBehaviour
{
    [SerializeField] private Rigidbody2D playerBody;

    private readonly List<string> rows = new List<string>();

    public bool Recording { get; set; }
    public int Count => rows.Count;

    public void Configure(Rigidbody2D body)
    {
        playerBody = body;
    }

    public void Clear()
    {
        rows.Clear();
    }

    public void WriteCsv(string label)
    {
        var builder = new StringBuilder(4096);
        builder.Append("step,x,y,velocityX,velocityY,gravityScale\n");
        for (var i = 0; i < rows.Count; i++)
        {
            builder.Append(rows[i]).Append('\n');
        }

        try
        {
            File.WriteAllText(Path.Combine(Application.persistentDataPath, "KC065_" + label + ".csv"), builder.ToString());
        }
        catch (IOException exception)
        {
            Debug.LogWarning("[KC065] before-step CSV 写入失败: " + exception.Message);
        }
    }

    private void FixedUpdate()
    {
        if (!Recording || playerBody == null)
        {
            return;
        }

        var position = playerBody.position;
        var velocity = playerBody.linearVelocity;
        rows.Add(string.Format(
            "{0},{1:F5},{2:F5},{3:F4},{4:F4},{5:F3}",
            rows.Count,
            position.x,
            position.y,
            velocity.x,
            velocity.y,
            playerBody.gravityScale));
    }
}
