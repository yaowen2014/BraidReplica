using System;
using System.Collections.Generic;
using UnityEngine;

public enum GamePauseReason
{
    SystemMenu,
    SceneTransition,
    HighPriorityFlow
}

public static class GamePauseService
{
    private static readonly HashSet<int> Tokens = new();
    private static int nextTokenId;
    private static float previousTimeScale = 1f;

    public static bool IsPaused => Tokens.Count > 0;

    /// <summary>
    /// Drops pause state left behind by a previous Play session. Unity does not reset
    /// <see cref="Time.timeScale"/> when Play Mode starts, so a token that was never
    /// released would otherwise freeze the next session. Called by
    /// <c>PlayModeTimeScaleGuard</c> before and after every Play session.
    /// </summary>
    public static void ResetForPlayMode()
    {
        Tokens.Clear();
        previousTimeScale = 1f;
    }

    public static IDisposable Acquire(GamePauseReason reason)
    {
        if (Tokens.Count == 0)
        {
            previousTimeScale = Time.timeScale;
            Time.timeScale = 0f;
            AudioListener.pause = true;
        }

        var id = ++nextTokenId;
        Tokens.Add(id);
        return new PauseToken(id);
    }

    private sealed class PauseToken : IDisposable
    {
        private readonly int id;
        private bool released;

        public PauseToken(int id) => this.id = id;

        public void Dispose()
        {
            if (released)
            {
                return;
            }

            released = true;
            if (!Tokens.Remove(id) || Tokens.Count > 0)
            {
                return;
            }

            Time.timeScale = previousTimeScale <= 0f ? 1f : previousTimeScale;
            AudioListener.pause = false;
        }
    }
}
