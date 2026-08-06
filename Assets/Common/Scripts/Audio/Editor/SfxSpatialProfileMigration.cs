using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class SfxSpatialProfileMigration
{
    public const string DefaultProfileAssetPath = "Assets/Common/Resources/Audio/DefaultSfxSpatialProfile.asset";

    [MenuItem("Tools/Audio/Create Default SFX Spatial Profile")]
    public static SfxSpatialProfile EnsureDefaultProfile()
    {
        var profile = AssetDatabase.LoadAssetAtPath<SfxSpatialProfile>(DefaultProfileAssetPath);
        if (profile != null)
        {
            return profile;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(DefaultProfileAssetPath));
        profile = ScriptableObject.CreateInstance<SfxSpatialProfile>();
        AssetDatabase.CreateAsset(profile, DefaultProfileAssetPath);
        AssetDatabase.SaveAssets();
        return profile;
    }

    [MenuItem("Tools/Audio/Migrate Non-BGM Audio Sources To SFX Profiles")]
    public static void MigrateAll()
    {
        EnsureDefaultProfile();
        var changedPrefabCount = 0;
        var addedBindingCount = 0;
        var prefabPaths = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Common/Prefabs" })
            .Select(AssetDatabase.GUIDToAssetPath)
            .OrderBy(path => path);

        foreach (var prefabPath in prefabPaths)
        {
            var root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                if (root.GetComponentInChildren<BackgroundMusicRewindPlayer>(true) != null)
                {
                    continue;
                }

                var changed = false;
                foreach (var audioSource in root.GetComponentsInChildren<AudioSource>(true))
                {
                    if (audioSource.GetComponent<SfxSpatialProfileBinding>() != null)
                    {
                        continue;
                    }

                    audioSource.gameObject.AddComponent<SfxSpatialProfileBinding>();
                    changed = true;
                    addedBindingCount++;
                }

                if (changed)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                    changedPrefabCount++;
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[SfxSpatialProfileMigration] Added {addedBindingCount} binding(s) across {changedPrefabCount} prefab(s).");
    }
}
