using System.Collections.Generic;
using NUnit.Framework;

/// <summary>
/// B0 coverage: per-channel gain, the preemption policy (lowest priority first, BGM protected) and
/// the throttled SetGain command.
/// </summary>
public sealed class PcmVoiceMixerPriorityAndGainTests
{
    private static PcmCacheBlock Block(ulong sourceId, float value)
    {
        return new PcmCacheBlock(sourceId, 0, 0L, 1, new[] { value, value, value, value });
    }

    private static PcmVoice Voice(ulong voiceId, ulong sourceId, float gain, int priority, long startOrder)
    {
        return new PcmVoice
        {
            VoiceId = voiceId,
            SourceId = sourceId,
            PlayheadFrames = 0d,
            Rate = 1d,
            Channels = 1,
            FrameCount = 4,
            Loop = false,
            Gain = gain,
            Priority = priority,
            Active = true,
            StartOrder = startOrder
        };
    }

    [Test]
    public void MonoVoice_KeepsUsingTheSingleGainOnEveryChannel()
    {
        var voices = new[] { Voice(1UL, 7UL, 0.5f, 0, 1L) };
        var destination = new float[2];

        PcmVoiceMixer.Mix(destination, 2, voices, 1, 1d, new PcmCacheSnapshot(new[] { Block(7UL, 0.5f) }), false, 0UL, null, out _, out _);

        Assert.AreEqual(0.25f, destination[0], 1e-5f);
        Assert.AreEqual(0.25f, destination[1], 1e-5f, "a voice that never set stereo gains behaves exactly as before");
    }

    [Test]
    public void StereoVoice_PlacesItselfPerChannel()
    {
        var voice = Voice(1UL, 7UL, 1f, 0, 1L);
        voice.SetStereoGain(1f, 0f);
        var voices = new[] { voice };
        var destination = new float[2];

        PcmVoiceMixer.Mix(destination, 2, voices, 1, 1d, new PcmCacheSnapshot(new[] { Block(7UL, 0.5f) }), false, 0UL, null, out _, out _);

        Assert.AreEqual(0.5f, destination[0], 1e-5f);
        Assert.AreEqual(0f, destination[1], 1e-5f, "hard-left pan silences the right channel");
    }

    [Test]
    public void SlotSelection_PrefersFreeSlotsThenTheLowestPriorityVoice()
    {
        var voices = new[]
        {
            Voice(1UL, 7UL, 1f, priority: 5, startOrder: 10L),
            Voice(2UL, 7UL, 1f, priority: 1, startOrder: 20L),
            Voice(3UL, 7UL, 1f, priority: 3, startOrder: 5L)
        };
        voices[2].Active = false;

        Assert.IsTrue(PcmVoiceMixer.TrySelectSlot(voices, voices.Length, 0, out var free, out var stolen));
        Assert.AreEqual(2, free);
        Assert.IsFalse(stolen, "a free slot is used before anything is preempted");

        voices[2] = Voice(3UL, 7UL, 1f, priority: 3, startOrder: 5L);
        // Incoming priority 2 outranks only the priority-1 voice, so that one goes — not the oldest.
        Assert.IsTrue(PcmVoiceMixer.TrySelectSlot(voices, voices.Length, 2, out var victim, out var stolenNow));
        Assert.IsTrue(stolenNow);
        Assert.AreEqual(1, victim, "the lowest priority voice (1) is preempted, not the oldest");
    }

    [Test]
    public void SlotSelection_NeverPreemptsAnEqualOrHigherPriorityVoice()
    {
        var voices = new[]
        {
            Voice(1UL, 7UL, 1f, priority: SoundEntityTimeline.BgmPriority, startOrder: 1L),
            Voice(2UL, 7UL, 1f, priority: 10, startOrder: 2L)
        };

        Assert.IsFalse(
            PcmVoiceMixer.TrySelectSlot(voices, voices.Length, 5, out _, out _),
            "nothing in the table is at or below the incoming priority, so the Start is refused");
        Assert.IsTrue(PcmVoiceMixer.TrySelectSlot(voices, voices.Length, 10, out var slot, out var stolen));
        Assert.IsTrue(stolen);
        Assert.AreEqual(1, slot, "an equal-priority start may take the lower-or-equal slot, never BGM");

        var bgmOnly = new[] { Voice(1UL, 7UL, 1f, priority: SoundEntityTimeline.BgmPriority, startOrder: 1L) };
        Assert.IsFalse(
            PcmVoiceMixer.TrySelectSlot(bgmOnly, bgmOnly.Length, 0, out _, out _),
            "the BGM voice outranks sound effects, so an incoming effect is refused rather than stealing it");
    }

    [Test]
    public void SetGain_IsThrottledAndRetargetsTheVoice()
    {
        var output = new FakeOutput();
        var scheduler = new PcmVoiceScheduler();
        scheduler.Configure(output);
        var entity = scheduler.Add(SoundEntityKind.CannonFire, 7UL, 0L, 48000L, 2, false, 0.8f);
        scheduler.Update(0L, 0d, false, 48000, 1d, 0d, 0.02d);
        Assert.IsTrue(output.Commands.Count > 0, "the voice started");

        Assert.IsTrue(scheduler.TryUpdateVoiceGain(entity.Id, 0.8f, 0.6f, 0.4f, 0.05f), "a real pan change is queued");
        Assert.IsFalse(scheduler.TryUpdateVoiceGain(entity.Id, 0.8f, 0.62f, 0.39f, 0.05f), "a sub-epsilon change is suppressed");
        Assert.IsTrue(scheduler.TryUpdateVoiceGain(entity.Id, 0.8f, 0.2f, 0.9f, 0.05f), "the next real change is queued");

        var setGainCommands = 0;
        PcmVoiceCommand lastSetGain = default;
        for (var index = 0; index < output.Commands.Count; index++)
        {
            if (output.Commands[index].Kind == PcmVoiceCommandKind.SetGain)
            {
                setGainCommands++;
                lastSetGain = output.Commands[index];
            }
        }

        Assert.AreEqual(2, setGainCommands);
        Assert.AreEqual(0.2f, lastSetGain.GainLeft, 1e-5f, "the latest pan reached the ring");
    }

    private sealed class FakeOutput : IPcmVoiceOutput
    {
        public readonly List<PcmVoiceCommand> Commands = new List<PcmVoiceCommand>();

        public bool TryEnqueueVoiceCommand(in PcmVoiceCommand command)
        {
            Commands.Add(command);
            return true;
        }

        public bool TryGetVoicePlayhead(ulong voiceId, out double playheadFrames)
        {
            playheadFrames = 0d;
            return voiceId != 0UL;
        }
    }
}
