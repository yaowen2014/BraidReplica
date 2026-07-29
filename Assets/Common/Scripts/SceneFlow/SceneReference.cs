using System;
using UnityEngine;

[Serializable]
public sealed class SceneReference
{
    [SerializeField] private string scenePath;

#if UNITY_EDITOR
    [SerializeField] private UnityEditor.SceneAsset sceneAsset;
#endif

    public string ScenePath => scenePath ?? string.Empty;

    internal void Normalize()
    {
        scenePath = scenePath?.Trim() ?? string.Empty;

#if UNITY_EDITOR
        if (sceneAsset != null)
        {
            scenePath = UnityEditor.AssetDatabase.GetAssetPath(sceneAsset)?.Trim() ?? string.Empty;
        }
#endif
    }
}
