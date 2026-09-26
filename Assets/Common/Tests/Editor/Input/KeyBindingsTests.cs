using NUnit.Framework;
using UnityEngine.InputSystem;

/// <summary>
/// #251：交互键与回溯倍速键的"WASD + 方向键"等价映射。
/// 按下状态本身无法在 EditMode 里构造（没有输入设备），所以这里覆盖映射表与纯函数判定，
/// 端到端的按键行为由 Play Mode 探针验证（见 Issue #251 与执行计划文档）。
/// </summary>
public sealed class KeyBindingsTests
{
    [Test]
    public void PrimaryKeysMapToTheirArrowEquivalent()
    {
        Assert.That(KeyBindings.GetAlternate(Key.W), Is.EqualTo(Key.UpArrow), "W 等价于 ↑");
        Assert.That(KeyBindings.GetAlternate(Key.S), Is.EqualTo(Key.DownArrow), "S 等价于 ↓");
        Assert.That(KeyBindings.GetAlternate(Key.A), Is.EqualTo(Key.LeftArrow), "A 等价于 ←");
        Assert.That(KeyBindings.GetAlternate(Key.D), Is.EqualTo(Key.RightArrow), "D 等价于 →");
    }

    [Test]
    public void KeysWithoutAnEquivalentReturnNone()
    {
        Assert.That(KeyBindings.GetAlternate(Key.Space), Is.EqualTo(Key.None), "空格没有方向键等价键");
        Assert.That(KeyBindings.GetAlternate(Key.LeftShift), Is.EqualTo(Key.None), "Shift 没有方向键等价键");
        Assert.That(KeyBindings.GetAlternate(Key.UpArrow), Is.EqualTo(Key.None), "方向键本身不再映射，避免左右上下互相误判");
    }

    [Test]
    public void InteractionOnlyAcceptsTheUpDirection()
    {
        // 门/拉杆的交互键只有"上"这一个方向：W 与 ↑ 等价，方向键的其它三个方向不参与判定。
        Assert.That(KeyBindings.IsAnyPressed(primaryPressed: true, alternatePressed: false), Is.True, "只按 W 应触发交互");
        Assert.That(KeyBindings.IsAnyPressed(primaryPressed: false, alternatePressed: true), Is.True, "只按 ↑ 应触发交互");
        Assert.That(KeyBindings.IsAnyPressed(primaryPressed: true, alternatePressed: true), Is.True, "W 与 ↑ 同时按下仍只算一次交互");
        Assert.That(KeyBindings.IsAnyPressed(primaryPressed: false, alternatePressed: false), Is.False, "都不按不触发");
    }

    [Test]
    public void NullKeyboardIsNotPressed()
    {
        Assert.That(KeyBindings.IsPressed(keyboard: null, primary: Key.W), Is.False, "没有键盘设备时视为未按下");
        Assert.That(KeyBindings.WasPressedThisFrame(keyboard: null, primary: Key.W), Is.False, "没有键盘设备时视为本帧未按下");
    }
}
