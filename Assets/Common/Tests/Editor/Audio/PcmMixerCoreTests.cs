using NUnit.Framework;

public sealed class PcmMixerCoreTests
{
    [Test]
    public void Mix_OverlappingVoices_SumsAndClampsSamples()
    {
        var destination = new float[4];
        var events = new[]
        {
            new PcmSoundEvent(1, new[] { 0.7f, 0.7f }, 1, 0, false, 1f, PcmPlaybackDirection.Forward),
            new PcmSoundEvent(2, new[] { 0.6f, -0.6f }, 1, 0, false, 1f, PcmPlaybackDirection.Forward)
        };

        var active = PcmMixerCore.Mix(destination, 2, 0, 2, events, events.Length);

        Assert.That(active, Is.EqualTo(2));
        Assert.That(destination, Is.EqualTo(new[] { 1f, 1f, 0.1f, 0.1f }).Within(0.0001f));
    }

    [Test]
    public void Mix_LoopingVoice_WrapsForArbitraryCallbackOffset()
    {
        var destination = new float[5];
        var events = new[]
        {
            new PcmSoundEvent(1, new[] { 0.1f, 0.2f, 0.3f }, 1, 0, true, 1f, PcmPlaybackDirection.Forward)
        };

        PcmMixerCore.Mix(destination, 1, 4, 5, events, 1);

        Assert.That(destination, Is.EqualTo(new[] { 0.2f, 0.3f, 0.1f, 0.2f, 0.3f }).Within(0.0001f));
    }

    [Test]
    public void Mix_ReverseVoice_ReadsSourceSamplesInReverseOrder()
    {
        var destination = new float[4];
        var events = new[]
        {
            new PcmSoundEvent(9, new[] { -0.7f, -0.1f, 0.35f, 0.8f }, 1, 0, false, 1f, PcmPlaybackDirection.Reverse)
        };

        PcmMixerCore.Mix(destination, 1, 0, 4, events, 1);

        Assert.That(destination, Is.EqualTo(new[] { 0.8f, 0.35f, -0.1f, -0.7f }).Within(0.0001f));
    }

    [TestCase(256)]
    [TestCase(512)]
    [TestCase(1024)]
    public void Mix_AnyCallbackLength_LeavesOutOfLifetimeFramesSilent(int frameCount)
    {
        var destination = new float[frameCount];
        var events = new[]
        {
            new PcmSoundEvent(1, new[] { 0.5f }, 1, 10, false, 1f, PcmPlaybackDirection.Forward)
        };

        PcmMixerCore.Mix(destination, 1, 0, frameCount, events, 1);

        Assert.That(destination[10], Is.EqualTo(0.5f).Within(0.0001f));
        Assert.That(destination[9], Is.EqualTo(0f));
        Assert.That(destination[11], Is.EqualTo(0f));
    }

    [Test]
    public void ResampleInterleaved_ConvertsSourceRateOnMainThread()
    {
        var resampled = PcmMixerAudioExperiment.ResampleInterleaved(
            new[] { 0f, 1f }, 1, 2, 4);

        Assert.That(resampled, Is.EqualTo(new[] { 0f, 0.5f, 1f, 1f }).Within(0.0001f));
    }

    [Test]
    public void MixStreams_ReadsOnlyThePublishedCacheBlock()
    {
        var block = new PcmCacheBlock(7, 0, 0, 1, new[] { 0.25f, 0.5f, 0.75f });
        var events = new[] { new PcmStreamEvent(1, 7, 0, 3, 1, false, 1f) };
        var destination = new float[4];

        var active = PcmMixerCore.MixStreams(destination, 1, 0, 4, PcmPlaybackDirection.Forward, events, 1, new PcmCacheSnapshot(new[] { block }), out var missing);

        Assert.That(active, Is.EqualTo(1));
        Assert.That(missing, Is.EqualTo(0));
        Assert.That(destination, Is.EqualTo(new[] { 0.25f, 0.5f, 0.75f, 0f }).Within(0.0001f));
    }

    [Test]
    public void MixStreams_ReverseTimelineReadsTheCacheInReverseOrder()
    {
        var block = new PcmCacheBlock(7, 0, 0, 1, new[] { 0.1f, 0.2f, 0.3f });
        var events = new[] { new PcmStreamEvent(1, 7, 0, 3, 1, false, 1f) };
        var destination = new float[3];

        PcmMixerCore.MixStreams(destination, 1, 2, 3, PcmPlaybackDirection.Reverse, events, 1, new PcmCacheSnapshot(new[] { block }), out var missing);

        Assert.That(missing, Is.EqualTo(0));
        Assert.That(destination, Is.EqualTo(new[] { 0.3f, 0.2f, 0.1f }).Within(0.0001f));
    }

    [Test]
    public void MixStreams_MissingBlockIsSilentAndCounted()
    {
        var events = new[] { new PcmStreamEvent(1, 7, 0, 2, 1, false, 1f) };
        var destination = new[] { 1f, 1f };

        PcmMixerCore.MixStreams(destination, 1, 0, 2, PcmPlaybackDirection.Forward, events, 1, PcmCacheSnapshot.Empty, out var missing);

        Assert.That(missing, Is.EqualTo(2));
        Assert.That(destination, Is.EqualTo(new[] { 0f, 0f }));
    }

    [Test]
    public void MixStreamsForSource_ExcludesBgmFromCannonDiagnosticWaveform()
    {
        var blocks = new[]
        {
            new PcmCacheBlock(1, 0, 0, 1, new[] { 0.8f, 0.8f }),
            new PcmCacheBlock(2, 0, 0, 1, new[] { 0.25f, -0.5f })
        };
        var events = new[]
        {
            new PcmStreamEvent(1, 1, 0, 2, 1, false, 1f),
            new PcmStreamEvent(2, 2, 0, 2, 1, false, 0.5f)
        };
        var destination = new float[2];

        var active = PcmMixerCore.MixStreamsForSource(destination, 1, 0, 2, PcmPlaybackDirection.Forward, events, events.Length, new PcmCacheSnapshot(blocks), 2, out var missing);

        Assert.That(active, Is.EqualTo(1));
        Assert.That(missing, Is.EqualTo(0));
        Assert.That(destination, Is.EqualTo(new[] { 0.125f, -0.25f }).Within(0.0001f));
    }

    [Test]
    public void SoundEntityTimeline_BgmIsStableAndCannonIdsFollowConfiguredStartFrames()
    {
        var entities = SoundEntityTimeline.Build(
            timelineSample: 5_500,
            callbackFrames: 128,
            sampleRate: 1_000,
            bgmSourceId: 1,
            bgmFrameCount: 12_000,
            bgmChannels: 2,
            bgmGain: 1f,
            cannonSourceId: 2,
            cannonFrameCount: 800,
            cannonChannels: 1,
            cannonGain: 1f,
            cannonSpawnIntervalFrames: 1_000);

        Assert.That(entities[0].Id, Is.EqualTo(SoundEntityTimeline.BgmEntityId));
        Assert.That(entities[0].Loop, Is.True);
        Assert.That(entities, Has.Some.Matches<SoundEntity>(entity => entity.Id == SoundEntityTimeline.CannonEntityIdBase + 5_000UL));
    }

    [Test]
    public void SoundEntityTimeline_DefaultThreeSecondInterval_DoesNotCreateEarlyCannon()
    {
        var entities = SoundEntityTimeline.Build(
            timelineSample: 950,
            callbackFrames: 16,
            sampleRate: 1_000,
            bgmSourceId: 1,
            bgmFrameCount: 12_000,
            bgmChannels: 2,
            bgmGain: 1f,
            cannonSourceId: 2,
            cannonFrameCount: 200,
            cannonChannels: 1,
            cannonGain: 1f,
            cannonSpawnIntervalFrames: 3_000);

        Assert.That(entities, Has.None.Matches<SoundEntity>(entity => entity.Kind == SoundEntityKind.CannonFire));
    }

    [Test]
    public void SoundEntityTimeline_WithoutBgm_StillBuildsTheCannonEntity()
    {
        var entities = SoundEntityTimeline.Build(
            timelineSample: 1_050,
            callbackFrames: 16,
            sampleRate: 1_000,
            bgmSourceId: 0,
            bgmFrameCount: 0,
            bgmChannels: 0,
            bgmGain: 0f,
            cannonSourceId: 2,
            cannonFrameCount: 500,
            cannonChannels: 1,
            cannonGain: 1f,
            cannonSpawnIntervalFrames: 1_000);

        Assert.That(entities, Has.None.Matches<SoundEntity>(entity => entity.Kind == SoundEntityKind.Bgm));
        Assert.That(entities, Has.Some.Matches<SoundEntity>(entity => entity.Id == SoundEntityTimeline.CannonEntityIdBase + 1_000UL));
    }

    [Test]
    public void SoundEntityTimeline_ConfiguredThreeSecondInterval_OnlyCreatesAtThreeSecondGrid()
    {
        var atTwoSeconds = SoundEntityTimeline.Build(2_000, 16, 1_000, 0, 0, 0, 0f, 2, 500, 1, 1f, 3_000);
        var atThreeSeconds = SoundEntityTimeline.Build(3_000, 16, 1_000, 0, 0, 0, 0f, 2, 500, 1, 1f, 3_000);
        var atSixSeconds = SoundEntityTimeline.Build(6_000, 16, 1_000, 0, 0, 0, 0f, 2, 500, 1, 1f, 3_000);

        Assert.That(atTwoSeconds, Has.None.Matches<SoundEntity>(entity => entity.Kind == SoundEntityKind.CannonFire));
        Assert.That(atThreeSeconds, Has.Some.Matches<SoundEntity>(entity => entity.StartTimelineSample == 3_000));
        Assert.That(atSixSeconds, Has.Some.Matches<SoundEntity>(entity => entity.StartTimelineSample == 6_000));
    }

    [Test]
    public void SoundEntityTimeline_ConfiguredFractionalInterval_UsesTheProvidedFrameGrid()
    {
        var entities = SoundEntityTimeline.Build(5_000, 16, 1_000, 0, 0, 0, 0f, 2, 500, 1, 1f, 2_500);

        Assert.That(entities, Has.Some.Matches<SoundEntity>(entity => entity.StartTimelineSample == 5_000));
    }

    [Test]
    public void SoundEntityTimeline_WidePublicationMargin_RetainsTheWholeCannonDuringAudioSafetyLag()
    {
        var entities = SoundEntityTimeline.Build(
            timelineSample: 160_000,
            callbackFrames: 1_024,
            sampleRate: 48_000,
            bgmSourceId: 0,
            bgmFrameCount: 0,
            bgmChannels: 0,
            bgmGain: 0f,
            cannonSourceId: 2,
            cannonFrameCount: 19_899,
            cannonChannels: 1,
            cannonGain: 1f,
            cannonSpawnIntervalFrames: 144_000,
            publicationMarginFrames: 48_000);

        Assert.That(entities, Has.Some.Matches<SoundEntity>(entity => entity.StartTimelineSample == 144_000));
    }
}
