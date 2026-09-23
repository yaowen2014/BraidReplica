using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Level BGM tooling (Issue #222): keeps a single source of truth for the tracks
/// (<c>Assets/Audios/Maps/BGMs/*.ogg</c>), mirrors them into StreamingAssets for the PCM path,
/// fills the level → track catalog, wires every level scene, and validates the result.
///
/// Everything is idempotent: existing assets and authored values are kept, the tools only add what
/// is missing.
/// </summary>
public static class BgmCatalogAssetUtility
{
    private const string CatalogPath = "Assets/Common/Resources/Audio/BgmCatalog.asset";
    private const string PrefabPath = "Assets/Common/Prefabs/Audio/BackgroundMusic.prefab";
    private const string SourceFolder = "Assets/Audios/Maps/BGMs";
    private const string StreamingFolder = "Assets/StreamingAssets/Audio/BGM";
    private const string StreamingRelativeFolder = "Audio/BGM";
    private const string MenuPrefix = "Tools/Braid Replica/Audio/";

    /// <summary>Level → track, keyed by the SceneFlowCatalog map id (Issue #222).</summary>
    private static readonly string[] LevelMapIds =
    {
        "main_entry",
        "world2_entry",
        "world3_entry",
        "world2_three_easy_pieces",
        "world2_the_cloud_bridge",
        "world2_hunt",
        "world2_leap_of_faith",
        "world3_the_pit",
        "world3_there_and_back_again",
        "world3_phase",
        "world3_tight_channel",
        "world3_ireservable",
        "world3_tingling",
        "world3_the_ground_beneath_her_feet"
    };

    private static readonly string[] LevelTrackFiles =
    {
        "maenam.ogg",
        "maenam.ogg",
        "maenam.ogg",
        "downstream.ogg",
        "downstream.ogg",
        "lullaby_set.ogg",
        "lullaby_set.ogg",
        "windchime_chiming.ogg",
        "tell_it_by_heart.ogg",
        "romanesca.ogg",
        "tell_it_by_heart.ogg",
        "tell_it_by_heart.ogg",
        "the_darkening_ground.ogg",
        "tell_it_by_heart.ogg"
    };

    [MenuItem(MenuPrefix + "Sync BGM To StreamingAssets")]
    public static void SyncBgmToStreamingAssets()
    {
        var sourceAbsolute = ToAbsolute(SourceFolder);
        var streamingAbsolute = ToAbsolute(StreamingFolder);
        if (!Directory.Exists(sourceAbsolute))
        {
            Debug.LogError($"[BgmCatalog] source folder '{SourceFolder}' is missing.");
            return;
        }

        Directory.CreateDirectory(streamingAbsolute);
        var copied = 0;
        var removed = 0;

        foreach (var sourcePath in Directory.GetFiles(sourceAbsolute, "*.ogg"))
        {
            var destination = Path.Combine(streamingAbsolute, Path.GetFileName(sourcePath));
            if (!NeedsCopy(sourcePath, destination))
            {
                continue;
            }

            File.Copy(sourcePath, destination, true);
            copied++;
        }

        // Generated copies have no other owner, so a track that disappeared from the source folder
        // must disappear here too (otherwise a removed track keeps playing).
        foreach (var streamingPath in Directory.GetFiles(streamingAbsolute, "*.ogg"))
        {
            var sourceCounterpart = Path.Combine(sourceAbsolute, Path.GetFileName(streamingPath));
            if (File.Exists(sourceCounterpart))
            {
                continue;
            }

            File.Delete(streamingPath);
            if (File.Exists(streamingPath + ".meta"))
            {
                File.Delete(streamingPath + ".meta");
            }

            removed++;
        }

        AssetDatabase.Refresh();
        Debug.Log($"[BgmCatalog] synced {SourceFolder} -> {StreamingFolder} (copied {copied}, removed {removed})");
    }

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
        var added = 0;
        for (var index = 0; index < LevelMapIds.Length; index++)
        {
            var mapId = LevelMapIds[index];
            var relativePath = StreamingRelativeFolder + "/" + LevelTrackFiles[index];
            var existing = entries.Find(entry => entry != null && entry.MapId == mapId);
            if (existing != null)
            {
                continue;
            }

            var entry = new BgmCatalogEntry();
            entry.Configure(mapId, string.Empty, string.Empty, BgmSourceKind.StreamingOgg, null, relativePath, 0.75f, 0.5f, 0.5f);
            entries.Add(entry);
            added++;
        }

        if (added > 0)
        {
            catalog.SetEntries(entries);
            EditorUtility.SetDirty(catalog);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[BgmCatalog] catalog entries: {entries.Count} (added {added})");
    }

    [MenuItem(MenuPrefix + "Ensure Background Music Wiring")]
    public static void EnsureWiring()
    {
        EnsurePrefabWiring();
        EnsureLevelInstances();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }

    /// <summary>
    /// Adds the BackgroundMusic instance to every level scene that has a catalog entry, turns the PCM
    /// path on, and removes the retired native player from the instance (the prefab keeps it for the
    /// KC013/KC028/KC062 knowledge checks).
    /// </summary>
    [MenuItem(MenuPrefix + "Ensure Level BackgroundMusic Instances")]
    public static void EnsureLevelInstances()
    {
        var sceneFlow = SceneFlowCatalog.LoadDefault();
        if (sceneFlow == null)
        {
            Debug.LogError("[BgmCatalog] SceneFlowCatalog is missing; cannot wire level scenes.");
            return;
        }

        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab == null)
        {
            Debug.LogError($"[BgmCatalog] missing '{PrefabPath}'.");
            return;
        }

        var touched = 0;
        for (var index = 0; index < LevelMapIds.Length; index++)
        {
            var mapId = LevelMapIds[index];
            if (!sceneFlow.TryGetMap(mapId, out var map) || string.IsNullOrEmpty(map.ScenePath))
            {
                Debug.LogError($"[BgmCatalog] map id '{mapId}' is not in the SceneFlowCatalog.");
                continue;
            }

            if (ApplyToScene(map.ScenePath, prefab))
            {
                touched++;
            }
        }

        Debug.Log($"[BgmCatalog] level wiring: {touched} scene(s) changed (of {LevelMapIds.Length})");
    }

    [MenuItem(MenuPrefix + "Validate Level Bgm Wiring")]
    public static void ValidateLevelBgm()
    {
        var failures = new List<string>();
        var warnings = new List<string>();
        var catalog = AssetDatabase.LoadAssetAtPath<BgmCatalog>(CatalogPath);
        var sceneFlow = SceneFlowCatalog.LoadDefault();

        if (catalog == null)
        {
            failures.Add($"catalog '{CatalogPath}' is missing (run Ensure Bgm Catalog)");
        }

        for (var index = 0; index < LevelMapIds.Length; index++)
        {
            var mapId = LevelMapIds[index];
            var trackFile = LevelTrackFiles[index];
            if (!File.Exists(Path.Combine(ToAbsolute(SourceFolder), trackFile)))
            {
                failures.Add($"'{mapId}': source track 'Assets/Audios/Maps/BGMs/{trackFile}' is missing");
            }

            if (!File.Exists(Path.Combine(ToAbsolute(StreamingFolder), trackFile)))
            {
                failures.Add($"'{mapId}': StreamingAssets copy '{trackFile}' is missing (run Sync BGM To StreamingAssets)");
            }

            if (catalog != null)
            {
                BgmCatalogEntry entry = null;
                var allEntries = catalog.Entries;
                for (var entryIndex = 0; entryIndex < allEntries.Count && entry == null; entryIndex++)
                {
                    if (allEntries[entryIndex] != null && allEntries[entryIndex].MapId == mapId)
                    {
                        entry = allEntries[entryIndex];
                    }
                }

                if (entry == null)
                {
                    failures.Add($"'{mapId}': no catalog entry");
                }
                else if (entry.SourceKind != BgmSourceKind.StreamingOgg ||
                         !entry.StreamingRelativePath.EndsWith(trackFile, System.StringComparison.Ordinal))
                {
                    failures.Add($"'{mapId}': catalog entry points at '{entry.StreamingRelativePath}' (expected {trackFile})");
                }
            }

            if (sceneFlow == null || !sceneFlow.TryGetMap(mapId, out var map) || string.IsNullOrEmpty(map.ScenePath))
            {
                failures.Add($"'{mapId}': not registered in the SceneFlowCatalog");
                continue;
            }

            var issues = InspectScene(map.ScenePath);
            if (!issues.HasBackgroundMusic)
            {
                failures.Add($"'{map.ScenePath}': no BackgroundMusic instance (run Ensure Level BackgroundMusic Instances)");
                continue;
            }

            if (!issues.PcmEnabled)
            {
                failures.Add($"'{map.ScenePath}': BackgroundMusic has usePcmBgm off");
            }

            if (issues.HasLegacyPlayer)
            {
                warnings.Add($"'{map.ScenePath}': still has the retired BackgroundMusicRewindPlayer");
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
            ? $"[BgmCatalog] level BGM validate OK ({LevelMapIds.Length} levels, {warnings.Count} warnings)"
            : $"[BgmCatalog] level BGM validate FAILED ({failures.Count} errors, {warnings.Count} warnings)");
    }

    private static bool ApplyToScene(string scenePath, GameObject prefab)
    {
        var scene = SceneManager.GetSceneByPath(scenePath);
        var alreadyOpen = scene.IsValid() && scene.isLoaded;
        if (!alreadyOpen)
        {
            scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
        }

        try
        {
            var changed = false;
            var player = FindInScene<BgmPcmVoicePlayer>(scene);
            if (player == null)
            {
                var instance = PrefabUtility.InstantiatePrefab(prefab, scene) as GameObject;
                if (instance == null)
                {
                    Debug.LogError($"[BgmCatalog] could not instantiate BackgroundMusic in '{scenePath}'.");
                    return false;
                }

                instance.transform.position = Vector3.zero;
                player = instance.GetComponentInChildren<BgmPcmVoicePlayer>(true);
                changed = true;
            }

            if (player != null)
            {
                var serialized = new SerializedObject(player);
                var usePcm = serialized.FindProperty("usePcmBgm");
                if (usePcm != null && !usePcm.boolValue)
                {
                    usePcm.boolValue = true;
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                    changed = true;
                }

                var legacy = player.GetComponent<BackgroundMusicRewindPlayer>();
                if (legacy != null)
                {
                    // Records a removed-component override on the prefab instance: the game path is
                    // PCM-only, while the prefab keeps the legacy player for the KC scenes.
                    Object.DestroyImmediate(legacy, true);
                    changed = true;
                }
            }

            if (changed)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }

            return changed;
        }
        finally
        {
            if (!alreadyOpen)
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }
    }

    private static SceneIssues InspectScene(string scenePath)
    {
        var scene = SceneManager.GetSceneByPath(scenePath);
        var alreadyOpen = scene.IsValid() && scene.isLoaded;
        if (!alreadyOpen)
        {
            scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
        }

        try
        {
            var player = FindInScene<BgmPcmVoicePlayer>(scene);
            var issues = new SceneIssues
            {
                HasBackgroundMusic = player != null,
                HasLegacyPlayer = player != null && player.GetComponent<BackgroundMusicRewindPlayer>() != null
            };

            if (player != null)
            {
                var serialized = new SerializedObject(player);
                var usePcm = serialized.FindProperty("usePcmBgm");
                issues.PcmEnabled = usePcm != null && usePcm.boolValue;
            }

            return issues;
        }
        finally
        {
            if (!alreadyOpen)
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }
    }

    private static T FindInScene<T>(Scene scene) where T : Component
    {
        var roots = scene.GetRootGameObjects();
        for (var index = 0; index < roots.Length; index++)
        {
            var found = roots[index].GetComponentInChildren<T>(true);
            if (found != null)
            {
                return found;
            }
        }

        return null;
    }

    private static bool NeedsCopy(string sourcePath, string destinationPath)
    {
        if (!File.Exists(destinationPath))
        {
            return true;
        }

        var source = new FileInfo(sourcePath);
        var destination = new FileInfo(destinationPath);
        return source.Length != destination.Length || source.LastWriteTimeUtc != destination.LastWriteTimeUtc;
    }

    private static string ToAbsolute(string assetPath) =>
        Path.Combine(Directory.GetParent(Application.dataPath)!.FullName, assetPath.Replace('/', Path.DirectorySeparatorChar));

    private struct SceneIssues
    {
        public bool HasBackgroundMusic;
        public bool PcmEnabled;
        public bool HasLegacyPlayer;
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

            if (contents.GetComponent<PcmAudioService>() == null)
            {
                contents.AddComponent<PcmAudioService>();
                changed = true;
            }

            var createdPlayer = false;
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

            PrefabUtility.SaveAsPrefabAsset(contents, PrefabPath);
            Debug.Log(
                $"[BgmCatalog] wired {PrefabPath}: output={createdOutput} player={createdPlayer} changed={changed} " +
                $"service={contents.GetComponent<PcmAudioService>() != null} streamSource={streamSourceName}");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(contents);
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

/// <summary>Keeps the generated StreamingAssets mirror in sync on import (source folder only).</summary>
public sealed class BgmStreamingAssetsPostprocessor : AssetPostprocessor
{
    private const string SourceFolder = "Assets/Audios/Maps/BGMs/";

    private static void OnPostprocessAllAssets(
        string[] importedAssets,
        string[] deletedAssets,
        string[] movedAssets,
        string[] movedFromAssetPaths)
    {
        if (!TouchesSourceFolder(importedAssets) && !TouchesSourceFolder(deletedAssets) &&
            !TouchesSourceFolder(movedAssets) && !TouchesSourceFolder(movedFromAssetPaths))
        {
            return;
        }

        EditorApplication.delayCall += BgmCatalogAssetUtility.SyncBgmToStreamingAssets;
    }

    private static bool TouchesSourceFolder(string[] paths)
    {
        for (var index = 0; index < paths.Length; index++)
        {
            if (paths[index] != null && paths[index].StartsWith(SourceFolder, System.StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>Builds always carry the generated StreamingAssets mirror of the BGM tracks.</summary>
public sealed class BgmStreamingAssetsBuildHook : IPreprocessBuildWithReport
{
    public int callbackOrder => 0;

    public void OnPreprocessBuild(BuildReport report) => BgmCatalogAssetUtility.SyncBgmToStreamingAssets();
}
