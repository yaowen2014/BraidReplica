#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class CollectibleEditorUtility
{
    public static void SynchronizeEditorState(Collectible collectible)
    {
        if (collectible == null)
        {
            return;
        }

        var wasUpdated = false;
        var currentScenePath = collectible.gameObject.scene.path?.Trim() ?? string.Empty;
        if (!string.IsNullOrWhiteSpace(currentScenePath) &&
            !string.Equals(collectible.EditorLevelId, currentScenePath, StringComparison.Ordinal))
        {
            collectible.EditorLevelId = currentScenePath;
            wasUpdated = true;
        }

        var currentObjectKey = GetCurrentObjectKey(collectible.gameObject);
        if (string.IsNullOrWhiteSpace(collectible.EditorCollectibleId))
        {
            collectible.EditorCollectibleId = Guid.NewGuid().ToString("N");
            wasUpdated = true;
        }

        if (!string.IsNullOrWhiteSpace(currentObjectKey))
        {
            if (string.IsNullOrWhiteSpace(collectible.EditorObjectKey))
            {
                collectible.EditorObjectKey = currentObjectKey;
                wasUpdated = true;
            }
            else if (!string.Equals(collectible.EditorObjectKey, currentObjectKey, StringComparison.Ordinal))
            {
                collectible.EditorObjectKey = currentObjectKey;
                collectible.EditorCollectibleId = Guid.NewGuid().ToString("N");
                wasUpdated = true;
            }
        }

        if (!wasUpdated)
        {
            return;
        }

        EditorUtility.SetDirty(collectible);
        if (collectible.gameObject.scene.IsValid() && !string.IsNullOrWhiteSpace(collectible.gameObject.scene.path))
        {
            EditorSceneManager.MarkSceneDirty(collectible.gameObject.scene);
        }
    }

    private static string GetCurrentObjectKey(GameObject gameObject)
    {
        var globalObjectId = GlobalObjectId.GetGlobalObjectIdSlow(gameObject);
        var serializedObjectKey = globalObjectId.ToString();
        return serializedObjectKey?.Trim() ?? string.Empty;
    }
}
#endif
