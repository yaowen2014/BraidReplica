using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

[DefaultExecutionOrder(-900)]
public sealed class LevelSceneBootstrap : MonoBehaviour
{
    private void Start()
    {
        SystemMenuController.EnsureExists();
        PositionPlayerAtResolvedDoor();
        LevelTransitionManager.NotifySceneBootstrapComplete(SceneManager.GetActiveScene());
    }

    private void PositionPlayerAtResolvedDoor()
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
        var hasTransitionContext = LevelTransitionContext.TryConsume(out var transitionData);
        if (TryPositionPlayerAtRequestedSpawnPoint(activeScene, player, hasTransitionContext, transitionData))
        {
            return;
        }

        var doors = FindObjectsByType<LevelDoor>(FindObjectsSortMode.None);
        if (doors.Length == 0)
        {
            Debug.LogError($"[LevelSceneBootstrap] Scene '{activeScene.path}' has no LevelDoor components.");
            return;
        }

        Array.Sort(doors, CompareByNameThenPosition);
        ValidateDoorConfiguration(activeScene, doors);

        var resolvedDoor = ResolveDoor(activeScene, doors, hasTransitionContext, transitionData);
        if (resolvedDoor == null)
        {
            Debug.LogError($"[LevelSceneBootstrap] Scene '{activeScene.path}' could not resolve a door for player placement.");
            return;
        }

        ValidateMutualReturn(activeScene, resolvedDoor, hasTransitionContext, transitionData);

        SetPlayerEntryPosition(player, ResolvePlayerEntryPosition(activeScene, player, resolvedDoor));
    }

    private static bool TryPositionPlayerAtRequestedSpawnPoint(
        Scene activeScene,
        PlayerController player,
        bool hasTransitionContext,
        LevelTransitionContext.TransitionData transitionData)
    {
        if (!hasTransitionContext || !transitionData.HasTargetSpawnPointId)
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(transitionData.TargetLevel) &&
            !string.Equals(transitionData.TargetLevel, activeScene.path, StringComparison.Ordinal))
        {
            Debug.LogWarning(
                $"[LevelSceneBootstrap] Requested spawn point '{transitionData.TargetSpawnPointId}' targets " +
                $"'{transitionData.TargetLevel}', not active scene '{activeScene.path}'. Falling back to the default entry.");
            return false;
        }

        var spawnPoints = FindObjectsByType<LevelSpawnPoint>(FindObjectsSortMode.None);
        Array.Sort(spawnPoints, CompareByNameThenPosition);
        for (var i = 0; i < spawnPoints.Length; i++)
        {
            if (string.Equals(spawnPoints[i].SpawnPointId, transitionData.TargetSpawnPointId, StringComparison.Ordinal))
            {
                SetPlayerEntryPosition(player, spawnPoints[i].SpawnPosition);
                return true;
            }
        }

        Debug.LogWarning(
            $"[LevelSceneBootstrap] Requested spawn point '{transitionData.TargetSpawnPointId}' was not found in " +
            $"scene '{activeScene.path}'. Falling back to the default entry.");
        return false;
    }

    private static void SetPlayerEntryPosition(PlayerController player, Vector3 position)
    {
        player.transform.position = position;
        Physics2D.SyncTransforms();

        var body = player.GetComponent<Rigidbody2D>();
        if (body != null)
        {
            body.linearVelocity = Vector2.zero;
            body.angularVelocity = 0f;
        }
    }

    private static Vector3 ResolvePlayerEntryPosition(Scene activeScene, PlayerController player, LevelDoor resolvedDoor)
    {
        var fallbackPosition = resolvedDoor.EntryPosition;
        if (!resolvedDoor.TryGetEntryBottomY(out var doorBottomY))
        {
            Debug.LogWarning(
                $"[LevelSceneBootstrap] Door '{resolvedDoor.name}' in scene '{activeScene.path}' has no active trigger collider. " +
                "Using the door transform center as the player entry position.");
            return fallbackPosition;
        }

        var playerCollider = FindPrimaryPlayerCollider(player);
        if (playerCollider == null)
        {
            Debug.LogWarning(
                $"[LevelSceneBootstrap] Player '{player.name}' has no active non-trigger Collider2D. " +
                "Using the door transform center as the player entry position.");
            return fallbackPosition;
        }

        var playerBottomOffset = player.transform.position.y - playerCollider.bounds.min.y;
        return new Vector3(fallbackPosition.x, doorBottomY + playerBottomOffset, fallbackPosition.z);
    }

    private static Collider2D FindPrimaryPlayerCollider(PlayerController player)
    {
        var rootCollider = player.GetComponent<Collider2D>();
        if (IsActiveSolidCollider(rootCollider))
        {
            return rootCollider;
        }

        var colliders = player.GetComponentsInChildren<Collider2D>(true);
        Collider2D selectedCollider = null;
        var selectedDistance = float.PositiveInfinity;
        var selectedSortKey = string.Empty;
        var validColliderCount = 0;
        for (var i = 0; i < colliders.Length; i++)
        {
            var candidate = colliders[i];
            if (!IsActiveSolidCollider(candidate))
            {
                continue;
            }

            validColliderCount++;
            var distance = (candidate.transform.position - player.transform.position).sqrMagnitude;
            var sortKey = GetColliderSortKey(candidate);
            if (selectedCollider == null || distance < selectedDistance ||
                (Mathf.Approximately(distance, selectedDistance) && string.CompareOrdinal(sortKey, selectedSortKey) < 0))
            {
                selectedCollider = candidate;
                selectedDistance = distance;
                selectedSortKey = sortKey;
            }
        }

        if (validColliderCount > 1)
        {
            Debug.LogWarning(
                $"[LevelSceneBootstrap] Player '{player.name}' has {validColliderCount} active non-trigger Collider2D components " +
                $"outside its root. Using '{selectedSortKey}' as the closest deterministic entry collider.");
        }

        return selectedCollider;
    }

    private static bool IsActiveSolidCollider(Collider2D collider2D)
    {
        return collider2D != null && collider2D.enabled && collider2D.gameObject.activeInHierarchy && !collider2D.isTrigger;
    }

    private static string GetColliderSortKey(Collider2D collider2D)
    {
        var transform = collider2D.transform;
        var path = transform.name;
        while (transform.parent != null)
        {
            transform = transform.parent;
            path = transform.name + "/" + path;
        }

        var colliders = collider2D.GetComponents<Collider2D>();
        var componentIndex = Array.IndexOf(colliders, collider2D);
        return $"{path}:{collider2D.GetType().FullName}:{componentIndex}";
    }

    private static LevelDoor ResolveDoor(
        Scene activeScene,
        LevelDoor[] doors,
        bool hasTransitionContext,
        LevelTransitionContext.TransitionData transitionData)
    {
        if (!hasTransitionContext || !transitionData.HasDoorEntry)
        {
            return FindDefaultDoor(activeScene, doors);
        }

        if (!string.IsNullOrWhiteSpace(transitionData.TargetLevel) &&
            !string.Equals(transitionData.TargetLevel, activeScene.path, StringComparison.Ordinal))
        {
            Debug.LogWarning(
                $"[LevelSceneBootstrap] Consumed door transition from '{transitionData.SourceDoorName}', " +
                $"but target level '{transitionData.TargetLevel}' does not match active scene '{activeScene.path}'. " +
                "Falling back to the default door.");
            return FindDefaultDoor(activeScene, doors);
        }

        if (!transitionData.HasTargetDoorId)
        {
            Debug.LogWarning(
                $"[LevelSceneBootstrap] Door '{transitionData.SourceDoorName}' did not specify a target door. " +
                "Falling back to the default door.");
            return FindDefaultDoor(activeScene, doors);
        }

        for (var i = 0; i < doors.Length; i++)
        {
            if (string.Equals(doors[i].DoorId, transitionData.TargetDoorId, StringComparison.Ordinal))
            {
                return doors[i];
            }
        }

        Debug.LogWarning(
            $"[LevelSceneBootstrap] Door '{transitionData.SourceDoorName}' requested target door '{transitionData.TargetDoorId}' " +
            $"in scene '{activeScene.path}', but it was not found. Falling back to the default door.");
        return FindDefaultDoor(activeScene, doors);
    }

    private static LevelDoor FindDefaultDoor(Scene activeScene, LevelDoor[] doors)
    {
        LevelDoor firstDefault = null;
        for (var i = 0; i < doors.Length; i++)
        {
            if (!doors[i].IsDefaultEntry)
            {
                continue;
            }

            if (firstDefault == null)
            {
                firstDefault = doors[i];
                continue;
            }

            Debug.LogWarning(
                $"[LevelSceneBootstrap] Scene '{activeScene.path}' has multiple default doors. " +
                $"Using '{firstDefault.name}' and ignoring '{doors[i].name}'.");
        }

        if (firstDefault == null)
        {
            Debug.LogError($"[LevelSceneBootstrap] Scene '{activeScene.path}' is missing a default door.");
        }

        return firstDefault;
    }

    private static void ValidateDoorConfiguration(Scene activeScene, LevelDoor[] doors)
    {
        var doorIds = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < doors.Length; i++)
        {
            var door = doors[i];
            if (string.IsNullOrWhiteSpace(door.DoorId))
            {
                Debug.LogError($"[LevelSceneBootstrap] Scene '{activeScene.path}' has a door '{door.name}' with a missing doorId.");
                continue;
            }

            if (!doorIds.Add(door.DoorId))
            {
                Debug.LogError(
                    $"[LevelSceneBootstrap] Scene '{activeScene.path}' has duplicate doorId '{door.DoorId}'. " +
                    $"Door '{door.name}' conflicts with another door in the same scene.");
            }
        }
    }

    private static void ValidateMutualReturn(
        Scene activeScene,
        LevelDoor resolvedDoor,
        bool hasTransitionContext,
        LevelTransitionContext.TransitionData transitionData)
    {
        if (!hasTransitionContext || !transitionData.HasDoorEntry || resolvedDoor == null)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(transitionData.SourceLevel) || string.IsNullOrWhiteSpace(transitionData.SourceDoorId))
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(transitionData.SourceMapId))
        {
            var returnsToSourceMap = string.Equals(resolvedDoor.TargetMapId, transitionData.SourceMapId, StringComparison.Ordinal);
            var returnsToSourceDoorByMap = string.Equals(resolvedDoor.TargetDoorId, transitionData.SourceDoorId, StringComparison.Ordinal);
            if (returnsToSourceMap && returnsToSourceDoorByMap)
            {
                return;
            }

            Debug.LogWarning(
                $"[LevelSceneBootstrap] Door '{resolvedDoor.name}' in scene '{activeScene.path}' does not form a mutual return path. " +
                $"Expected targetMapId='{transitionData.SourceMapId}' and targetDoorId='{transitionData.SourceDoorId}', " +
                $"but got targetMapId='{resolvedDoor.TargetMapId}' and targetDoorId='{resolvedDoor.TargetDoorId}'.");
            return;
        }

        var returnsToSourceLevel = string.Equals(resolvedDoor.TargetLevel, transitionData.SourceLevel, StringComparison.Ordinal);
        var returnsToSourceDoor = string.Equals(resolvedDoor.TargetDoorId, transitionData.SourceDoorId, StringComparison.Ordinal);
        if (returnsToSourceLevel && returnsToSourceDoor)
        {
            return;
        }

        Debug.LogWarning(
            $"[LevelSceneBootstrap] Door '{resolvedDoor.name}' in scene '{activeScene.path}' does not form a mutual return path. " +
            $"Expected targetLevel='{transitionData.SourceLevel}' and targetDoorId='{transitionData.SourceDoorId}', " +
            $"but got targetLevel='{resolvedDoor.TargetLevel}' and targetDoorId='{resolvedDoor.TargetDoorId}'.");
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
