using NUnit.Framework;

/// <summary>
/// Covers the pure parts of the production BGM player: source-id configuration and the load-time
/// resampler (plan §3.3 keeps resampling on the main thread at load, never in the audio callback).
/// The playback/rewind behaviour itself is exercised in the editor with a real AudioSource.
/// </summary>
public sealed class BgmPcmVoicePlayerTests
{
    [Test]
    public void SourceIdConfiguration_AcceptsDecimalHexAndEmpty()
    {
        Assert.IsTrue(BgmPcmVoicePlayer.TryParseSourceId("1234", out var decimalId));
        Assert.AreEqual(1234UL, decimalId);

        Assert.IsTrue(BgmPcmVoicePlayer.TryParseSourceId("0xC0000001", out var hexId));
        Assert.AreEqual(0xC0000001UL, hexId);

        Assert.IsFalse(BgmPcmVoicePlayer.TryParseSourceId(null, out _), "empty means 'resolve from the catalog'");
        Assert.IsFalse(BgmPcmVoicePlayer.TryParseSourceId("   ", out _));
        Assert.IsFalse(BgmPcmVoicePlayer.TryParseSourceId("not-a-number", out _));
    }

    [Test]
    public void Resampler_ScalesFrameCountAndKeepsEndpoints()
    {
        const int channels = 2;
        const int sourceRate = 44100;
        const int outputRate = 48000;
        var sourceFrames = sourceRate;                       // one second
        var source = new float[sourceFrames * channels];
        for (var frame = 0; frame < sourceFrames; frame++)
        {
            var value = frame / (float)(sourceFrames - 1);
            source[frame * channels] = value;
            source[frame * channels + 1] = -value;
        }

        var resampled = BgmPcmVoicePlayer.ResampleInterleaved(source, channels, sourceRate, outputRate);

        var frames = resampled.Length / channels;
        Assert.AreEqual(outputRate, frames, 2, "one second of 44.1 kHz audio is one second of 48 kHz audio");
        Assert.AreEqual(0f, resampled[0], 1e-4f);
        Assert.AreEqual(1f, resampled[(frames - 1) * channels], 0.01f, "the last frame is preserved");
        Assert.AreEqual(-1f, resampled[(frames - 1) * channels + 1], 0.01f);
    }

    [Test]
    public void Resampler_IsIdentityAtTheDeviceRate()
    {
        var source = new[] { 0.1f, 0.2f, 0.3f, 0.4f };

        var result = BgmPcmVoicePlayer.ResampleInterleaved(source, 2, 48000, 48000);

        Assert.AreSame(source, result, "no copy is made when the rates already match");
    }

    [Test]
    public void Resampler_RejectsMalformedInput()
    {
        Assert.IsEmpty(BgmPcmVoicePlayer.ResampleInterleaved(null, 2, 44100, 48000));
        Assert.IsEmpty(BgmPcmVoicePlayer.ResampleInterleaved(new float[0], 2, 44100, 48000));
        Assert.IsEmpty(BgmPcmVoicePlayer.ResampleInterleaved(new[] { 1f, 2f }, 0, 44100, 48000));
        Assert.IsEmpty(BgmPcmVoicePlayer.ResampleInterleaved(new[] { 1f, 2f }, 2, 0, 48000));
        Assert.IsEmpty(BgmPcmVoicePlayer.ResampleInterleaved(new[] { 1f, 2f }, 2, 44100, 0));
    }
}
