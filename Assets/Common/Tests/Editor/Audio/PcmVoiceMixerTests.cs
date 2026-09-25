using NUnit.Framework;

/// <summary>
/// Covers the voice-model mixing core. The point of the voice model is that a continuous
/// stream is never skipped or repeated, so most of these tests compare consecutive callbacks
/// against the single-call result instead of checking an absolute waveform.
///
/// Every source used here stays inside [-1, 1]: the mixer clamps its output, so a test signal
/// that runs past full scale would be measuring the clamp instead of the mixing.
/// </summary>
public sealed class PcmVoiceMixerTests
{
    /// <summary>Ramp step, chosen so a few hundred frames stay inside full scale.</summary>
    private const float Step = 0.001f;

    [Test]
    public void Mix_ConsecutiveCallbacks_ReproduceTheSourceExactly()
    {
        const int callbacks = 4;
        const int framesPerCallback = 120;
        var source = Ramp(600);
        var voices = new[] { Voice(1, 7, 0d, source.Length) };
        var cache = Cache((7, 0, source));

        var single = new float[callbacks * framesPerCallback];
        PcmVoiceMixer.Mix(single, 1, new[] { Voice(1, 7, 0d, source.Length) }, 1, 1d, cache, false, 0UL, null, out _, out _);

        var streamed = new float[callbacks * framesPerCallback];
        for (var index = 0; index < callbacks; index++)
        {
            var destination = new float[framesPerCallback];
            var mixed = PcmVoiceMixer.Mix(destination, 1, voices, 1, 1d, cache, false, 0UL, null, out var missing, out _);
            Assert.That(mixed, Is.EqualTo(1));
            Assert.That(missing, Is.EqualTo(0));
            destination.CopyTo(streamed, index * framesPerCallback);
        }

        // The decisive property: splitting the render into callbacks changes nothing.
        Assert.That(streamed, Is.EqualTo(single).Within(1e-6f));
        Assert.That(streamed[framesPerCallback], Is.EqualTo(source[framesPerCallback]).Within(1e-6f));
        Assert.That(voices[0].PlayheadFrames, Is.EqualTo((double)(callbacks * framesPerCallback)).Within(1e-9d));
    }

    [Test]
    public void Mix_HermiteAtWholeNumberPlayheads_IsExact()
    {
        // Catmull-Rom reproduces linear data exactly, so whole-number rates cannot smear it.
        var source = Ramp(64);
        var voices = new[] { Voice(1, 7, 0d, source.Length) };
        var destination = new float[16];

        PcmVoiceMixer.Mix(destination, 1, voices, 1, 1d, Cache((7, 0, source)), true, 0UL, null, out var missing, out _);

        Assert.That(missing, Is.EqualTo(0));
        for (var frame = 0; frame < destination.Length; frame++)
        {
            Assert.That(destination[frame], Is.EqualTo(source[frame]).Within(1e-6f));
        }
    }

    [Test]
    public void Mix_FractionalPlayhead_InterpolatesBetweenNeighbouringFrames()
    {
        var source = Ramp(64);
        var voices = new[] { Voice(1, 7, 1.5d, source.Length) };
        var destination = new float[2];

        PcmVoiceMixer.Mix(destination, 1, voices, 1, 1d, Cache((7, 0, source)), true, 0UL, null, out _, out _);

        Assert.That(destination[0], Is.EqualTo((source[1] + source[2]) * 0.5f).Within(1e-6f));
        Assert.That(destination[1], Is.EqualTo((source[2] + source[3]) * 0.5f).Within(1e-6f));
    }

    [Test]
    public void Mix_NegativeRate_ReadsTheSourceBackwards()
    {
        var source = new[] { 0.1f, 0.2f, 0.3f, 0.4f, 0.5f };
        var voices = new[] { Voice(1, 7, 4d, source.Length, rate: -1d) };
        var destination = new float[5];

        PcmVoiceMixer.Mix(destination, 1, voices, 1, 1d, Cache((7, 0, source)), false, 0UL, null, out var missing, out _);

        Assert.That(missing, Is.EqualTo(0));
        Assert.That(destination, Is.EqualTo(new[] { 0.5f, 0.4f, 0.3f, 0.2f, 0.1f }).Within(1e-6f));
    }

    [Test]
    public void Mix_TransportRate_ScalesThePlayheadWithoutSkipping()
    {
        var source = Ramp(64);
        var voices = new[] { Voice(1, 7, 40d, source.Length) };
        var destination = new float[4];

        PcmVoiceMixer.Mix(destination, 1, voices, 1, -2d, Cache((7, 0, source)), false, 0UL, null, out _, out _);

        Assert.That(destination, Is.EqualTo(new[] { source[40], source[38], source[36], source[34] }).Within(1e-6f));
        Assert.That(voices[0].PlayheadFrames, Is.EqualTo(32d).Within(1e-9d));
    }

    [Test]
    public void Mix_LoopingVoice_WrapsAtTheEndOfTheSource()
    {
        var source = new[] { 0.1f, 0.2f, 0.3f };
        var voices = new[] { Voice(1, 7, 2d, source.Length, loop: true) };
        var destination = new float[4];

        PcmVoiceMixer.Mix(destination, 1, voices, 1, 1d, Cache((7, 0, source)), false, 0UL, null, out _, out _);

        Assert.That(destination, Is.EqualTo(new[] { 0.3f, 0.1f, 0.2f, 0.3f }).Within(1e-6f));
        Assert.That(voices[0].PlayheadFrames, Is.EqualTo(0d).Within(1e-6d));
    }

    [Test]
    public void Mix_LoopingVoiceWithNegativeRate_WrapsBackwards()
    {
        var source = new[] { 0.1f, 0.2f, 0.3f };
        var voices = new[] { Voice(1, 7, 0d, source.Length, rate: -1d, loop: true) };
        var destination = new float[4];

        PcmVoiceMixer.Mix(destination, 1, voices, 1, 1d, Cache((7, 0, source)), false, 0UL, null, out _, out _);

        Assert.That(destination, Is.EqualTo(new[] { 0.1f, 0.3f, 0.2f, 0.1f }).Within(1e-6f));
    }

    [Test]
    public void Mix_OneShot_StopsAtTheEndOfTheSourceAndIsCounted()
    {
        var source = new[] { 0.4f, 0.6f };
        var voices = new[] { Voice(1, 7, 0d, source.Length) };
        var destination = new float[8];

        var active = PcmVoiceMixer.Mix(destination, 1, voices, 1, 1d, Cache((7, 0, source)), false, 0UL, null, out _, out var stopped);

        Assert.That(stopped, Is.EqualTo(1));
        // "Active" counts voices that produced samples in this buffer, so a voice that reaches
        // its end inside the callback still counts for the callback that played it.
        Assert.That(active, Is.EqualTo(1));
        Assert.That(voices[0].Active, Is.False);
        Assert.That(destination, Is.EqualTo(new[] { 0.4f, 0.6f, 0f, 0f, 0f, 0f, 0f, 0f }).Within(1e-6f));
    }

    [Test]
    public void Mix_MissingCacheFrames_AreSilentAndCountedPerFrame()
    {
        var voices = new[] { Voice(1, 7, 0d, 4) };
        var destination = new[] { 1f, 1f, 1f, 1f };

        PcmVoiceMixer.Mix(destination, 1, voices, 1, 1d, PcmCacheSnapshot.Empty, false, 0UL, null, out var missing, out _);

        Assert.That(missing, Is.EqualTo(4));
        Assert.That(destination, Is.EqualTo(new[] { 0f, 0f, 0f, 0f }));
    }

    [Test]
    public void Mix_ThirtyVoices_SumsEveryContributionAndClamps()
    {
        var voices = new PcmVoice[30];
        var blocks = new PcmCacheBlock[voices.Length];
        for (var index = 0; index < voices.Length; index++)
        {
            voices[index] = Voice((ulong)(index + 1), (ulong)(index + 1), 0d, 2, gain: 0.1f);
            blocks[index] = new PcmCacheBlock((ulong)(index + 1), 0, 0L, 1, new[] { 1f, 1f });
        }

        var destination = new float[2];
        var active = PcmVoiceMixer.Mix(destination, 1, voices, voices.Length, 1d, new PcmCacheSnapshot(blocks), false, 0UL, null, out var missing, out var stopped);

        Assert.That(active, Is.EqualTo(30));
        Assert.That(stopped, Is.EqualTo(0));
        Assert.That(missing, Is.EqualTo(0));
        // 30 × 1.0 × 0.1 = 3.0, clamped to full scale on both frames.
        Assert.That(destination, Is.EqualTo(new[] { 1f, 1f }));
    }

    [Test]
    public void Mix_AboveTheAntiAliasingThreshold_AveragesTapsAcrossTheStep()
    {
        var source = Ramp(64);
        var voices = new[] { Voice(1, 7, 0d, source.Length, rate: 4d) };
        var destination = new float[1];

        PcmVoiceMixer.Mix(destination, 1, voices, 1, 1d, Cache((7, 0, source)), false, 0UL, null, out _, out _);

        // Four taps at offsets 0, 1.33, 2.67 and 4 read frames 0, 1, 2 and 4.
        Assert.That(destination[0], Is.EqualTo((source[0] + source[1] + source[2] + source[4]) / 4f).Within(1e-6f));
    }

    [Test]
    public void Mix_DiagnosticScratch_CarriesOnlyTheObservedSourceAndIsClampedSeparately()
    {
        var blocks = new[]
        {
            new PcmCacheBlock(1, 0, 0L, 1, new[] { 0.9f, 0.9f }),
            new PcmCacheBlock(2, 0, 0L, 1, new[] { 0.8f, -0.8f })
        };
        var voices = new[]
        {
            Voice(1, 1, 0d, 2),
            Voice(2, 2, 0d, 2, gain: 0.875f)
        };
        var destination = new float[2];
        var scratch = new float[2];

        PcmVoiceMixer.Mix(destination, 1, voices, 2, 1d, new PcmCacheSnapshot(blocks), false, 2UL, scratch, out _, out _);

        Assert.That(destination, Is.EqualTo(new[] { 1f, 0.2f }).Within(1e-6f));
        Assert.That(scratch, Is.EqualTo(new[] { 0.7f, -0.7f }).Within(1e-6f));
    }

    [Test]
    public void Mix_InactiveVoices_AreIgnored()
    {
        var voice = Voice(1, 7, 0d, 4);
        voice.Active = false;
        var destination = new float[2];

        var active = PcmVoiceMixer.Mix(destination, 1, new[] { voice }, 1, 1d, Cache((7, 0, Ramp(4))), false, 0UL, null, out _, out _);

        Assert.That(active, Is.EqualTo(0));
        Assert.That(destination, Is.EqualTo(new[] { 0f, 0f }));
    }

    [Test]
    public void IsActiveAt_OneShotIsAudibleInsideItsTimelineIntervalOnly()
    {
        var entity = new SoundEntity(1UL, SoundEntityKind.CannonFire, 9UL, 1_000L, 500L, 1, false, 1f);

        Assert.That(SoundEntityTimeline.IsActiveAt(entity, 999L), Is.False);
        Assert.That(SoundEntityTimeline.IsActiveAt(entity, 1_000L), Is.True);
        Assert.That(SoundEntityTimeline.IsActiveAt(entity, 1_499L), Is.True);
        Assert.That(SoundEntityTimeline.IsActiveAt(entity, 1_500L), Is.False);
    }

    [Test]
    public void IsActiveAt_LoopingEntityStaysAudibleForever()
    {
        var entity = new SoundEntity(SoundEntityTimeline.BgmEntityId, SoundEntityKind.Bgm, 1UL, 0L, 480_000L, 2, true, 0.5f);

        Assert.That(SoundEntityTimeline.IsActiveAt(entity, 0L), Is.True);
        Assert.That(SoundEntityTimeline.IsActiveAt(entity, 48_000_000L), Is.True);
    }

    [Test]
    public void ResampleInterleaved_ConvertsSourceRateOnMainThread()
    {
        var resampled = PcmMixerAudioExperiment.ResampleInterleaved(new[] { 0f, 1f }, 1, 2, 4);

        Assert.That(resampled, Is.EqualTo(new[] { 0f, 0.5f, 1f, 1f }).Within(0.0001f));
    }

    [Test]
    public void ZeroTransportRate_FreezesThePlayheadAndEmitsSilence()
    {
        var source = Ramp(64);
        var voices = new[] { Voice(1, 7, 10d, source.Length) };
        var destination = new float[16];
        destination[0] = 0.5f;                     // must be cleared by the frozen path

        var mixed = PcmVoiceMixer.Mix(destination, 1, voices, 1, 0d, Cache((7, 0, source)), false, 0UL, null, out var missing, out var stopped);

        Assert.That(mixed, Is.EqualTo(1), "a frozen voice stays active so it can resume");
        Assert.That(missing, Is.EqualTo(0));
        Assert.That(stopped, Is.EqualTo(0), "freezing must not stop the voice");
        Assert.That(destination, Is.All.EqualTo(0f), "a frozen time axis emits silence, not a held sample");
        Assert.That(voices[0].PlayheadFrames, Is.EqualTo(10d).Within(1e-9d), "the playhead must not advance");
        Assert.That(voices[0].Active, Is.True);
    }

    [Test]
    public void ResumingAfterAFreeze_ContinuesFromTheFrozenFrame()
    {
        const int frozenFrames = 8;
        var source = Ramp(64);
        var cache = Cache((7, 0, source));

        var expected = new float[frozenFrames];
        PcmVoiceMixer.Mix(expected, 1, new[] { Voice(1, 7, 4d, source.Length) }, 1, 1d, cache, false, 0UL, null, out _, out _);

        var voices = new[] { Voice(1, 7, 4d, source.Length) };
        var frozen = new float[32];
        PcmVoiceMixer.Mix(frozen, 1, voices, 1, 0d, cache, false, 0UL, null, out _, out _);

        var resumed = new float[frozenFrames];
        PcmVoiceMixer.Mix(resumed, 1, voices, 1, 1d, cache, false, 0UL, null, out _, out _);

        Assert.That(resumed, Is.EqualTo(expected).Within(1e-6f), "resume must continue, not skip or repeat");
        Assert.That(voices[0].PlayheadFrames, Is.EqualTo(4d + frozenFrames).Within(1e-9d));
    }

    private static PcmVoice Voice(
        ulong voiceId,
        ulong sourceId,
        double playhead,
        int frameCount,
        double rate = 1d,
        bool loop = false,
        float gain = 1f,
        int channels = 1)
    {
        return new PcmVoice
        {
            VoiceId = voiceId,
            SourceId = sourceId,
            PlayheadFrames = playhead,
            Rate = rate,
            Channels = channels,
            FrameCount = frameCount,
            Loop = loop,
            Gain = gain,
            Active = true,
            StartOrder = 1L
        };
    }

    private static float[] Ramp(int frameCount)
    {
        var samples = new float[frameCount];
        for (var frame = 0; frame < frameCount; frame++)
        {
            samples[frame] = frame * Step;
        }

        return samples;
    }

    private static PcmCacheSnapshot Cache(params (int SourceId, int StartFrame, float[] Samples)[] blocks)
    {
        var result = new PcmCacheBlock[blocks.Length];
        for (var index = 0; index < blocks.Length; index++)
        {
            result[index] = new PcmCacheBlock((ulong)blocks[index].SourceId, index, blocks[index].StartFrame, 1, blocks[index].Samples);
        }

        return new PcmCacheSnapshot(result);
    }
}
