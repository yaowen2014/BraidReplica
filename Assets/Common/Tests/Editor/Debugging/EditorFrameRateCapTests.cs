using NUnit.Framework;
using UnityEngine;

/// <summary>
/// 覆盖编辑器帧率上限的核心契约（#229）：开启时把 targetFrameRate 设为 60，关闭时恢复 -1，
/// 并且**不触碰** QualitySettings.vSyncCount（编辑器 Game 视图本来就忽略 vSync，动它只会在
/// 工程设置里留下意外的运行时状态）。
/// </summary>
public sealed class EditorFrameRateCapTests
{
    private int originalFrameRate;
    private int originalVSyncCount;

    [SetUp]
    public void CaptureRuntimeState()
    {
        originalFrameRate = Application.targetFrameRate;
        originalVSyncCount = QualitySettings.vSyncCount;
    }

    [TearDown]
    public void RestoreRuntimeState()
    {
        Application.targetFrameRate = originalFrameRate;
        QualitySettings.vSyncCount = originalVSyncCount;
    }

    [Test]
    public void ApplyCapsToSixtyAndClearsBackToUnlimited()
    {
        EditorFrameRateCap.Apply(true);
        Assert.That(Application.targetFrameRate, Is.EqualTo(60));

        EditorFrameRateCap.Apply(false);
        Assert.That(Application.targetFrameRate, Is.EqualTo(-1));
    }

    [Test]
    public void ApplyLeavesTheQualityVsyncSettingAlone()
    {
        QualitySettings.vSyncCount = 1;

        EditorFrameRateCap.Apply(true);
        Assert.That(QualitySettings.vSyncCount, Is.EqualTo(1), "开启上限不应改写质量档的 vSync 设置");

        EditorFrameRateCap.Apply(false);
        Assert.That(QualitySettings.vSyncCount, Is.EqualTo(1), "关闭上限同样不应改写质量档的 vSync 设置");
    }
}
