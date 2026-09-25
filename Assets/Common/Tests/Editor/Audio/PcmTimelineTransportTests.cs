using NUnit.Framework;

/// <summary>
/// Covers the production transport: timeline → rate, with simulator catch-up jumps kept out of the
/// audio clock. Every case drives the transport with an explicit clock, so the assertions describe
/// the arithmetic rather than the machine's frame timing.
/// </summary>
public sealed class PcmTimelineTransportTests
{
    private const int SampleRate = 48000;
    private const int FrameSamples = 960;          // 20 ms fixed step, same as the game
    private const double FrameSeconds = FrameSamples / (double)SampleRate;
    private const double WindowSeconds = 0.3d;

    [Test]
    public void ForwardPlayback_PublishesUnityRateAndNoJump()
    {
        var transport = new PcmTimelineTransport();
        var sample = 100000L;
        var now = 0d;

        for (var frame = 0; frame < 30; frame++)
        {
            sample += FrameSamples;
            now += FrameSeconds;
            var motion = transport.Advance(sample, false, false, now, SampleRate);

            Assert.AreEqual(sample, motion, 0.001d, "forward playback must not move the motion clock");
            Assert.AreEqual(1d, transport.Rate, 1e-9d);
        }

        Assert.AreEqual(0L, transport.TimelineJumpCount);
        Assert.AreEqual(0d, transport.JumpOffsetSamples, 1e-9d);
    }

    [Test]
    public void SingleFrameCatchUpJump_IsSubtractedFromTheMotionClock()
    {
        var transport = new PcmTimelineTransport();
        var sample = 200000L;
        var now = 0d;
        transport.Advance(sample, false, false, now, SampleRate);

        // One frame advances by 12.8 s: the simulator caught up in a burst.
        const long jump = 615360L;
        sample += jump;
        now += FrameSeconds;
        var motion = transport.Advance(sample, false, false, now, SampleRate);

        Assert.AreEqual(1L, transport.TimelineJumpCount, "the jump is counted once");
        Assert.AreEqual(jump, transport.JumpOffsetSamples, 0.001d, "the whole discontinuity is offset");
        Assert.AreEqual(200000d, motion, 0.001d, "the motion clock stays where it was before the jump");

        // The next ordinary frame continues from the offset motion clock, not from the jump.
        sample += FrameSamples;
        now += FrameSeconds;
        var next = transport.Advance(sample, false, false, now, SampleRate);
        Assert.AreEqual(200000d + FrameSamples, next, 0.001d);
        Assert.AreEqual(1L, transport.TimelineJumpCount);
    }

    [Test]
    public void TransportChange_ResetsJumpOffsetAndCountsTheSwitch()
    {
        var transport = new PcmTimelineTransport();
        var sample = 300000L;
        transport.Advance(sample, false, false, 0d, SampleRate);
        sample += 400000L;                                     // a jump that must be discarded on the switch
        transport.Advance(sample, false, false, FrameSeconds, SampleRate);
        Assert.AreEqual(1L, transport.TimelineJumpCount);

        var motion = transport.Advance(sample, true, true, 2d * FrameSeconds, SampleRate);

        Assert.AreEqual(1L, transport.TransportSwitchCount);
        Assert.AreEqual(0d, transport.JumpOffsetSamples, 1e-9d, "a transport change re-syncs to the absolute timeline");
        Assert.AreEqual(sample, motion, 0.001d);
    }

    [Test]
    public void RewindRate_IsMeasuredFromTheMotionClock()
    {
        var transport = new PcmTimelineTransport();
        var sample = 1000000L;
        var now = 0d;
        const double expectedRate = -4d;

        // First sample only primes the window.
        transport.Advance(sample, true, false, now, SampleRate);
        for (var frame = 1; frame <= 40; frame++)
        {
            sample += (long)(expectedRate * FrameSamples);
            now += FrameSeconds;
            transport.Advance(sample, true, false, now, SampleRate);
        }

        Assert.AreEqual(expectedRate, transport.MeasuredRate, 0.05d, "rewind speed comes from the timeline itself");
        Assert.AreEqual(expectedRate, transport.Rate, 0.05d);
        Assert.Less(now, 1d, "the measurement window is short (0.3 s), so a second of samples is enough");
    }

    [Test]
    public void RewindBeforeAnyMeasurement_PublishesNominalReverseRate()
    {
        var transport = new PcmTimelineTransport();

        transport.Advance(500000L, true, false, 0d, SampleRate);

        // Nothing has been measured yet, so the last known speed (1x) is used; the floor only
        // applies once a settled window measures something slower than it.
        Assert.AreEqual(-1d, transport.Rate, 1e-9d);
    }

    [Test]
    public void VerySlowRewind_IsFlooredToTheMinimumRewindRate()
    {
        var transport = new PcmTimelineTransport();
        var sample = 600000L;
        var now = 0d;
        transport.Advance(sample, true, false, now, SampleRate);

        for (var frame = 1; frame <= 40; frame++)
        {
            sample -= 20L;                                      // ~0.02x: measurable, but far below the floor
            now += FrameSeconds;
            transport.Advance(sample, true, false, now, SampleRate);
        }

        Assert.AreEqual(-0.0208d, transport.MeasuredRate, 0.002d, "the slow motion is measured");
        Assert.AreEqual(-PcmTimelineTransport.DefaultMinimumRewindRate, transport.Rate, 1e-9d);
    }

    [Test]
    public void MeasuredRate_IsClampedToTheMaximumRate()
    {
        var transport = new PcmTimelineTransport(maximumRate: 8d);
        var sample = 2000000L;
        var now = 0d;
        transport.Advance(sample, true, false, now, SampleRate);

        for (var frame = 1; frame <= 40; frame++)
        {
            sample -= 20L * FrameSamples;                      // 20x rewind: beyond the clamp
            now += FrameSeconds;
            transport.Advance(sample, true, false, now, SampleRate);
        }

        Assert.AreEqual(-8d, transport.Rate, 1e-9d);
    }

    [Test]
    public void ZeroCommandedSpeed_FreezesTheTransport()
    {
        var transport = new PcmTimelineTransport();
        var sample = 700000L;
        var now = 0d;

        transport.Advance(sample, true, -1, false, now, SampleRate);
        for (var frame = 1; frame <= 40; frame++)
        {
            sample -= FrameSamples;
            now += FrameSeconds;
            transport.Advance(sample, true, -1, false, now, SampleRate);
        }

        Assert.AreEqual(-1d, transport.Rate, 0.05d);

        // The player drops the time axis to 0: the frozen timeline publishes 0 even though the last
        // measured speed is still known.
        for (var frame = 0; frame < 20; frame++)
        {
            now += FrameSeconds;
            transport.Advance(sample, true, 0, false, now, SampleRate);
            Assert.AreEqual(0d, transport.Rate, 1e-9d, "a frozen time axis must freeze the audio");
        }

        Assert.AreEqual(-1d, transport.MeasuredRate, 0.05d, "the freeze keeps the last measured speed");
    }

    [Test]
    public void ResumingFromFreeze_UsesTheNewCommandImmediately()
    {
        var transport = new PcmTimelineTransport();
        var sample = 1300000L;
        var now = 0d;
        transport.Advance(sample, true, -1, false, now, SampleRate);
        for (var frame = 1; frame <= 40; frame++)
        {
            sample -= FrameSamples;
            now += FrameSeconds;
            transport.Advance(sample, true, -1, false, now, SampleRate);
        }

        for (var frame = 0; frame < 10; frame++)
        {
            now += FrameSeconds;
            transport.Advance(sample, true, 0, false, now, SampleRate);
        }

        Assert.AreEqual(0d, transport.Rate, 1e-9d);

        sample -= 2 * FrameSamples;
        now += FrameSeconds;
        transport.Advance(sample, true, -2, false, now, SampleRate);

        Assert.AreEqual(-2d, transport.Rate, 1e-9d, "resume must follow the new gear, not the pre-freeze speed");
    }

    [Test]
    public void CommandedSpeedChange_SeedsTheRateBeforeTheWindowSettles()
    {
        var transport = new PcmTimelineTransport();
        var sample = 900000L;
        var now = 0d;
        transport.Advance(sample, true, -1, false, now, SampleRate);
        for (var frame = 1; frame <= 40; frame++)
        {
            sample -= FrameSamples;
            now += FrameSeconds;
            transport.Advance(sample, true, -1, false, now, SampleRate);
        }

        // Shifting to 4x must not keep playing 1x until the next settled window.
        sample -= 4 * FrameSamples;
        now += FrameSeconds;
        transport.Advance(sample, true, -4, false, now, SampleRate);

        Assert.AreEqual(-4d, transport.Rate, 1e-9d);
    }

    [Test]
    public void ForwardCommand_PublishesForwardRateInsideARewindSession()
    {
        var transport = new PcmTimelineTransport();
        var sample = 1100000L;
        var now = 0d;

        // Time-control session with a forward gear (fast-forward through recorded history): the
        // session flag still reads "rewinding", the discrete command decides the direction.
        transport.Advance(sample, true, 2, false, now, SampleRate);
        for (var frame = 1; frame <= 40; frame++)
        {
            sample += 2 * FrameSamples;
            now += FrameSeconds;
            transport.Advance(sample, true, 2, false, now, SampleRate);
        }

        Assert.AreEqual(2d, transport.Rate, 0.05d);
    }

    [Test]
    public void DeathFreeze_PublishesZeroRateUntilTheWorldResumes()
    {
        var transport = new PcmTimelineTransport();
        var sample = 1500000L;
        var now = 0d;

        transport.Advance(sample, false, 0, false, now, SampleRate);
        Assert.AreEqual(1d, transport.Rate, 1e-9d, "normal time flows at +1");

        // The death freeze holds the timeline: the transport must hold as well.
        for (var frame = 0; frame < 25; frame++)
        {
            now += FrameSeconds;
            transport.Advance(sample, false, 0, false, now, SampleRate, timelineFrozen: true);
            Assert.AreEqual(0d, transport.Rate, 1e-9d, "a held world simulation freezes the audio");
        }

        // World simulation resumes: playback continues forward from the held position.
        sample += FrameSamples;
        now += FrameSeconds;
        transport.Advance(sample, false, 0, false, now, SampleRate);
        Assert.AreEqual(1d, transport.Rate, 1e-9d);
    }

    [Test]
    public void DeathFreezeThenResume_DoesNotFoldTheHoldIntoTheMeasuredRate()
    {
        var transport = new PcmTimelineTransport();
        var sample = 2000000L;
        var now = 0d;

        transport.Advance(sample, false, 1, false, now, SampleRate);
        for (var frame = 1; frame <= 40; frame++)
        {
            sample += FrameSamples;
            now += FrameSeconds;
            transport.Advance(sample, false, 1, false, now, SampleRate);
        }

        Assert.AreEqual(1d, transport.MeasuredRate, 0.05d);

        // Five seconds of wall clock with the timeline held.
        for (var frame = 0; frame < 250; frame++)
        {
            now += FrameSeconds;
            transport.Advance(sample, false, 0, false, now, SampleRate, timelineFrozen: true);
        }

        Assert.AreEqual(0d, transport.Rate, 1e-9d);

        for (var frame = 0; frame < 40; frame++)
        {
            sample += FrameSamples;
            now += FrameSeconds;
            transport.Advance(sample, false, 1, false, now, SampleRate);
        }

        Assert.AreEqual(1d, transport.Rate, 1e-9d);
        Assert.AreEqual(1d, transport.MeasuredRate, 0.05d, "the hold must not be averaged into the measured rate");
    }

    [Test]
    public void Reset_ForgetsHistory()
    {
        var transport = new PcmTimelineTransport();
        var sample = 400000L;
        transport.Advance(sample, false, false, 0d, SampleRate);
        transport.Advance(sample + 600000L, false, false, FrameSeconds, SampleRate);
        Assert.AreEqual(1L, transport.TimelineJumpCount);

        transport.Reset();

        Assert.AreEqual(0L, transport.TimelineJumpCount);
        Assert.AreEqual(0L, transport.TransportSwitchCount);
        Assert.AreEqual(1d, transport.Rate, 1e-9d);
        Assert.IsFalse(transport.IsInitialised);
    }

    [Test]
    public void SteadyStateAdvance_DoesNotAllocate()
    {
        var transport = new PcmTimelineTransport();
        var sample = 800000L;
        var now = 0d;
        for (var frame = 0; frame < 64; frame++)
        {
            sample += FrameSamples;
            now += FrameSeconds;
            transport.Advance(sample, false, false, now, SampleRate);
        }

        var before = System.GC.GetAllocatedBytesForCurrentThread();
        for (var frame = 0; frame < 600; frame++)
        {
            sample += FrameSamples;
            now += FrameSeconds;
            transport.Advance(sample, false, false, now, SampleRate);
        }

        var allocated = System.GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.AreEqual(0, allocated, "the main-thread transport path must not allocate");
    }
}
