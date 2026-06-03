using System;
using UnityEngine;
using UnityEngine.SceneManagement;

[DefaultExecutionOrder(-900)]
public sealed class LevelSceneBootstrap : MonoBehaviour
{
    private void Start()
    {
        PositionPlayerAtResolvedSpawnPoint();
    }

    private void PositionPlayerAtResolvedSpawnPoint()
    {
        var activeScene = SceneManager.GetActiveScene();
        var players = FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
        if (players.Length == 0)
        {
            Debug.LogError($"[LevelSceneBootstrap] Scene '{activeScene.path}' has no PlayerController to place.");
            return;
        }

        Array.Sort(players, CompareByNameThenPosition);
        if (players.Length > 1)
        {
            Debug.LogError(
                $"[LevelSceneBootstrap] Scene '{activeScene.path}' has multiple players ({players.Length}). " +
                $"Using '{players[0].name}' as the placement target.");
        }

        var player = players[0];
        var spawnPoints = FindObjectsByType<LevelSpawnPoint>(FindObjectsSortMode.None);
        if (spawnPoints.Length == 0)
        {
            Debug.LogError($"[LevelSceneBootstrap] Scene '{activeScene.path}' has no LevelSpawnPoint components.");
            return;
        }

        Array.Sort(spawnPoints, CompareByNameThenPosition);

        var hasTransitionContext = LevelTransitionContext.TryConsume(out var transitionData);
        var resolvedSpawnPoint = ResolveSpawnPoint(activeScene, spawnPoints, hasTransitionContext, transitionData);
        if (resolvedSpawnPoint == null)
        {
            Debug.LogError($"[LevelSceneBootstrap] Scene '{activeScene.path}' could not resolve a spawn point for player placement.");
            return;
        }

        player.transform.position = resolvedSpawnPoint.SpawnPosition;
        var body = player.GetComponent<Rigidbody2D>();
        if (body != null)
        {
            body.linearVelocity = Vector2.zero;
            body.angularVelocity = 0f;
        }
    }

    private static LevelSpawnPoint ResolveSpawnPoint(
        Scene activeScene,
        LevelSpawnPoint[] spawnPoints,
        bool hasTransitionContext,
        LevelTransitionContext.TransitionData transitionData)
    {
        var defaultSpawnPoint = FindDefaultSpawnPoint(activeScene, spawnPoints);
        if (!hasTransitionContext || !transitionData.HasDoorEntry)
        {
            return defaultSpawnPoint;
        }

        if (!string.IsNullOrWhiteSpace(transitionData.TargetLevel) &&
            !string.Equals(transitionData.TargetLevel, activeScene.path, StringComparison.Ordinal))
        {
            Debug.LogWarning(
                $"[LevelSceneBootstrap] Consumed door transition from '{transitionData.SourceDoorName}', " +
                $"but target level '{transitionData.TargetLevel}' does not match active scene '{activeScene.path}'. " +
                "Falling back to the default spawn point.");
            return defaultSpawnPoint;
        }

        if (!transitionData.HasTargetSpawnPointId)
        {
            Debug.LogWarning(
                $"[LevelSceneBootstrap] Door '{transitionData.SourceDoorName}' did not specify a target spawn point. " +
                "Falling back to the default spawn point.");
            return defaultSpawnPoint;
        }

        for (var i = 0; i < spawnPoints.Length; i++)
        {
            if (string.Equals(spawnPoints[i].SpawnPointId, transitionData.TargetSpawnPointId, StringComparison.Ordinal))
            {
                return spawnPoints[i];
            }
        }

        Debug.LogWarning(
            $"[LevelSceneBootstrap] Door '{transitionData.SourceDoorName}' requested spawn point '{transitionData.TargetSpawnPointId}' " +
            $"in scene '{activeScene.path}', but it was not found. Falling back to the default spawn point.");
        return defaultSpawnPoint;
    }

    private static LevelSpawnPoint FindDefaultSpawnPoint(Scene activeScene, LevelSpawnPoint[] spawnPoints)
    {
        LevelSpawnPoint firstDefault = null;
        for (var i = 0; i < spawnPoints.Length; i++)
        {
            if (!spawnPoints[i].IsDefault)
            {
                continue;
            }

            if (firstDefault == null)
            {
                firstDefault = spawnPoints[i];
                continue;
            }

            Debug.LogWarning(
                $"[LevelSceneBootstrap] Scene '{activeScene.path}' has multiple default spawn points. " +
                $"Using '{firstDefault.name}' and ignoring '{spawnPoints[i].name}'.");
        }

        if (firstDefault == null)
        {
            Debug.LogError($"[LevelSceneBootstrap] Scene '{activeScene.path}' is missing a default spawn point.");
        }

        return firstDefault;
    }

    private static int CompareByNameThenPosition(Component left, Component right)
    {
        var nameComparison = string.CompareOrdinal(left.name, right.name);
        if (nameComparison != 0)
        {
            return nameComparison;
        }

        return left.transform.position.x.CompareTo(right.transform.position.x);
    }
}
