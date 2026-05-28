using System;
using UnityEngine;

public static class ClimbDebugLogSampling
{
    public static float UpdateLogSampleIntervalSeconds { get; set; } = 2f;

    private static int updateChainScopeDepth;
    private static bool currentUpdateChainShouldLog;
    private static float nextUpdateChainLogTime;

    public static bool ShouldLogCurrentMessage => updateChainScopeDepth == 0 || currentUpdateChainShouldLog;

    public static Scope BeginUpdateChain(bool debugEnabled)
    {
        var shouldLog = false;
        if (debugEnabled)
        {
            var now = Time.unscaledTime;
            if (now >= nextUpdateChainLogTime)
            {
                nextUpdateChainLogTime = now + UpdateLogSampleIntervalSeconds;
                shouldLog = true;
            }
        }

        return new Scope(shouldLog);
    }

    public readonly struct Scope : IDisposable
    {
        private readonly bool previousShouldLog;

        public Scope(bool shouldLog)
        {
            previousShouldLog = currentUpdateChainShouldLog;
            updateChainScopeDepth++;
            currentUpdateChainShouldLog = shouldLog;
        }

        public void Dispose()
        {
            updateChainScopeDepth--;
            currentUpdateChainShouldLog = updateChainScopeDepth > 0 && previousShouldLog;
        }
    }
}
