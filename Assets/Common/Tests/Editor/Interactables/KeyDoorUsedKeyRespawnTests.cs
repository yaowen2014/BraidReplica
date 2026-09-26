using NUnit.Framework;

/// <summary>
/// #250：回溯到开门前再次开门时，门必须重新投放一颗可用的 UsedKey。
///
/// 真实投放路径（<c>KeyDoor.CreateUsedKeyDrop</c>）在设计上带 <c>!Application.isPlaying</c> 守卫，
/// 只在播放态执行；本仓库的测试只有 EditMode（无 PlayMode 程序集），因此这里对修复所依赖的
/// **两个纯决策函数**做单测，端到端行为由 KC003 的逐帧探针验证（见 Issue #250 评论与执行计划）。
/// </summary>
[TestFixture]
public sealed class KeyDoorUsedKeyRespawnTests
{
    [Test]
    public void ResolveUsedKeyDropActionCoversAllFourStates()
    {
        Assert.That(
            KeyDoor.ResolveUsedKeyDropAction(instanceExists: false, instanceActive: false, isDropped: false),
            Is.EqualTo(KeyDoor.UsedKeyDropAction.Drop),
            "没有实例时应投放");

        Assert.That(
            KeyDoor.ResolveUsedKeyDropAction(instanceExists: true, instanceActive: false, isDropped: true),
            Is.EqualTo(KeyDoor.UsedKeyDropAction.ReactivateThenDrop),
            "实例存在但仍停用（被回溯释放的旧分支）时应复位并重新激活后投放，而不是跳过");

        Assert.That(
            KeyDoor.ResolveUsedKeyDropAction(instanceExists: true, instanceActive: true, isDropped: true),
            Is.EqualTo(KeyDoor.UsedKeyDropAction.Skip),
            "当前分支已投放过的可用实例应跳过");

        Assert.That(
            KeyDoor.ResolveUsedKeyDropAction(instanceExists: true, instanceActive: true, isDropped: false),
            Is.EqualTo(KeyDoor.UsedKeyDropAction.Drop),
            "可用但尚未投放的实例应正常投放");
    }

    [Test]
    public void ReleaseClearsCacheOnlyWhenReleasedEntityIsTheCachedUsedKey()
    {
        Assert.That(
            KeyDoor.ShouldReleaseCachedUsedKey(hasCachedInstance: true, cachedEntityMatchesReleasedEntity: true),
            Is.True,
            "释放的就是门缓存的这颗 UsedKey 时应清掉缓存引用");

        Assert.That(
            KeyDoor.ShouldReleaseCachedUsedKey(hasCachedInstance: true, cachedEntityMatchesReleasedEntity: false),
            Is.False,
            "释放的不是门缓存的那颗时不应清掉缓存引用");

        Assert.That(
            KeyDoor.ShouldReleaseCachedUsedKey(hasCachedInstance: false, cachedEntityMatchesReleasedEntity: true),
            Is.False,
            "没有缓存实例时无需清理");
    }
}
