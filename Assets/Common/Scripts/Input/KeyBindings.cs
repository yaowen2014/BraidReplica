using UnityEngine.InputSystem;

/// <summary>
/// 交互类输入的"主键 + 等价键"判定工具。
///
/// 玩家移动侧（<see cref="PlayerController"/>）一直写成 WASD 与方向键成对判断，
/// 但拉杆、进门、回溯倍速只认主键，界面提示画的却是方向键（Issue #251）。
/// 把映射收敛到这里，避免以后新增输入点再逐处漏接。
///
/// 映射按提示语义：W = 上、S = 下、A = 左、D = 右，即 <c>W↔↑</c>、<c>S↔↓</c>、
/// <c>A↔←</c>、<c>D↔→</c>。没有等价键的按键（例如空格、Shift）返回 <see cref="Key.None"/>。
/// </summary>
public static class KeyBindings
{
    /// <summary>
    /// 主键对应的方向键等价键；没有等价键时返回 <see cref="Key.None"/>。
    /// 判定方只需给出主键，等价键不再各自维护。
    /// </summary>
    public static Key GetAlternate(Key primary)
    {
        switch (primary)
        {
            case Key.W:
                return Key.UpArrow;
            case Key.S:
                return Key.DownArrow;
            case Key.A:
                return Key.LeftArrow;
            case Key.D:
                return Key.RightArrow;
            default:
                return Key.None;
        }
    }

    /// <summary>
    /// 主键与等价键的"或"判定。抽成纯函数便于单测覆盖——输入设备的按下状态无法在 EditMode 里构造。
    /// </summary>
    public static bool IsAnyPressed(bool primaryPressed, bool alternatePressed)
    {
        return primaryPressed || alternatePressed;
    }

    /// <summary>主键或它的方向键等价键当前是否被按住。</summary>
    public static bool IsPressed(Keyboard keyboard, Key primary)
    {
        if (keyboard == null)
        {
            return false;
        }

        var alternate = GetAlternate(primary);
        var alternatePressed = alternate != Key.None && (keyboard[alternate]?.isPressed ?? false);
        return IsAnyPressed(keyboard[primary]?.isPressed ?? false, alternatePressed);
    }

    /// <summary>主键或它的方向键等价键是否在本帧被按下（交互触发用，只生效一次）。</summary>
    public static bool WasPressedThisFrame(Keyboard keyboard, Key primary)
    {
        if (keyboard == null)
        {
            return false;
        }

        var alternate = GetAlternate(primary);
        var alternatePressed = alternate != Key.None && (keyboard[alternate]?.wasPressedThisFrame ?? false);
        return IsAnyPressed(keyboard[primary]?.wasPressedThisFrame ?? false, alternatePressed);
    }
}
