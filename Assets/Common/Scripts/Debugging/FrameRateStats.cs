using System;

/// <summary>
/// Rolling frame-time sampler behind the runtime performance readout (Issue #229).
///
/// Samples live in a fixed-size ring and are evicted by time span, so the readout reports the
/// average frame time and the worst frame <em>inside a sliding window</em> instead of lifetime
/// averages: a build that stutters once per second must not hide behind a healthy mean.
/// </summary>
public sealed class FrameRateStats
{
    private readonly float[] samples;
    private readonly float windowSeconds;

    private int head;
    private int count;
    private float windowSpan;

    public FrameRateStats(float windowSeconds = 1f, int capacity = 256)
    {
        this.windowSeconds = Math.Max(0.05f, windowSeconds);
        samples = new float[Math.Max(1, capacity)];
    }

    /// <summary>Number of frame samples currently inside the window.</summary>
    public int SampleCount => count;

    /// <summary>Length of the sliding window in seconds.</summary>
    public float WindowSeconds => windowSeconds;

    public void Clear()
    {
        head = 0;
        count = 0;
        windowSpan = 0f;
    }

    /// <summary>
    /// Records one frame duration in seconds. Non-positive and non-finite values are ignored so a
    /// paused or time-scaled frame cannot poison the average.
    /// </summary>
    public void Sample(float deltaSeconds)
    {
        if (!(deltaSeconds > 0f) || float.IsInfinity(deltaSeconds))
        {
            return;
        }

        if (count == samples.Length)
        {
            windowSpan -= samples[head];
        }
        else
        {
            count++;
        }

        samples[head] = deltaSeconds;
        head = (head + 1) % samples.Length;
        windowSpan += deltaSeconds;

        // Drop the oldest samples that fell out of the window. The newest sample always stays, so a
        // single frame longer than the window still reports a value instead of an empty readout.
        while (count > 1)
        {
            var oldest = (head - count + samples.Length) % samples.Length;
            if (windowSpan - samples[oldest] < windowSeconds)
            {
                break;
            }

            windowSpan -= samples[oldest];
            count--;
        }
    }

    /// <summary>Average frame duration inside the window, in milliseconds (0 while empty).</summary>
    public float AverageFrameMilliseconds => count == 0 ? 0f : windowSpan * 1000f / count;

    /// <summary>Average frame rate inside the window, derived from the sampled durations.</summary>
    public float AverageFramesPerSecond => count == 0 || windowSpan <= 0f ? 0f : count / windowSpan;

    /// <summary>Worst (largest) frame duration inside the window, in milliseconds.</summary>
    public float WorstFrameMilliseconds
    {
        get
        {
            var worstSeconds = 0f;
            for (var offset = 0; offset < count; offset++)
            {
                var index = (head - 1 - offset + samples.Length * 2) % samples.Length;
                if (samples[index] > worstSeconds)
                {
                    worstSeconds = samples[index];
                }
            }

            return worstSeconds * 1000f;
        }
    }
}
