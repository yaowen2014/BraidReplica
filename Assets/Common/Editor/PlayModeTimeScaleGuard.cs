using UnityEditor;
using UnityEngine;

/// <summary>
/// <see cref="Time.timeScale"/> is engine-global and Unity does not reset it when Play Mode
/// starts, so a pause state left over from an earlier session silently freezes the next one:
/// <c>FixedUpdate</c> stops running (the player floats, enemies freeze) while <c>Update</c>
/// keeps running, which makes the scene look stuck rather than paused.
///
/// This guard clears that leftover state before and after every Play session, and also when
/// the editor reloads its script assemblies.
/// </summary>
[InitializeOnLoad]
public static class PlayModeTimeScaleGuard
{
    static PlayModeTimeScaleGuard()
    {
        ResetTimeState();
        EditorApplication.playModeStateChanged += HandlePlayModeStateChanged;
    }

    private static void HandlePlayModeStateChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.ExitingEditMode ||
            state == PlayModeStateChange.EnteredEditMode)
        {
            ResetTimeState();
        }
    }

    private static void ResetTimeState()
    {
        Time.timeScale = 1f;
        AudioListener.pause = false;
        GamePauseService.ResetForPlayMode();
    }
}
