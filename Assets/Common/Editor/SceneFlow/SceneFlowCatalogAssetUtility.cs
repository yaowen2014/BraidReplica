using System.IO;
using UnityEditor;
using UnityEngine;

public static class SceneFlowCatalogAssetUtility
{
    public const string DefaultCatalogAssetPath = "Assets/Common/Resources/SceneFlow/SceneFlowCatalog.asset";

    [MenuItem("Tools/Braid Replica/Scene Flow/Create Default Catalog")]
    public static void CreateDefaultCatalog()
    {
        var existing = AssetDatabase.LoadAssetAtPath<SceneFlowCatalog>(DefaultCatalogAssetPath);
        if (existing != null)
        {
            Selection.activeObject = existing;
            EditorGUIUtility.PingObject(existing);
            Debug.Log($"[SceneFlow] Default catalog already exists at '{DefaultCatalogAssetPath}'.");
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(DefaultCatalogAssetPath) ?? "Assets");
        var catalog = ScriptableObject.CreateInstance<SceneFlowCatalog>();
        AssetDatabase.CreateAsset(catalog, DefaultCatalogAssetPath);
        AssetDatabase.SaveAssets();
        Selection.activeObject = catalog;
        EditorGUIUtility.PingObject(catalog);
        Debug.Log($"[SceneFlow] Created default catalog at '{DefaultCatalogAssetPath}'. Configure it before building.");
    }
}
