using NUnit.Framework;

/// <summary>
/// #248：回溯期间（含免疫状态）必须忽略操作输入。
/// 判定本身抽成了 <see cref="PlayerController.ShouldClearGameplayInput"/> 纯函数，
/// 因为 EditMode 里 Unity 消息不会执行，无法直接测 <c>PlayerController.Update()</c>；
/// 端到端行为由 KC044 的逐帧探针验证（见 Issue #248 与执行计划文档）。
/// </summary>
[TestFixture]
public sealed class PlayerInputGateTests
{
    [Test]
    public void RewindingAlwaysClearsInputRegardlessOfImmunity()
    {
        // 免疫不参与该判定：只要正在回溯就必须清零输入（这正是 #248 的修复点）。
        Assert.That(
            PlayerController.ShouldClearGameplayInput(isEnterDoorLocked: false, isDead: false, isRewinding: true),
            Is.True,
            "回溯期间（无论是否免疫）都应清零操作输入");
    }

    [Test]
    public void NormalGameplayKeepsInput()
    {
        Assert.That(
            PlayerController.ShouldClearGameplayInput(isEnterDoorLocked: false, isDead: false, isRewinding: false),
            Is.False,
            "正常时间应保留操作输入");
    }

    [Test]
    public void LockedDoorAndDeathStillClearInput()
    {
        Assert.That(
            PlayerController.ShouldClearGameplayInput(isEnterDoorLocked: true, isDead: false, isRewinding: false),
            Is.True,
            "进门锁定期间应清零输入");

        Assert.That(
            PlayerController.ShouldClearGameplayInput(isEnterDoorLocked: false, isDead: true, isRewinding: false),
            Is.True,
            "死亡期间应清零输入");
    }
}
