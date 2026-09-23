using UnityEditor;
using UnityEngine;

/// <summary>
/// Caps the editor's Play Mode frame rate so the game can be judged at the build-like rate
/// (Issue #229: the standalone player runs Ultra + vSync and therefore 60 FPS, while the editor's
/// Game view runs unthrottled at 250+ FPS, which makes the two experiences hard to compare).
///
/// <see cref="Application.targetFrameRate"/> is the only lever that works here: the editor's Game
/// view ignores the project's vSync (measured on 6000.3.12f1: <c>vSyncCount = 1</c> still ran at
/// 254 FPS), which is also why this tool deliberately leaves
/// <see cref="QualitySettings.vSyncCount"/> untouched — it cannot corrupt the quality settings.
///
/// The preference is remembered in EditorPrefs and re-applied on every Play Mode entry, because
/// entering Play Mode resets the runtime value. Editor-only: builds never see this code.
/// </summary>
[InitializeOnLoad]
public static class EditorFrameRateCap
{
    private const string MenuPath = "Tools/Braid Replica/Debug/编辑器锁 60 FPS";
    private const string EnabledPreferenceKey = "BraidReplica.EditorFrameRateCap.Enabled";
    private const int CappedFrameRate = 60;

    static EditorFrameRateCap()
    {
        EditorApplication.playModeStateChanged += HandlePlayModeStateChanged;
    }

    /// <summary>Whether the cap is enabled; the menu checkmark mirrors this.</summary>
    public static bool IsEnabled => EditorPrefs.GetBool(EnabledPreferenceKey, false);

    [MenuItem(MenuPath, false, 1000)]
    private static void Toggle()
    {
        SetEnabled(!IsEnabled);
    }

    [MenuItem(MenuPath, true)]
    private static bool ValidateToggle()
    {
        Menu.SetChecked(MenuPath, IsEnabled);
        return true;
    }

    /// <summary>
    /// Enables or disables the cap. In Play Mode the change takes effect immediately; outside Play
    /// Mode it is stored and applied when the next Play session starts.
    /// </summary>
    public static void SetEnabled(bool enabled)
    {
        EditorPrefs.SetBool(EnabledPreferenceKey, enabled);
        if (EditorApplication.isPlaying)
        {
            Apply(enabled);
        }

        Debug.Log(enabled
            ? $"[EditorFrameRate] 已开启 60 FPS 上限{(EditorApplication.isPlaying ? "（即时生效）" : "（进入 Play Mode 后生效）")}；Play Mode 下按 Ctrl+Alt+D 可打开 FPS 浮层核对。"
            : "[EditorFrameRate] 已关闭帧率上限：targetFrameRate = -1。");
    }

    /// <summary>
    /// Applies or clears the runtime frame cap. Exposed so the behaviour can be covered by an
    /// EditMode test instead of only through the menu.
    /// </summary>
    public static void Apply(bool enabled)
    {
        Application.targetFrameRate = enabled ? CappedFrameRate : -1;
    }

    private static void HandlePlayModeStateChanged(PlayModeStateChange state)
    {
        // Play Mode resets the runtime value, and the previous session may have left the cap on even
        // though the preference is now off, so entering Play Mode is always authoritative.
        if (state == PlayModeStateChange.EnteredPlayMode)
        {
            Apply(IsEnabled);
        }
    }
}
