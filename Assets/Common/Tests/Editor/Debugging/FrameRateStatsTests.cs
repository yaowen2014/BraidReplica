using NUnit.Framework;

/// <summary>
/// 回归 #229 的读数口径：窗口内平均帧率、窗口内最差帧时间、以及按时间跨度（而非仅按容量）
/// 淘汰旧样本。构建版靠这三项区分"稳定低帧率"和"平均正常但偶发卡顿"。
/// </summary>
public sealed class FrameRateStatsTests
{
    private const float SixtyFourFpsFrameSeconds = 1f / 64f;
    private const float ThirtyTwoFpsFrameSeconds = 1f / 32f;

    [Test]
    public void ReportsAverageAndWorstInsideTheWindow()
    {
        var stats = new FrameRateStats(1f, 256);
        for (var i = 0; i < 200; i++)
        {
            stats.Sample(SixtyFourFpsFrameSeconds);
        }

        Assert.That(stats.SampleCount, Is.EqualTo(64), "1 s 窗口应恰好容纳 64 个 1/64 s 样本");
        Assert.That(stats.AverageFramesPerSecond, Is.EqualTo(64f).Within(0.01f));
        Assert.That(stats.AverageFrameMilliseconds, Is.EqualTo(15.625f).Within(0.01f));
        Assert.That(stats.WorstFrameMilliseconds, Is.EqualTo(15.625f).Within(0.01f));
    }

    [Test]
    public void WorstFrameSurfacesInWindowAndAgesOut()
    {
        var stats = new FrameRateStats(1f, 256);
        for (var i = 0; i < 100; i++)
        {
            stats.Sample(SixtyFourFpsFrameSeconds);
        }

        stats.Sample(0.25f);
        Assert.That(stats.WorstFrameMilliseconds, Is.EqualTo(250f).Within(0.01f), "单帧卡顿必须出现在最差帧读数里");

        for (var i = 0; i < 100; i++)
        {
            stats.Sample(SixtyFourFpsFrameSeconds);
        }

        Assert.That(stats.WorstFrameMilliseconds, Is.EqualTo(15.625f).Within(0.01f), "卡顿滑出窗口后不应再计入最差帧");
        Assert.That(stats.AverageFramesPerSecond, Is.EqualTo(64f).Within(0.01f));
    }

    [Test]
    public void WindowBoundsOlderSamplesEvenBelowCapacity()
    {
        var stats = new FrameRateStats(1f, 256);
        for (var i = 0; i < 100; i++)
        {
            stats.Sample(ThirtyTwoFpsFrameSeconds);
        }

        Assert.That(stats.SampleCount, Is.EqualTo(32), "按时间跨度淘汰，而不是等到容量上限");
        Assert.That(stats.AverageFramesPerSecond, Is.EqualTo(32f).Within(0.01f));
    }

    [Test]
    public void CapacityIsAnUpperBound()
    {
        var stats = new FrameRateStats(60f, 8);
        for (var i = 0; i < 32; i++)
        {
            stats.Sample(0.1f);
        }

        Assert.That(stats.SampleCount, Is.EqualTo(8));
        Assert.That(stats.AverageFramesPerSecond, Is.EqualTo(10f).Within(0.01f));
    }

    [Test]
    public void IgnoresNonPositiveAndNonFiniteSamples()
    {
        var stats = new FrameRateStats(1f, 8);
        stats.Sample(0f);
        stats.Sample(-0.5f);
        stats.Sample(float.NaN);
        stats.Sample(float.PositiveInfinity);
        stats.Sample(float.NegativeInfinity);

        Assert.That(stats.SampleCount, Is.Zero, "暂停帧与非法值都不应进入窗口");
        Assert.That(stats.AverageFramesPerSecond, Is.Zero);
        Assert.That(stats.WorstFrameMilliseconds, Is.Zero);

        stats.Sample(0.02f);
        Assert.That(stats.SampleCount, Is.EqualTo(1));
        Assert.That(stats.AverageFramesPerSecond, Is.EqualTo(50f).Within(0.01f));
    }

    [Test]
    public void ClearResetsTheWindow()
    {
        var stats = new FrameRateStats(1f, 64);
        for (var i = 0; i < 40; i++)
        {
            stats.Sample(SixtyFourFpsFrameSeconds);
        }

        stats.Clear();

        Assert.That(stats.SampleCount, Is.Zero);
        Assert.That(stats.AverageFrameMilliseconds, Is.Zero);
        Assert.That(stats.AverageFramesPerSecond, Is.Zero);
        Assert.That(stats.WorstFrameMilliseconds, Is.Zero);
    }
}
