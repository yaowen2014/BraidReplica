using System;

/// <summary>
/// Turns the rewind timeline into the transport rate the audio thread multiplies into every voice.
///
/// Pure logic: every input is passed in, nothing here touches Unity, allocates, or reads a clock of
/// its own, so it is unit-testable and safe to drive from whichever thread owns the timeline.
///
/// Two clocks come out of this class. The <em>absolute</em> timeline is what the game schedules
/// sounds on; the returned <em>motion</em> sample has one-frame simulator catch-up jumps subtracted,
/// so audio keeps playing at its own speed instead of fast-forwarding with the jump. The measured
/// rewind speed comes from the motion clock as well, so a burst of catch-up frames cannot be
/// mistaken for a rewind rate.
/// </summary>
public sealed class PcmTimelineTransport
{
    /// <summary>A single frame that advances the timeline by more than this is a discontinuity, not motion.</summary>
    public const double DefaultJumpThresholdSeconds = 1d;

    /// <summary>Window used to measure the rewind speed. Longer than one fixed step, shorter than a human reaction.</summary>
    public const double DefaultWindowSeconds = 0.3d;

    /// <summary>Below this a settled window is treated as noise instead of a real speed.</summary>
    public const double DefaultMinimumMeasurableRate = 0.02d;

    /// <summary>Rewind is never slower than this; a frozen timeline must not turn into a crawl.</summary>
    public const double DefaultMinimumRewindRate = 0.5d;

    public const double DefaultMaximumRate = 32d;

    private readonly double jumpThresholdSeconds;
    private readonly double windowSeconds;
    private readonly double minimumMeasurableRate;
    private readonly double minimumRewindRate;
    private readonly double maximumRate;

    private double jumpOffsetSamples;
    private long lastAbsoluteSample;
    private bool hasLastAbsoluteSample;
    private double windowStartSeconds;
    private double windowStartSample;
    private bool hasWindow;
    private double measuredRate = 1d;
    private int commandedSpeed;
    private bool hasCommandedSpeed;
    private bool isTimelineFrozen;

    public PcmTimelineTransport(
        double jumpThresholdSeconds = DefaultJumpThresholdSeconds,
        double windowSeconds = DefaultWindowSeconds,
        double minimumMeasurableRate = DefaultMinimumMeasurableRate,
        double minimumRewindRate = DefaultMinimumRewindRate,
        double maximumRate = DefaultMaximumRate)
    {
        this.jumpThresholdSeconds = Math.Max(0d, jumpThresholdSeconds);
        this.windowSeconds = Math.Max(0d, windowSeconds);
        this.minimumMeasurableRate = Math.Max(0d, minimumMeasurableRate);
        this.minimumRewindRate = Math.Max(0d, minimumRewindRate);
        this.maximumRate = Math.Max(0d, maximumRate);
        Rate = 1d;
    }

    /// <summary>Frames of simulator catch-up that were kept out of the motion clock.</summary>
    public double JumpOffsetSamples => jumpOffsetSamples;

    /// <summary>Discontinuities subtracted from the motion clock since the last <see cref="Reset"/>.</summary>
    public long TimelineJumpCount { get; private set; }

    /// <summary>Transport changes seen since the last <see cref="Reset"/> (rewind start, rewind end).</summary>
    public long TransportSwitchCount { get; private set; }

    /// <summary>Rate to publish: +1 forward, negative while rewinding, 0 while the time axis is frozen.</summary>
    public double Rate { get; private set; }

    /// <summary>Last settled rewind speed measurement; 1 before the first measurement.</summary>
    public double MeasuredRate => measuredRate;

    /// <summary>Discrete time-axis speed currently in effect: negative rewinds, 0 freezes, positive plays forward.</summary>
    public int CommandedSpeed => commandedSpeed;

    /// <summary>True once the first sample has been accepted.</summary>
    public bool IsInitialised => hasLastAbsoluteSample;

    /// <summary>Forgets all history. Called when the stream (re)starts or the level is reloaded.</summary>
    public void Reset()
    {
        jumpOffsetSamples = 0d;
        lastAbsoluteSample = 0L;
        hasLastAbsoluteSample = false;
        windowStartSeconds = 0d;
        windowStartSample = 0d;
        hasWindow = false;
        measuredRate = 1d;
        commandedSpeed = 0;
        hasCommandedSpeed = false;
        isTimelineFrozen = false;
        Rate = 1d;
        TimelineJumpCount = 0L;
        TransportSwitchCount = 0L;
    }

    /// <summary>
    /// Advances the transport when the caller has no discrete time-axis command (legacy callers and
    /// tests): the direction comes from <paramref name="rewinding"/> and the magnitude is measured.
    /// </summary>
    public double Advance(
        long absoluteTimelineSample,
        bool rewinding,
        bool transportChanged,
        double nowSeconds,
        int sampleRate)
    {
        return Advance(
            absoluteTimelineSample,
            rewinding,
            rewinding ? -1 : 1,
            transportChanged,
            nowSeconds,
            sampleRate);
    }

    /// <summary>
    /// Advances the transport by one main-thread step.
    /// </summary>
    /// <param name="absoluteTimelineSample">Timeline sample the game is currently at (the scheduling clock).</param>
    /// <param name="rewinding">True while the rewind manager reports reverse transport.</param>
    /// <param name="commandedSpeed">
    /// Discrete time-axis speed from the rewind manager: negative rewinds, 0 means the time axis is
    /// frozen, positive plays forward. It decides whether the transport stops and which way it runs;
    /// the measured speed only decides how fast a moving transport runs.
    /// </param>
    /// <param name="transportChanged">
    /// True on the frame the direction changed (and, later, on pause/resume or sample-rate changes):
    /// the motion clock and the measurement window restart, the known rewind speed is kept.
    /// </param>
    /// <param name="nowSeconds">Monotonic wall-clock seconds; supplied by the caller so tests can control it.</param>
    /// <param name="sampleRate">Output sample rate, used to convert seconds to samples.</param>
    /// <param name="timelineFrozen">
    /// True while the world simulation is held outside a rewind session (the death freeze). The
    /// timeline stops advancing, so the transport must hold every playhead instead of running at +1.
    /// </param>
    /// <returns>The jump-free (motion) timeline sample to drive voice playheads with.</returns>
    public double Advance(
        long absoluteTimelineSample,
        bool rewinding,
        int commandedSpeed,
        bool transportChanged,
        double nowSeconds,
        int sampleRate,
        bool timelineFrozen = false)
    {
        if (timelineFrozen != isTimelineFrozen)
        {
            // Freeze start/end: the motion clock stops, so the measurement window must not span the
            // hold. Restarting it here keeps the rate honest instead of averaging the frozen seconds
            // into the next measurement, and normal time resumes from the nominal +1.
            isTimelineFrozen = timelineFrozen;
            hasWindow = false;
            if (!timelineFrozen)
            {
                measuredRate = 1d;
            }
        }

        if (!hasCommandedSpeed || commandedSpeed != this.commandedSpeed)
        {
            // A speed change is authoritative and immediate: restart the measurement window and seed
            // the known speed from the command, so leaving a freeze (or shifting a gear) takes effect
            // on this frame instead of after the next settled window.
            hasCommandedSpeed = true;
            this.commandedSpeed = commandedSpeed;
            hasWindow = false;
            if (commandedSpeed != 0)
            {
                measuredRate = commandedSpeed;
            }
        }

        if (transportChanged)
        {
            TransportSwitchCount++;
            jumpOffsetSamples = 0d;
            hasLastAbsoluteSample = false;
            hasWindow = false;
        }

        if (!hasLastAbsoluteSample)
        {
            lastAbsoluteSample = absoluteTimelineSample;
            hasLastAbsoluteSample = true;
        }
        else
        {
            var delta = absoluteTimelineSample - lastAbsoluteSample;
            lastAbsoluteSample = absoluteTimelineSample;
            if (sampleRate > 0 && Math.Abs(delta) > sampleRate * jumpThresholdSeconds)
            {
                // A whole simulation jump landed inside one frame: keep it out of the audio clock.
                jumpOffsetSamples += delta;
                TimelineJumpCount++;
            }
        }

        var motionSample = absoluteTimelineSample - jumpOffsetSamples;

        if (!hasWindow)
        {
            hasWindow = true;
            windowStartSeconds = nowSeconds;
            windowStartSample = motionSample;
        }
        else if (sampleRate > 0)
        {
            var elapsed = nowSeconds - windowStartSeconds;
            if (elapsed >= windowSeconds)
            {
                var measured = (motionSample - windowStartSample) / (elapsed * sampleRate);
                windowStartSeconds = nowSeconds;
                windowStartSample = motionSample;
                // The timeline is frame-quantised: a single window can read as zero even mid-rewind,
                // so only a settled window is allowed to replace the known speed.
                if (Math.Abs(measured) >= minimumMeasurableRate)
                {
                    measuredRate = measured;
                }
            }
        }

        Rate = ComputeRate(rewinding, commandedSpeed);
        return motionSample;
    }

    private double ComputeRate(bool rewinding, int commandedSpeed)
    {
        // A held world simulation freezes the audio even though it is not a rewind session.
        if (isTimelineFrozen)
        {
            return 0d;
        }

        if (!rewinding)
        {
            return 1d;
        }

        // A frozen time axis must freeze the audio too instead of falling back to the minimum rewind
        // rate. The floor still applies to every moving gear, where it only absorbs measurement noise.
        if (commandedSpeed == 0)
        {
            return 0d;
        }

        var magnitude = Math.Max(minimumRewindRate, Math.Abs(measuredRate));
        var rate = commandedSpeed < 0 ? -magnitude : magnitude;
        if (rate > maximumRate)
        {
            rate = maximumRate;
        }
        else if (rate < -maximumRate)
        {
            rate = -maximumRate;
        }

        return rate;
    }
}
