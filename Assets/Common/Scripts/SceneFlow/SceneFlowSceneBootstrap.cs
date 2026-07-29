using UnityEngine;
using UnityEngine.SceneManagement;
using System;
using System.Linq;

[DefaultExecutionOrder(-900)]
[DisallowMultipleComponent]
public sealed class SceneFlowSceneBootstrap : MonoBehaviour
{
    // Resolves door-based entries for MainEntry and World scenes before signaling readiness.
    private void Start()
    {
        SystemMenuController.EnsureExists();
        var activeScene = SceneManager.GetActiveScene();
        if (LevelTransitionContext.TryConsume(out var transitionData))
        {
            TryPositionPlayerAtTargetDoor(activeScene, transitionData);
        }

        LevelTransitionManager.NotifySceneBootstrapComplete(activeScene);
    }
    private static bool TryPositionPlayerAtTargetDoor(Scene activeScene, LevelTransitionContext.TransitionData transitionData)
    {
        if (!transitionData.HasDoorEntry || !transitionData.HasTargetDoorId)
        {
            return false;
        }

        var player = FindObjectsByType<PlayerController>(FindObjectsSortMode.None)
            .Where(candidate => candidate != null && candidate.gameObject.scene == activeScene)
            .OrderBy(candidate => candidate.name, StringComparer.Ordinal)
            .ThenBy(candidate => candidate.transform.position.x)
            .FirstOrDefault();
        if (player == null)
        {
            Debug.LogError($"[SceneFlowEntry] Scene '{activeScene.path}' has no PlayerController for target door '{transitionData.TargetDoorId}'.");
            return false;
        }

        var targetDoor = FindObjectsByType<LevelDoor>(FindObjectsSortMode.None)
            .Where(candidate => candidate != null && candidate.gameObject.scene == activeScene &&
                                string.Equals(candidate.DoorId, transitionData.TargetDoorId, StringComparison.Ordinal))
            .OrderBy(candidate => candidate.name, StringComparer.Ordinal)
            .ThenBy(candidate => candidate.transform.position.x)
            .FirstOrDefault();
        if (targetDoor == null)
        {
            Debug.LogError(
                $"[SceneFlowEntry] Scene '{activeScene.path}' has no LevelDoor with doorId '{transitionData.TargetDoorId}'. " +
                "Keeping the scene's predefined player position.");
            return false;
        }

        var position = targetDoor.EntryPosition;
        if (targetDoor.TryGetEntryBottomY(out var doorBottomY))
        {
            var playerCollider = player.GetComponent<Collider2D>();
            if (playerCollider != null && !playerCollider.isTrigger)
            {
                var playerBottomOffset = player.transform.position.y - playerCollider.bounds.min.y;
                position.y = doorBottomY + playerBottomOffset;
            }
        }

        player.transform.position = position;
        Physics2D.SyncTransforms();
        var body = player.GetComponent<Rigidbody2D>();
        if (body != null)
        {
            body.linearVelocity = Vector2.zero;
            body.angularVelocity = 0f;
        }

        return true;
    }
}
