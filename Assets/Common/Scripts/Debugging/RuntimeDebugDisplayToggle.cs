using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Provides the shared runtime switch for optional on-screen debugging displays.
/// New displays should listen to <see cref="VisibilityChanged"/> or read
/// <see cref="IsVisible"/>, rather than defining another shortcut.
///
/// The shortcut deliberately stays active in every build, release included: the frame-rate readout
/// (<see cref="RuntimePerformanceDisplay"/>) has to be usable on a machine that has no editor
/// (Issue #229). The switch only flips a flag, so an unused build pays for nothing.
/// </summary>
public sealed class RuntimeDebugDisplayToggle : MonoBehaviour
{
    private static RuntimeDebugDisplayToggle instance;

    public static bool IsVisible { get; private set; }
    public static event Action<bool> VisibilityChanged;

    /// <summary>Flips the shared switch; the keyboard shortcut uses this path.</summary>
    public static void Toggle() => SetVisible(!IsVisible);

    /// <summary>
    /// Sets the shared switch explicitly. Also the entry point for tooling (and for the build-side
    /// verification of the performance readout), so it must stay the single writer of the state.
    /// </summary>
    public static void SetVisible(bool visible)
    {
        if (IsVisible == visible)
        {
            return;
        }

        IsVisible = visible;
        VisibilityChanged?.Invoke(IsVisible);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void CreateInstance()
    {
        if (instance != null)
        {
            return;
        }

        var toggleObject = new GameObject(nameof(RuntimeDebugDisplayToggle));
        DontDestroyOnLoad(toggleObject);
        instance = toggleObject.AddComponent<RuntimeDebugDisplayToggle>();
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        DontDestroyOnLoad(gameObject);
    }

    private void Update()
    {
        var keyboard = Keyboard.current;
        if (keyboard == null || !keyboard.dKey.wasPressedThisFrame)
        {
            return;
        }

        var controlPressed = keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed;
        var altPressed = keyboard.leftAltKey.isPressed || keyboard.rightAltKey.isPressed;
        if (controlPressed && altPressed)
        {
            Toggle();
        }
    }
}
