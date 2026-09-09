#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class FragmentCollectionEditorUtility
{
    private const string ResourcesDirectory = "Assets/Common/Resources/Fragments";
    private const string CollectionAssetPath = ResourcesDirectory + "/FragmentCollection.asset";
    private const string MigrationMapAssetPath = ResourcesDirectory + "/FragmentMigrationMap.asset";
    private const string SceneFlowCatalogAssetPath = "Assets/Common/Resources/SceneFlow/SceneFlowCatalog.asset";
    private const string World2PuzzlesAssetPath = "Assets/Images/Environment/Collectibles/World2-Puzzles.png";
    private const string World3PuzzlesAssetPath = "Assets/Images/Environment/Collectibles/World3-Puzzles.png";

    [MenuItem("Tools/Fragments/Create Or Update First Batch (World 2 / Leap Of Faith)")]
    public static void CreateOrUpdateFirstBatch()
    {
        Directory.CreateDirectory(ResourcesDirectory);

        var collection = LoadOrCreateCollection();
        var spritesByName = AssetDatabase.LoadAllAssetsAtPath(World2PuzzlesAssetPath)
            .OfType<Sprite>()
            .ToDictionary(sprite => sprite.name, sprite => sprite, System.StringComparer.Ordinal);

        var definitions = new List<FragmentDefinition>();
        for (var index = 1; index <= 12; index++)
        {
            var uncollectedName = $"World2-Fragment-{index:D2}-Uncollected";
            var collectedName = $"World2-Fragment-{index:D2}-Collected";
            if (!spritesByName.TryGetValue(uncollectedName, out var uncollectedSprite) ||
                !spritesByName.TryGetValue(collectedName, out var collectedSprite))
            {
                Debug.LogError($"[Fragments] Missing first-batch sprite pair '{uncollectedName}' / '{collectedName}'.");
                return;
            }

            definitions.Add(new FragmentDefinition(
                $"fragment_world2_{index:D3}",
                2,
                "world2_leap_of_faith",
                index,
                uncollectedSprite,
                collectedSprite));
        }

        ReplaceDefinitionsForWorld(collection, 2, definitions);
        EditorUtility.SetDirty(collection);
        LoadOrCreateMigrationMap();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        ValidateFragmentConfiguration();
        Selection.activeObject = collection;
        Debug.Log("[Fragments] Created or updated 12 first-batch fragment definitions for World 2 / Map world2_leap_of_faith.");
    }

    [MenuItem("Tools/Fragments/Create Or Update World 3 Batch")]
    public static void CreateOrUpdateWorld3Batch()
    {
        Directory.CreateDirectory(ResourcesDirectory);

        var collection = LoadOrCreateCollection();
        var spritesByName = AssetDatabase.LoadAllAssetsAtPath(World3PuzzlesAssetPath)
            .OfType<Sprite>()
            .ToDictionary(sprite => sprite.name, sprite => sprite, System.StringComparer.Ordinal);

        if (!TryCollectCatalogSceneAssignments(out var assignments, out var assignmentErrors))
        {
            LogAssignmentErrors(assignmentErrors);
            return;
        }

        var definitions = new List<FragmentDefinition>();
        for (var index = 1; index <= 12; index++)
        {
            var uncollectedName = $"World3-Fragment-{index:D2}-Uncollected";
            var collectedName = $"World3-Fragment-{index:D2}-Collected";
            if (!spritesByName.TryGetValue(uncollectedName, out var uncollectedSprite) ||
                !spritesByName.TryGetValue(collectedName, out var collectedSprite))
            {
                Debug.LogError($"[Fragments] Missing World 3 sprite pair '{uncollectedName}' / '{collectedName}'.");
                return;
            }

            var fragmentId = $"fragment_world3_{index:D3}";
            if (!assignments.TryGetValue(fragmentId, out var map))
            {
                Debug.LogError($"[Fragments] Cannot create '{fragmentId}': no Collectible with this FragmentId was found in a SceneFlowCatalog scene.");
                return;
            }

            definitions.Add(new FragmentDefinition(
                fragmentId,
                map.WorldId,
                map.MapId,
                index,
                uncollectedSprite,
                collectedSprite));
        }

        ReplaceDefinitionsForWorld(collection, 3, definitions);
        EditorUtility.SetDirty(collection);
        LoadOrCreateMigrationMap();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        ValidateFragmentConfiguration();
        Selection.activeObject = collection;
        Debug.Log("[Fragments] Created or updated 12 World 3 fragment definitions using SceneFlowCatalog map assignments.");
    }

    [MenuItem("Tools/Fragments/Repair Fragment Map Assignments From Scene Flow Catalog")]
    public static void RepairFragmentMapAssignmentsFromSceneFlowCatalog()
    {
        var collection = AssetDatabase.LoadAssetAtPath<FragmentCollection>(CollectionAssetPath);
        if (collection == null)
        {
            Debug.LogError($"[Fragments] Missing FragmentCollection at '{CollectionAssetPath}'.");
            return;
        }

        if (!TryCollectCatalogSceneAssignments(out var assignments, out var assignmentErrors))
        {
            LogAssignmentErrors(assignmentErrors);
            return;
        }

        var serializedCollection = new SerializedObject(collection);
        var fragments = serializedCollection.FindProperty("fragments");
        var changedCount = 0;
        var missingAssignments = new List<string>();
        for (var index = 0; index < fragments.arraySize; index++)
        {
            var definition = fragments.GetArrayElementAtIndex(index);
            var fragmentIdProperty = definition.FindPropertyRelative("fragmentId");
            var fragmentId = fragmentIdProperty.stringValue?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(fragmentId))
            {
                continue;
            }

            if (!assignments.TryGetValue(fragmentId, out var map))
            {
                missingAssignments.Add(fragmentId);
                continue;
            }

            var worldIdProperty = definition.FindPropertyRelative("worldId");
            var mapIdProperty = definition.FindPropertyRelative("mapId");
            if (worldIdProperty.intValue == map.WorldId && string.Equals(mapIdProperty.stringValue?.Trim(), map.MapId, System.StringComparison.Ordinal))
            {
                continue;
            }

            worldIdProperty.intValue = map.WorldId;
            mapIdProperty.stringValue = map.MapId;
            changedCount++;
        }

        if (changedCount > 0)
        {
            serializedCollection.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(collection);
            AssetDatabase.SaveAssets();
        }

        foreach (var fragmentId in missingAssignments.OrderBy(id => id, System.StringComparer.Ordinal))
        {
            Debug.LogWarning($"[Fragments] '{fragmentId}' was not changed because it does not appear in a SceneFlowCatalog scene.", collection);
        }

        ValidateFragmentConfiguration();
        Selection.activeObject = collection;
        Debug.Log($"[Fragments] Repaired {changedCount} fragment map assignment(s) from SceneFlowCatalog.", collection);
    }

    [MenuItem("Tools/Fragments/Validate Fragment Configuration")]
    public static void ValidateFragmentConfiguration()
    {
        var errorCount = 0;
        var collection = AssetDatabase.LoadAssetAtPath<FragmentCollection>(CollectionAssetPath);
        if (collection == null)
        {
            Debug.LogError($"[Fragments] Missing FragmentCollection at '{CollectionAssetPath}'.");
            return;
        }

        var catalog = AssetDatabase.LoadAssetAtPath<SceneFlowCatalog>(SceneFlowCatalogAssetPath);
        if (catalog == null)
        {
            Debug.LogError($"[Fragments] Missing SceneFlowCatalog at '{SceneFlowCatalogAssetPath}'.");
            errorCount++;
        }

        var definitionErrors = collection.ValidateDefinitions(catalog);
        for (var i = 0; i < definitionErrors.Count; i++)
        {
            Debug.LogError($"[Fragments] {definitionErrors[i]}", collection);
            errorCount++;
        }

        var migrationMap = AssetDatabase.LoadAssetAtPath<FragmentMigrationMap>(MigrationMapAssetPath);
        if (migrationMap == null)
        {
            Debug.LogError($"[Fragments] Missing FragmentMigrationMap at '{MigrationMapAssetPath}'.");
            errorCount++;
        }
        else
        {
            var migrationErrors = migrationMap.ValidateEntries(collection);
            for (var i = 0; i < migrationErrors.Count; i++)
            {
                Debug.LogError($"[Fragments] {migrationErrors[i]}", migrationMap);
                errorCount++;
            }
        }

        if (catalog != null)
        {
            errorCount += ValidateSceneCollectibles(collection, catalog);
        }
        if (errorCount == 0)
        {
            Debug.Log($"[Fragments] Validation passed for {collection.Fragments.Count} fragment definitions.", collection);
        }
        else
        {
            Debug.LogError($"[Fragments] Validation failed with {errorCount} error(s).", collection);
        }
    }

    [MenuItem("Tools/Fragments/Run Repository Verification")]
    public static void RunRepositoryVerification()
    {
        const string verificationSlotName = "fragment_system_verification";
        const string verificationFragmentId = "fragment_world2_001";
        var previousSlotName = CollectibleSaveSlotContext.CurrentSlotName;

        try
        {
            CollectibleSaveSlotContext.SetCurrentSlot(verificationSlotName);
            FragmentStateRepository.DeleteSlotData(verificationSlotName);
            CollectibleSaveSlotContext.RefreshCurrentSlot();

            if (!FragmentStateRepository.TryGetDefinition(verificationFragmentId, out var verificationDefinition))
            {
                throw new System.InvalidOperationException($"Missing verification FragmentId '{verificationFragmentId}'.");
            }

            var expectedLevelTotal = FragmentStateRepository.GetDefinitions(
                verificationDefinition.WorldId,
                verificationDefinition.MapId).Count;

            if (FragmentStateRepository.IsCollected(verificationFragmentId))
            {
                throw new System.InvalidOperationException("A new verification slot unexpectedly contains a collected fragment.");
            }

            if (!FragmentStateRepository.TryGetCurrentSprite(verificationFragmentId, out var uncollectedSprite) || uncollectedSprite == null)
            {
                throw new System.InvalidOperationException("Failed to resolve the verification fragment's uncollected sprite.");
            }

            if (!FragmentStateRepository.TryMarkCollected(verificationFragmentId))
            {
                throw new System.InvalidOperationException("The first fragment collection did not succeed.");
            }

            if (!FragmentStateRepository.IsCollected(verificationFragmentId) || FragmentStateRepository.TryMarkCollected(verificationFragmentId))
            {
                throw new System.InvalidOperationException("Fragment collection is not idempotent.");
            }

            var progress = FragmentStateRepository.GetProgress(
                verificationDefinition.WorldId,
                verificationDefinition.MapId);
            if (progress.TotalCount != expectedLevelTotal || progress.CollectedCount != 1)
            {
                throw new System.InvalidOperationException(
                    $"Unexpected verification progress '{progress.CollectedCount}/{progress.TotalCount}' for '{verificationDefinition.MapId}'.");
            }

            if (!FragmentStateRepository.TryGetCurrentSprite(verificationFragmentId, out var collectedSprite) ||
                collectedSprite == null || collectedSprite == uncollectedSprite)
            {
                throw new System.InvalidOperationException("The verification fragment did not switch to its collected sprite.");
            }

            Debug.Log("[Fragments] Repository verification passed: initial state, collection, idempotency, progress, and sprite switching.");
        }
        finally
        {
            FragmentStateRepository.DeleteSlotData(verificationSlotName);
            CollectibleSaveSlotContext.SetCurrentSlot(previousSlotName);
        }
    }

    private static FragmentCollection LoadOrCreateCollection()
    {
        var collection = AssetDatabase.LoadAssetAtPath<FragmentCollection>(CollectionAssetPath);
        if (collection != null)
        {
            return collection;
        }

        collection = ScriptableObject.CreateInstance<FragmentCollection>();
        AssetDatabase.CreateAsset(collection, CollectionAssetPath);
        return collection;
    }

    private static FragmentMigrationMap LoadOrCreateMigrationMap()
    {
        var migrationMap = AssetDatabase.LoadAssetAtPath<FragmentMigrationMap>(MigrationMapAssetPath);
        if (migrationMap != null)
        {
            return migrationMap;
        }

        migrationMap = ScriptableObject.CreateInstance<FragmentMigrationMap>();
        AssetDatabase.CreateAsset(migrationMap, MigrationMapAssetPath);
        return migrationMap;
    }

    private static void ReplaceDefinitionsForWorld(
        FragmentCollection collection,
        int worldId,
        IEnumerable<FragmentDefinition> worldDefinitions)
    {
        var definitions = collection.Fragments
            .Where(definition => definition != null && definition.WorldId != worldId)
            .Concat(worldDefinitions ?? Enumerable.Empty<FragmentDefinition>())
            .ToList();
        collection.ReplaceDefinitions(definitions);
    }

    private static int ValidateSceneCollectibles(FragmentCollection collection, SceneFlowCatalog catalog)
    {
        var errorCount = 0;
        var sceneSetup = EditorSceneManager.GetSceneManagerSetup();
        var shouldRestoreSceneSetup = sceneSetup != null && sceneSetup.Length > 0;
        var maps = GetCollectibleMaps(catalog);
        var seenFragmentMaps = new Dictionary<string, string>(System.StringComparer.Ordinal);

        try
        {
            for (var mapIndex = 0; mapIndex < maps.Count; mapIndex++)
            {
                var map = maps[mapIndex];
                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(map.ScenePath) == null)
                {
                    Debug.LogError($"[Fragments] SceneFlowCatalog map '{map.MapId}' references missing scene '{map.ScenePath}'.");
                    errorCount++;
                    continue;
                }

                var scene = SceneManager.GetSceneByPath(map.ScenePath);
                var wasAlreadyLoaded = scene.isLoaded;
                if (!wasAlreadyLoaded)
                {
                    scene = EditorSceneManager.OpenScene(map.ScenePath, OpenSceneMode.Additive);
                }
                var collectibles = Object.FindObjectsByType<Collectible>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                    .Where(collectible => collectible.gameObject.scene == scene)
                    .ToArray();

                for (var collectibleIndex = 0; collectibleIndex < collectibles.Length; collectibleIndex++)
                {
                    var collectible = collectibles[collectibleIndex];
                    if (string.IsNullOrWhiteSpace(collectible.FragmentId))
                    {
                        Debug.LogWarning(
                            $"[Fragments] Scene collectible '{collectible.name}' in '{scene.path}' is missing FragmentId and will be disabled at runtime until configured.",
                            collectible);
                        continue;
                    }

                    if (seenFragmentMaps.TryGetValue(collectible.FragmentId, out var firstMapId))
                    {
                        Debug.LogError(
                            $"[Fragments] FragmentId '{collectible.FragmentId}' is used by Catalog maps '{firstMapId}' and '{map.MapId}'. Each FragmentId must be assigned to exactly one Collectible.",
                            collectible);
                        errorCount++;
                    }
                    else
                    {
                        seenFragmentMaps.Add(collectible.FragmentId, map.MapId);
                    }

                    if (!collection.TryGet(collectible.FragmentId, out var definition))
                    {
                        Debug.LogError(
                            $"[Fragments] Scene collectible '{collectible.name}' in '{scene.path}' references unknown FragmentId '{collectible.FragmentId}'.",
                            collectible);
                        errorCount++;
                        continue;
                    }

                    if (definition.WorldId != map.WorldId || !string.Equals(definition.MapId, map.MapId, System.StringComparison.Ordinal))
                    {
                        Debug.LogError(
                            $"[Fragments] Scene collectible '{collectible.name}' in '{scene.path}' uses FragmentId '{collectible.FragmentId}', but its definition is assigned to WorldId/MapId '{definition.WorldId}/{definition.MapId}' instead of '{map.WorldId}/{map.MapId}'.",
                            collectible);
                        errorCount++;
                    }
                }

                if (!wasAlreadyLoaded)
                {
                    EditorSceneManager.CloseScene(scene, true);
                }
            }
        }
        finally
        {
            if (shouldRestoreSceneSetup)
            {
                EditorSceneManager.RestoreSceneManagerSetup(sceneSetup);
            }
        }

        return errorCount;
    }

    private static bool TryCollectCatalogSceneAssignments(
        out Dictionary<string, MapDefinition> assignments,
        out List<string> errors)
    {
        assignments = new Dictionary<string, MapDefinition>(System.StringComparer.Ordinal);
        errors = new List<string>();
        var assignmentSources = new Dictionary<string, string>(System.StringComparer.Ordinal);
        var catalog = AssetDatabase.LoadAssetAtPath<SceneFlowCatalog>(SceneFlowCatalogAssetPath);
        if (catalog == null)
        {
            errors.Add($"Missing SceneFlowCatalog at '{SceneFlowCatalogAssetPath}'.");
            return false;
        }

        var sceneSetup = EditorSceneManager.GetSceneManagerSetup();
        var shouldRestoreSceneSetup = sceneSetup != null && sceneSetup.Length > 0;
        try
        {
            var maps = GetCollectibleMaps(catalog);
            for (var mapIndex = 0; mapIndex < maps.Count; mapIndex++)
            {
                var map = maps[mapIndex];
                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(map.ScenePath) == null)
                {
                    errors.Add($"Catalog map '{map.MapId}' references missing scene '{map.ScenePath}'.");
                    continue;
                }

                var scene = SceneManager.GetSceneByPath(map.ScenePath);
                var wasAlreadyLoaded = scene.isLoaded;
                if (!wasAlreadyLoaded)
                {
                    scene = EditorSceneManager.OpenScene(map.ScenePath, OpenSceneMode.Additive);
                }

                var collectibles = Object.FindObjectsByType<Collectible>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                    .Where(collectible => collectible.gameObject.scene == scene)
                    .ToArray();
                for (var collectibleIndex = 0; collectibleIndex < collectibles.Length; collectibleIndex++)
                {
                    var fragmentId = collectibles[collectibleIndex].FragmentId;
                    if (string.IsNullOrWhiteSpace(fragmentId))
                    {
                        continue;
                    }

                    if (assignments.ContainsKey(fragmentId))
                    {
                        errors.Add(
                            $"FragmentId '{fragmentId}' is used by multiple Collectibles: '{assignmentSources[fragmentId]}' " +
                            $"and '{map.MapId}/{collectibles[collectibleIndex].name}'. Each FragmentId must be unique.");
                        continue;
                    }

                    assignments[fragmentId] = map;
                    assignmentSources[fragmentId] = $"{map.MapId}/{collectibles[collectibleIndex].name}";
                }

                if (!wasAlreadyLoaded)
                {
                    EditorSceneManager.CloseScene(scene, true);
                }
            }
        }
        finally
        {
            if (shouldRestoreSceneSetup)
            {
                EditorSceneManager.RestoreSceneManagerSetup(sceneSetup);
            }
        }

        return errors.Count == 0;
    }

    private static List<MapDefinition> GetCollectibleMaps(SceneFlowCatalog catalog)
    {
        return catalog.Maps
            .Where(map => map != null && map.WorldId > 0 && !string.IsNullOrWhiteSpace(map.ScenePath))
            .GroupBy(map => map.ScenePath, System.StringComparer.Ordinal)
            .Select(group => group.First())
            .OrderBy(map => map.WorldId)
            .ThenBy(map => map.MapId, System.StringComparer.Ordinal)
            .ToList();
    }

    private static void LogAssignmentErrors(IEnumerable<string> errors)
    {
        foreach (var error in errors)
        {
            Debug.LogError($"[Fragments] {error}");
        }
    }
}
#endif
