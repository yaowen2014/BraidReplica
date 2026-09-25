using System.Collections.Generic;
using NUnit.Framework;

/// <summary>
/// Covers the production scheduler: event log → active set → voice commands, plus the drift
/// controller that keeps steady playback seek-free. Everything is driven with an explicit clock and
/// a fake voice output, so the assertions describe the decision rules rather than a device's timing.
/// </summary>
public sealed class PcmVoiceSchedulerTests
{
    private const int SampleRate = 48000;
    private const int OneSecond = SampleRate;

    /// <summary>Records commands and reports playheads the test chooses.</summary>
    private sealed class FakeVoiceOutput : IPcmVoiceOutput
    {
        public readonly List<PcmVoiceCommand> Commands = new List<PcmVoiceCommand>();
        public readonly Dictionary<ulong, double> Playheads = new Dictionary<ulong, double>();
        public bool RejectNextEnqueue;
        public int EnqueueAttempts;

        public bool TryEnqueueVoiceCommand(in PcmVoiceCommand command)
        {
            EnqueueAttempts++;
            if (RejectNextEnqueue)
            {
                RejectNextEnqueue = false;
                return false;
            }

            Commands.Add(command);
            return true;
        }

        public bool TryGetVoicePlayhead(ulong voiceId, out double playheadFrames)
        {
            return Playheads.TryGetValue(voiceId, out playheadFrames);
        }

        public int Count(PcmVoiceCommandKind kind)
        {
            var count = 0;
            for (var index = 0; index < Commands.Count; index++)
            {
                if (Commands[index].Kind == kind)
                {
                    count++;
                }
            }

            return count;
        }

        public PcmVoiceCommand LastOf(PcmVoiceCommandKind kind)
        {
            for (var index = Commands.Count - 1; index >= 0; index--)
            {
                if (Commands[index].Kind == kind)
                {
                    return Commands[index];
                }
            }

            Assert.Fail($"no {kind} command was issued");
            return default;
        }
    }

    [Test]
    public void FrozenTransport_HoldsEveryVoiceWithoutIssuingCommands()
    {
        var output = new FakeVoiceOutput();
        var scheduler = CreateScheduler(output);
        AddCannonEvent(scheduler, 0L, frameCount: 10L * OneSecond);
        scheduler.Update(0L, 0d, false, SampleRate, 1d, 0d, 0.02d);
        var voiceId = output.LastOf(PcmVoiceCommandKind.Start).VoiceId;
        output.Playheads[voiceId] = 1234d;

        var commandsBefore = output.Commands.Count;
        for (var frame = 0; frame < 10; frame++)
        {
            scheduler.Update(0L, 0d, false, SampleRate, 0d, 0.02d * (frame + 1), 0.02d);
        }

        Assert.AreEqual(commandsBefore, output.Commands.Count, "a frozen time axis must not start, stop or re-seek");
        Assert.AreEqual(1, scheduler.BindingCount, "the binding survives the freeze");
        Assert.AreEqual(1L, scheduler.StartedVoiceCount);
        Assert.AreEqual(0L, scheduler.StoppedVoiceCount);
    }

    private static PcmVoiceScheduler CreateScheduler(FakeVoiceOutput output, long memoryBudgetBytes = PcmVoiceScheduler.DefaultEventLogMemoryBudgetBytes)
    {
        var scheduler = new PcmVoiceScheduler();
        scheduler.Configure(output);
        scheduler.EventLogMemoryBudgetBytes = memoryBudgetBytes;
        return scheduler;
    }

    private static SoundEntity AddCannonEvent(PcmVoiceScheduler scheduler, long startTimelineSample, long frameCount = SampleRate)
    {
        return scheduler.Add(SoundEntityKind.CannonFire, 42UL, startTimelineSample, frameCount, 2, false, 0.7f);
    }

    [Test]
    public void ActiveEvent_StartsOneVoiceAndBindsIt()
    {
        var output = new FakeVoiceOutput();
        var scheduler = CreateScheduler(output);
        var entity = AddCannonEvent(scheduler, 0L);

        scheduler.Update(0L, 0d, false, SampleRate, 1d, 0d, 0.02d);

        Assert.AreEqual(1L, scheduler.StartedVoiceCount);
        Assert.AreEqual(1, scheduler.BindingCount);
        var start = output.LastOf(PcmVoiceCommandKind.Start);
        Assert.AreEqual(entity.SourceId, start.SourceId);
        Assert.AreEqual(0d, start.PlayheadFrames, 0.001d);
        Assert.AreEqual(0.7f, start.Gain, 1e-6f);
    }

    [Test]
    public void EventLeavingTheActiveSet_StopsTheVoiceAndUnbinds()
    {
        var output = new FakeVoiceOutput();
        var scheduler = CreateScheduler(output);
        AddCannonEvent(scheduler, 0L, frameCount: OneSecond);
        scheduler.Update(0L, 0d, false, SampleRate, 1d, 0d, 0.02d);
        var voiceId = output.LastOf(PcmVoiceCommandKind.Start).VoiceId;
        output.Playheads[voiceId] = 0d;

        scheduler.Update(2L * OneSecond, 2d * OneSecond, false, SampleRate, 1d, 1d, 0.02d);

        Assert.AreEqual(1, output.Count(PcmVoiceCommandKind.Stop));
        Assert.AreEqual(0, scheduler.BindingCount);
        Assert.AreEqual(1L, scheduler.StoppedVoiceCount);
    }

    [Test]
    public void QueueFullOnStart_IsRetriedNextFrame()
    {
        var output = new FakeVoiceOutput { RejectNextEnqueue = true };
        var scheduler = CreateScheduler(output);
        AddCannonEvent(scheduler, 0L);

        scheduler.Update(0L, 0d, false, SampleRate, 1d, 0d, 0.02d);
        Assert.AreEqual(0, scheduler.BindingCount, "a rejected Start must not bind a voice");
        Assert.AreEqual(0L, scheduler.StartedVoiceCount);

        scheduler.Update(OneSecond / 50, 500d, false, SampleRate, 1d, 0.02d, 0.02d);
        Assert.AreEqual(1, scheduler.BindingCount, "the next frame retries and succeeds");
        Assert.AreEqual(1L, scheduler.StartedVoiceCount);
    }

    [Test]
    public void MissingPlayhead_RestartsOnlyAfterTheGracePeriod()
    {
        var output = new FakeVoiceOutput();
        var scheduler = CreateScheduler(output);
        AddCannonEvent(scheduler, 0L, frameCount: 10L * OneSecond);
        scheduler.Update(0L, 0d, false, SampleRate, 1d, 0d, 0.02d);

        // Inside the grace window: the voice may simply not have been picked up yet.
        scheduler.Update(OneSecond, OneSecond, false, SampleRate, 1d, 0.2d, 0.02d);
        Assert.AreEqual(0L, scheduler.RestartedVoiceCount);

        // Past the grace window: the audio thread really lost it, so re-issue.
        scheduler.Update(2L * OneSecond, 2d * OneSecond, false, SampleRate, 1d, 0.6d, 0.02d);
        Assert.AreEqual(1L, scheduler.RestartedVoiceCount);
        Assert.AreEqual(2, output.Count(PcmVoiceCommandKind.Start));
    }

    [Test]
    public void TransportChange_SeeksEveryActiveVoice()
    {
        var output = new FakeVoiceOutput();
        var scheduler = CreateScheduler(output);
        AddCannonEvent(scheduler, 0L, frameCount: 10L * OneSecond);
        scheduler.Update(0L, 0d, false, SampleRate, 1d, 0d, 0.02d);
        var voiceId = output.LastOf(PcmVoiceCommandKind.Start).VoiceId;
        output.Playheads[voiceId] = 0d;

        scheduler.Update(OneSecond, OneSecond, true, SampleRate, -4d, 0.02d, 0.02d);

        Assert.AreEqual(1L, scheduler.TransportSeekCount);
        var seek = output.LastOf(PcmVoiceCommandKind.Seek);
        Assert.AreEqual(OneSecond, seek.PlayheadFrames, 0.001d, "a transport change re-aligns to the absolute timeline");
    }

    [Test]
    public void LargeDrift_IsAnsweredWithASeek()
    {
        var output = new FakeVoiceOutput();
        var scheduler = CreateScheduler(output);
        AddCannonEvent(scheduler, 0L, frameCount: 60L * OneSecond);
        scheduler.Update(0L, 0d, false, SampleRate, 1d, 0d, 0.02d);
        var voiceId = output.LastOf(PcmVoiceCommandKind.Start).VoiceId;

        // The voice sits 30 s behind the timeline, past the 20 s hard bound, and the smoothing has
        // long settled, so the next evaluation has to reposition it.
        output.Playheads[voiceId] = 0d;
        for (var frame = 1; frame <= 6; frame++)
        {
            var timeline = 30L * OneSecond;
            scheduler.Update(timeline, timeline, false, SampleRate, 1d, frame * 0.5d, 0.5d);
        }

        Assert.GreaterOrEqual(scheduler.DriftSeekCount, 1L);
        Assert.GreaterOrEqual(output.Count(PcmVoiceCommandKind.Seek), 1);
    }

    [Test]
    public void SteadySmallDrift_IsBentByRateInsteadOfSeeking()
    {
        var output = new FakeVoiceOutput();
        var scheduler = CreateScheduler(output);
        AddCannonEvent(scheduler, 0L, frameCount: 60L * OneSecond);
        scheduler.Update(0L, 0d, false, SampleRate, 1d, 0d, 0.02d);
        var voiceId = output.LastOf(PcmVoiceCommandKind.Start).VoiceId;

        // 200 frames (≈4 ms) behind: inside the hard bound, so the controller must bend the rate.
        output.Playheads[voiceId] = -200d;
        for (var frame = 1; frame <= 40; frame++)
        {
            const long timeline = 2L * OneSecond;
            scheduler.Update(timeline, timeline, false, SampleRate, 1d, frame * 0.02d, 0.02d);
        }

        Assert.AreEqual(0L, scheduler.DriftSeekCount, "steady play must never reposition a voice");
        Assert.GreaterOrEqual(output.Count(PcmVoiceCommandKind.SetRate), 1);
        var rate = output.LastOf(PcmVoiceCommandKind.SetRate).Rate;
        Assert.GreaterOrEqual(rate, 1d - PcmVoiceScheduler.DefaultMaxChaseRateDeviation - 1e-9d);
        Assert.LessOrEqual(rate, 1d + PcmVoiceScheduler.DefaultMaxChaseRateDeviation + 1e-9d);
    }

    [Test]
    public void MemoryBudget_ReclaimsTheOldestEventsAndWarns()
    {
        var output = new FakeVoiceOutput();
        // Room for exactly four records (4 x 64 B), so the fifth event forces a reclaim.
        var scheduler = CreateScheduler(output, memoryBudgetBytes: 4 * PcmVoiceScheduler.EventRecordBytes);
        for (var index = 0; index < 10; index++)
        {
            AddCannonEvent(scheduler, index * OneSecond, frameCount: OneSecond);
        }

        Assert.LessOrEqual(scheduler.RetainedEventBytes, 4 * PcmVoiceScheduler.EventRecordBytes, "the budget is respected");
        Assert.Greater(scheduler.ReclaimedEventCount, 0L, "the oldest records were reclaimed");
        Assert.Greater(scheduler.MemoryBudgetWarningCount, 0, "exceeding the budget warns");
    }

    [Test]
    public void DeterministicId_ReAddingTheSameEventDoesNotDuplicateIt()
    {
        var output = new FakeVoiceOutput();
        var scheduler = CreateScheduler(output);

        var first = AddCannonEvent(scheduler, 5L * OneSecond, frameCount: OneSecond);
        var second = AddCannonEvent(scheduler, 5L * OneSecond, frameCount: OneSecond);

        Assert.AreEqual(1, scheduler.EventCount, "the same (source, start) is one event, not two");
        Assert.AreEqual(first.Id, second.Id);
        Assert.AreEqual(42UL, first.SourceId);
    }

    [Test]
    public void BranchDiscard_DropsEventsFromTheAbandonedFuture()
    {
        var output = new FakeVoiceOutput();
        var scheduler = CreateScheduler(output);
        AddCannonEvent(scheduler, 2L * OneSecond, frameCount: OneSecond);    // taken branch
        AddCannonEvent(scheduler, 10L * OneSecond, frameCount: OneSecond);   // future branch
        AddCannonEvent(scheduler, 20L * OneSecond, frameCount: OneSecond);   // future branch
        scheduler.Update(20L * OneSecond, 20d * OneSecond, false, SampleRate, 1d, 0d, 0.02d);

        // Rewind ends at 5 s and playback continues forward: everything starting after 5 s is gone.
        scheduler.Update(5L * OneSecond, 5d * OneSecond, true, SampleRate, 1d, 1d, 0.02d);

        Assert.AreEqual(1, scheduler.EventCount, "records from the abandoned future are discarded");
        Assert.AreEqual(2L * OneSecond, scheduler.CountRetainedEvents(SoundEntityKind.CannonFire) == 1 ? 2L * OneSecond : -1L);
    }

    [Test]
    public void RegisteredBgm_StaysActiveAcrossTheWholeTimeline()
    {
        var output = new FakeVoiceOutput();
        var scheduler = CreateScheduler(output);
        scheduler.RegisterBgm(new SoundEntity(
            SoundEntityTimeline.BgmEntityId,
            SoundEntityKind.Bgm,
            7UL,
            0L,
            400L * OneSecond,
            2,
            true,
            0.5f));

        scheduler.Update(0L, 0d, false, SampleRate, 1d, 0d, 0.02d);
        // Keep the looping voice in step with the timeline, so the shortest-arc drift is zero.
        output.Playheads[output.LastOf(PcmVoiceCommandKind.Start).VoiceId] = 300d * OneSecond;
        scheduler.Update(300L * OneSecond, 300d * OneSecond, false, SampleRate, 1d, 5d, 0.02d);

        Assert.IsTrue(scheduler.HasBgm);
        Assert.AreEqual(0, output.Count(PcmVoiceCommandKind.Stop), "looping BGM is never stopped by the active set");
        Assert.AreEqual(0L, scheduler.DriftSeekCount, "an in-step BGM never needs repositioning");
        Assert.AreEqual(1d, scheduler.BgmRate, 1e-9d);
    }

    [Test]
    public void Update_DoesNotAllocate()
    {
        var output = new FakeVoiceOutput();
        var scheduler = CreateScheduler(output);
        var entity = AddCannonEvent(scheduler, 0L, frameCount: 600L * OneSecond);
        scheduler.Update(0L, 0d, false, SampleRate, 1d, 0d, 0.02d);
        output.Playheads[output.LastOf(PcmVoiceCommandKind.Start).VoiceId] = 0d;

        var before = System.GC.GetAllocatedBytesForCurrentThread();
        for (var frame = 0; frame < 600; frame++)
        {
            var timeline = frame * 960L;
            scheduler.Update(timeline, timeline, false, SampleRate, 1d, frame * 0.02d, 0.02d);
        }

        var allocated = System.GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.AreEqual(0, allocated, "the steady-state scheduling path must not allocate");
        Assert.AreEqual(entity.Id, scheduler.CountRetainedEvents(SoundEntityKind.CannonFire) == 1 ? entity.Id : 0UL);
    }
}
