using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// A4 tooling for the BGM source assignment (plan §3.14, scheme C): creates the catalog asset,
/// wires the BackgroundMusic prefab with the PCM implementation (switch off by default), places the
/// per-level instance, and validates the catalog.
///
/// Idempotent and non-destructive: existing assets and prefabs keep their authored values; the tool
/// only adds what is missing.
/// </summary>
public static class BgmCatalogAssetUtility
{
    private const string CatalogPath = "Assets/Common/Resources/Audio/BgmCatalog.asset";
    private const string PrefabPath = "Assets/Common/Prefabs/Audio/BackgroundMusic.prefab";
    private const string LevelScenePath = "Assets/Scenes/Main/World2/Levels/World2-ThreeEasyPieces.unity";
    private const string StreamingRelativePath = "Audio/BGM/downstream.ogg";
    private const string LevelMapId = "world2_three_easy_pieces";
    private const string MenuPrefix = "Tools/Braid Replica/Audio/";

    [MenuItem(MenuPrefix + "Ensure Bgm Catalog")]
    public static void EnsureCatalog()
    {
        var catalog = AssetDatabase.LoadAssetAtPath<BgmCatalog>(CatalogPath);
        if (catalog == null)
        {
            EnsureFolder(Path.GetDirectoryName(CatalogPath)?.Replace('\\', '/'));
            catalog = ScriptableObject.CreateInstance<BgmCatalog>();
            AssetDatabase.CreateAsset(catalog, CatalogPath);
            Debug.Log($"[BgmCatalog] created {CatalogPath}");
        }

        var entries = new List<BgmCatalogEntry>(catalog.Entries);
        var existing = false;
        for (var index = 0; index < entries.Count; index++)
        {
            if (entries[index] != null && entries[index].MapId == LevelMapId)
            {
                existing = true;
                break;
            }
        }

        if (!existing)
        {
            var entry = new BgmCatalogEntry();
            entry.Configure(
                LevelMapId,
                string.Empty,
                string.Empty,
                BgmSourceKind.StreamingOgg,
                null,
                StreamingRelativePath,
                0.75f,
                0.5f,
                0.5f);
            entries.Add(entry);
            catalog.SetEntries(entries);
            EditorUtility.SetDirty(catalog);
            Debug.Log($"[BgmCatalog] added entry {LevelMapId} -> {StreamingRelativePath} (streaming, plan A5)");
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }

    [MenuItem(MenuPrefix + "Ensure Background Music Wiring")]
    public static void EnsureWiring()
    {
        EnsurePrefabWiring();
        EnsureLevelInstance();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }

    [MenuItem(MenuPrefix + "Validate Bgm Catalog")]
    public static void ValidateCatalog()
    {
        var failures = new List<string>();
        var warnings = new List<string>();
        var catalog = AssetDatabase.LoadAssetAtPath<BgmCatalog>(CatalogPath);
        if (catalog == null)
        {
            Debug.LogError($"[BgmCatalog] validate: {CatalogPath} is missing. Run 'Ensure Bgm Catalog'.");
            return;
        }

        var sceneFlow = SceneFlowCatalog.LoadDefault();
        var seenKeys = new HashSet<string>();
        var entries = catalog.Entries;
        for (var index = 0; index < entries.Count; index++)
        {
            var entry = entries[index];
            if (entry == null)
            {
                failures.Add($"entry {index} is null");
                continue;
            }

            var hasMapKey = !string.IsNullOrEmpty(entry.MapId);
            var hasSceneKey = !string.IsNullOrEmpty(entry.ScenePath);
            if (!hasMapKey && !hasSceneKey)
            {
                failures.Add($"entry {index} has neither a map id nor a scene path");
            }

            if (hasMapKey)
            {
                if (!seenKeys.Add("map:" + entry.MapId))
                {
                    failures.Add($"duplicate map id '{entry.MapId}'");
                }

                if (sceneFlow == null || !sceneFlow.TryGetMap(entry.MapId, out _))
                {
                    failures.Add($"map id '{entry.MapId}' is not in {SceneFlowCatalog.DefaultResourcePath}");
                }
            }

            if (hasSceneKey)
            {
                if (!seenKeys.Add("scene:" + entry.ScenePath))
                {
                    failures.Add($"duplicate scene path '{entry.ScenePath}'");
                }

                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(entry.ScenePath) == null)
                {
                    failures.Add($"scene path '{entry.ScenePath}' does not exist");
                }
            }

            switch (entry.SourceKind)
            {
                case BgmSourceKind.StreamingOgg:
                    var path = entry.StreamingRelativePath;
                    if (string.IsNullOrEmpty(path))
                    {
                        failures.Add($"'{entry.MapId}{entry.ScenePath}': streaming entry has no path");
                        break;
                    }

                    var absolute = Path.Combine(Application.streamingAssetsPath, path.Replace('/', Path.DirectorySeparatorChar));
                    if (!File.Exists(absolute))
                    {
                        warnings.Add($"'{entry.MapId}{entry.ScenePath}': streaming source '{path}' is not present under StreamingAssets yet");
                    }
                    else
                    {
                        warnings.Add($"'{entry.MapId}{entry.ScenePath}': streaming playback lands in A5 (source: {path})");
                    }

                    break;
                case BgmSourceKind.ResidentAudioClip:
                    if (entry.ResidentClip == null)
                    {
                        failures.Add($"'{entry.MapId}{entry.ScenePath}': resident entry has no AudioClip");
                    }

                    break;
                case BgmSourceKind.None:
                    warnings.Add($"'{entry.MapId}{entry.ScenePath}': entry has no source kind");
                    break;
            }

            if (hasMapKey && sceneFlow != null && sceneFlow.TryGetMap(entry.MapId, out var map) && !string.IsNullOrEmpty(map.ScenePath))
            {
                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(map.ScenePath) == null)
                {
                    failures.Add($"scene '{map.ScenePath}' for map id '{entry.MapId}' does not exist");
                }
                else if (!SceneHasBackgroundMusic(map.ScenePath))
                {
                    warnings.Add($"'{map.ScenePath}' has a catalog entry but no BackgroundMusic instance");
                }
            }
        }

        foreach (var failure in failures)
        {
            Debug.LogError($"[BgmCatalog] validate: {failure}");
        }

        foreach (var warning in warnings)
        {
            Debug.LogWarning($"[BgmCatalog] validate: {warning}");
        }

        Debug.Log(failures.Count == 0
            ? $"[BgmCatalog] validate OK ({entries.Count} entries, {warnings.Count} warnings)"
            : $"[BgmCatalog] validate FAILED ({failures.Count} errors, {warnings.Count} warnings)");
    }

    private static void EnsurePrefabWiring()
    {
        var contents = PrefabUtility.LoadPrefabContents(PrefabPath);
        if (contents == null)
        {
            throw new FileNotFoundException($"missing '{PrefabPath}'");
        }

        try
        {
            if (contents.GetComponent<AudioSource>() == null)
            {
                contents.AddComponent<AudioSource>();
            }

            var changed = false;
            var createdOutput = false;
            if (contents.GetComponent<PcmAudioOutput>() == null)
            {
                contents.AddComponent<PcmAudioOutput>();
                createdOutput = true;
            }

            var createdPlayer = false;
            if (contents.GetComponent<PcmAudioService>() == null)
            {
                contents.AddComponent<PcmAudioService>();
                changed = true;
            }

            if (contents.GetComponent<BgmPcmVoicePlayer>() == null)
            {
                contents.AddComponent<BgmPcmVoicePlayer>();
                createdPlayer = true;
            }

            // The PCM stream gets its own AudioSource: the legacy player uses the one on the root,
            // and the A/B switch must not have the two fighting over a single source.
            const string streamSourceName = "PcmStreamSource";
            var streamSourceTransform = contents.transform.Find(streamSourceName);
            if (streamSourceTransform == null)
            {
                streamSourceTransform = new GameObject(streamSourceName).transform;
                streamSourceTransform.SetParent(contents.transform, false);
                changed = true;
            }

            var streamSource = streamSourceTransform.GetComponent<AudioSource>();
            if (streamSource == null)
            {
                streamSource = streamSourceTransform.gameObject.AddComponent<AudioSource>();
                changed = true;
            }

            streamSource.playOnAwake = false;
            streamSource.loop = true;
            streamSource.spatialBlend = 0f;

            var output = contents.GetComponent<PcmAudioOutput>();
            var serialized = new SerializedObject(output);
            var overrideProperty = serialized.FindProperty("outputSourceOverride");
            if (overrideProperty.objectReferenceValue == null)
            {
                overrideProperty.objectReferenceValue = streamSource;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                changed = true;
            }

            // Always save: Unity itself may have inserted a RequireComponent dependency while the
            // prefab contents were loading (e.g. PcmAudioService for BgmPcmVoicePlayer), and that
            // auto-added component only reaches the asset when we write the contents back.
            PrefabUtility.SaveAsPrefabAsset(contents, PrefabPath);
            Debug.Log(
                $"[BgmCatalog] wired {PrefabPath}: output={createdOutput} player={createdPlayer} changed={changed} " +
                $"service={contents.GetComponent<PcmAudioService>() != null} streamSource={streamSourceName} (usePcmBgm stays off)");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(contents);
        }
    }

    private static void EnsureLevelInstance()
    {
        if (SceneHasBackgroundMusic(LevelScenePath))
        {
            Debug.Log($"[BgmCatalog] {LevelScenePath} already has a BackgroundMusic instance");
            return;
        }

        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab == null)
        {
            throw new FileNotFoundException($"missing '{PrefabPath}'");
        }

        // Additive open/close keeps whatever the user has open untouched, and saving only this
        // scene avoids the "save current scene?" prompt entirely.
        var scene = EditorSceneManager.OpenScene(LevelScenePath, OpenSceneMode.Additive);
        try
        {
            var instance = PrefabUtility.InstantiatePrefab(prefab, scene) as GameObject;
            if (instance == null)
            {
                throw new InvalidDataException($"could not instantiate {PrefabPath} in {LevelScenePath}");
            }

            instance.transform.position = Vector3.zero;
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[BgmCatalog] added BackgroundMusic instance to {LevelScenePath}");
        }
        finally
        {
            EditorSceneManager.CloseScene(scene, true);
        }
    }

    private static bool SceneHasBackgroundMusic(string scenePath)
    {
        var scene = SceneManager.GetSceneByPath(scenePath);
        var opened = scene.IsValid();
        if (!opened)
        {
            scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
        }

        try
        {
            var roots = scene.GetRootGameObjects();
            for (var index = 0; index < roots.Length; index++)
            {
                if (roots[index].GetComponentInChildren<BgmPcmVoicePlayer>(true) != null ||
                    roots[index].GetComponentInChildren<BackgroundMusicRewindPlayer>(true) != null)
                {
                    return true;
                }
            }

            return false;
        }
        finally
        {
            if (!opened)
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }
    }

    private static void EnsureFolder(string folderPath)
    {
        if (string.IsNullOrEmpty(folderPath) || AssetDatabase.IsValidFolder(folderPath))
        {
            return;
        }

        var parent = Path.GetDirectoryName(folderPath)?.Replace('\\', '/');
        var leaf = Path.GetFileName(folderPath);
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, leaf);
    }
}
