using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class SceneFlowCatalogMigrationUtility
{
    private const string DefaultCatalogAssetPath = "Assets/Common/Resources/SceneFlow/SceneFlowCatalog.asset";

    [MenuItem("Tools/Braid Replica/Scene Flow/Sync Catalog Scenes to Build Settings")]
    public static void SyncCatalogScenesToBuildSettings()
    {
        var catalog = AssetDatabase.LoadAssetAtPath<SceneFlowCatalog>(DefaultCatalogAssetPath);
        if (catalog == null)
        {
            Debug.LogError($"[SceneFlow] No default catalog exists at '{DefaultCatalogAssetPath}'.");
            return;
        }

        var buildScenes = EditorBuildSettings.scenes.ToList();
        var existingPaths = new HashSet<string>(buildScenes.Select(scene => scene.path), StringComparer.Ordinal);
        var addedPaths = new List<string>();
        var existingPathsInCatalog = new List<string>();
        var invalidPaths = new List<string>();

        for (var i = 0; i < catalog.Maps.Count; i++)
        {
            var map = catalog.Maps[i];
            if (map == null || string.IsNullOrWhiteSpace(map.ScenePath))
            {
                continue;
            }

            var scenePath = map.ScenePath.Trim();
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath) == null)
            {
                invalidPaths.Add($"{map.MapId}: {scenePath}");
                continue;
            }

            if (existingPaths.Contains(scenePath))
            {
                existingPathsInCatalog.Add($"{map.MapId}: {scenePath}");
                continue;
            }

            buildScenes.Add(new EditorBuildSettingsScene(scenePath, true));
            existingPaths.Add(scenePath);
            addedPaths.Add($"{map.MapId}: {scenePath}");
        }

        if (addedPaths.Count > 0)
        {
            EditorBuildSettings.scenes = buildScenes.ToArray();
            AssetDatabase.SaveAssets();
        }

        Debug.Log(
            $"[SceneFlow] Build Settings sync complete. Added: {addedPaths.Count}; " +
            $"already present: {existingPathsInCatalog.Count}; invalid: {invalidPaths.Count}.\n" +
            FormatSyncPaths("Added", addedPaths) +
            FormatSyncPaths("Invalid", invalidPaths));
    }

    [MenuItem("Tools/Braid Replica/Scene Flow/Ensure Scene Bootstrap Components")]
    public static void EnsureSceneBootstrapComponents()
    {
        var catalog = AssetDatabase.LoadAssetAtPath<SceneFlowCatalog>(DefaultCatalogAssetPath);
        if (catalog == null)
        {
            Debug.LogError($"[SceneFlow] No default catalog exists at '{DefaultCatalogAssetPath}'.");
            return;
        }

        var openedScenes = new List<Scene>();
        var addedCount = 0;
        var existingCount = 0;
        var invalidCount = 0;
        try
        {
            for (var i = 0; i < catalog.Maps.Count; i++)
            {
                var map = catalog.Maps[i];
                if (map == null || string.IsNullOrWhiteSpace(map.ScenePath) ||
                    AssetDatabase.LoadAssetAtPath<SceneAsset>(map.ScenePath) == null)
                {
                    if (map != null && !string.IsNullOrWhiteSpace(map.ScenePath))
                    {
                        invalidCount++;
                    }
                    continue;
                }

                var scene = SceneManager.GetSceneByPath(map.ScenePath);
                if (!scene.isLoaded)
                {
                    scene = EditorSceneManager.OpenScene(map.ScenePath, OpenSceneMode.Additive);
                    openedScenes.Add(scene);
                }

                var expectedType = map.MapType == MapType.Level
                    ? typeof(LevelSceneBootstrap)
                    : typeof(SceneFlowSceneBootstrap);
                var found = false;
                var roots = scene.GetRootGameObjects();
                for (var rootIndex = 0; rootIndex < roots.Length && !found; rootIndex++)
                {
                    found = roots[rootIndex].GetComponentInChildren(expectedType, true) != null;
                }

                if (found)
                {
                    existingCount++;
                    continue;
                }

                var bootstrap = new GameObject(expectedType == typeof(LevelSceneBootstrap)
                    ? "LevelSceneBootstrap"
                    : "SceneFlowSceneBootstrap");
                SceneManager.MoveGameObjectToScene(bootstrap, scene);
                Undo.RegisterCreatedObjectUndo(bootstrap, "Add Scene Flow Bootstrap");
                bootstrap.AddComponent(expectedType);
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                addedCount++;
            }
        }
        finally
        {
            for (var i = openedScenes.Count - 1; i >= 0; i--)
            {
                EditorSceneManager.CloseScene(openedScenes[i], removeScene: true);
            }
        }

        Debug.Log($"[SceneFlow] Bootstrap component sync complete. Added: {addedCount}; already present: {existingCount}; invalid scenes: {invalidCount}.");
    }

    [MenuItem("Tools/Braid Replica/Scene Flow/Sync Scene Reference Assets")]
    public static void SyncSceneReferenceAssets()
    {
        var catalog = AssetDatabase.LoadAssetAtPath<SceneFlowCatalog>(DefaultCatalogAssetPath);
        if (catalog == null)
        {
            Debug.LogError($"[SceneFlow] No default catalog exists at '{DefaultCatalogAssetPath}'.");
            return;
        }

        var serializedCatalog = new SerializedObject(catalog);
        var syncedCount = 0;
        var invalidCount = 0;
        syncedCount += SyncSceneReference(serializedCatalog.FindProperty("mainEntry")?.FindPropertyRelative("scenePath"), ref invalidCount);

        var worlds = serializedCatalog.FindProperty("worlds");
        for (var worldIndex = 0; worldIndex < worlds.arraySize; worldIndex++)
        {
            var world = worlds.GetArrayElementAtIndex(worldIndex);
            syncedCount += SyncSceneReference(world.FindPropertyRelative("scenePath"), ref invalidCount);

            var levels = world.FindPropertyRelative("levels");
            for (var levelIndex = 0; levelIndex < levels.arraySize; levelIndex++)
            {
                var level = levels.GetArrayElementAtIndex(levelIndex);
                syncedCount += SyncSceneReference(level.FindPropertyRelative("scenePath"), ref invalidCount);
            }
        }

        if (serializedCatalog.ApplyModifiedPropertiesWithoutUndo())
        {
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
        }

        Debug.Log($"[SceneFlow] Synchronized {syncedCount} scene references; {invalidCount} paths could not be resolved.");
    }

    [MenuItem("Tools/Braid Replica/Scene Flow/Migrate Legacy Level Doors")]
    public static void MigrateLegacyLevelDoors()
    {
        var catalog = AssetDatabase.LoadAssetAtPath<SceneFlowCatalog>(DefaultCatalogAssetPath);
        if (catalog == null)
        {
            Debug.LogError($"[SceneFlow] No default catalog exists at '{DefaultCatalogAssetPath}'.");
            return;
        }

        var mapIdsByScenePath = new Dictionary<string, string>();
        for (var i = 0; i < catalog.Maps.Count; i++)
        {
            var map = catalog.Maps[i];
            if (map != null && !string.IsNullOrWhiteSpace(map.ScenePath) && !string.IsNullOrWhiteSpace(map.MapId))
            {
                mapIdsByScenePath[map.ScenePath] = map.MapId;
            }
        }

        var openedScenes = new List<Scene>();
        var migratedDoorCount = 0;
        try
        {
            for (var i = 0; i < catalog.Maps.Count; i++)
            {
                var map = catalog.Maps[i];
                if (map == null || string.IsNullOrWhiteSpace(map.ScenePath))
                {
                    continue;
                }

                var scene = SceneManager.GetSceneByPath(map.ScenePath);
                if (!scene.isLoaded)
                {
                    scene = EditorSceneManager.OpenScene(map.ScenePath, OpenSceneMode.Additive);
                    openedScenes.Add(scene);
                }

                var changed = false;
                var roots = scene.GetRootGameObjects();
                for (var rootIndex = 0; rootIndex < roots.Length; rootIndex++)
                {
                    var doors = roots[rootIndex].GetComponentsInChildren<LevelDoor>(true);
                    for (var doorIndex = 0; doorIndex < doors.Length; doorIndex++)
                    {
                        var door = doors[doorIndex];
                        if (!string.IsNullOrWhiteSpace(door.TargetMapId) || string.IsNullOrWhiteSpace(door.TargetLevel) ||
                            !mapIdsByScenePath.TryGetValue(door.TargetLevel, out var targetMapId))
                        {
                            continue;
                        }

                        var serializedDoor = new SerializedObject(door);
                        serializedDoor.FindProperty("targetMapId").stringValue = targetMapId;
                        serializedDoor.ApplyModifiedPropertiesWithoutUndo();
                        changed = true;
                        migratedDoorCount++;
                    }
                }

                if (changed)
                {
                    EditorSceneManager.MarkSceneDirty(scene);
                }
            }
        }
        finally
        {
            for (var i = openedScenes.Count - 1; i >= 0; i--)
            {
                EditorSceneManager.CloseScene(openedScenes[i], removeScene: true);
            }
        }

        Debug.Log($"[SceneFlow] Migrated {migratedDoorCount} legacy LevelDoor targetLevel references. Review and save dirty scenes.");
    }

    private static int SyncSceneReference(SerializedProperty sceneReference, ref int invalidCount)
    {
        if (sceneReference == null)
        {
            return 0;
        }

        var scenePath = sceneReference.FindPropertyRelative("scenePath");
        var sceneAsset = sceneReference.FindPropertyRelative("sceneAsset");
        if (scenePath == null || sceneAsset == null)
        {
            return 0;
        }

        var asset = sceneAsset.objectReferenceValue as SceneAsset;
        if (asset == null && !string.IsNullOrWhiteSpace(scenePath.stringValue))
        {
            asset = AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath.stringValue.Trim());
            if (asset == null)
            {
                invalidCount++;
                return 0;
            }

            sceneAsset.objectReferenceValue = asset;
        }

        if (asset == null)
        {
            return 0;
        }

        var resolvedPath = AssetDatabase.GetAssetPath(asset);
        if (!string.Equals(scenePath.stringValue, resolvedPath, System.StringComparison.Ordinal))
        {
            scenePath.stringValue = resolvedPath;
        }

        return 1;
    }

    private static string FormatSyncPaths(string label, IReadOnlyList<string> paths)
    {
        if (paths.Count == 0)
        {
            return string.Empty;
        }

        return $"{label}:\n- {string.Join("\n- ", paths)}\n";
    }
}
