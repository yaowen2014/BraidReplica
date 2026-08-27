using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Provides the shared runtime switch for optional on-screen debugging displays.
/// New displays should listen to <see cref="VisibilityChanged"/> or read
/// <see cref="IsVisible"/>, rather than defining another shortcut.
/// </summary>
public sealed class RuntimeDebugDisplayToggle : MonoBehaviour
{
    private static RuntimeDebugDisplayToggle instance;

    public static bool IsVisible { get; private set; }
    public static event Action<bool> VisibilityChanged;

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
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        var keyboard = Keyboard.current;
        if (keyboard == null || !keyboard.dKey.wasPressedThisFrame)
        {
            return;
        }

        var controlPressed = keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed;
        var altPressed = keyboard.leftAltKey.isPressed || keyboard.rightAltKey.isPressed;
        if (controlPressed && altPressed)
        {
            IsVisible = !IsVisible;
            VisibilityChanged?.Invoke(IsVisible);
        }
#endif
    }
}
