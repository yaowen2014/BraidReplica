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

            definitions.Add(new FragmentDefinition(
                $"fragment_world3_{index:D3}",
                3,
                "world3_entry",
                index,
                uncollectedSprite,
                collectedSprite));
        }

        ReplaceDefinitionsForWorld(collection, 3, definitions);
        EditorUtility.SetDirty(collection);
        LoadOrCreateMigrationMap();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Selection.activeObject = collection;
        Debug.Log("[Fragments] Created or updated 12 fragment definitions for World 3 / Map world3_entry.");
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

        var definitionErrors = collection.ValidateDefinitions();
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

        errorCount += ValidateSceneCollectibles(collection);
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

            var progress = FragmentStateRepository.GetProgress(2, "world2_leap_of_faith");
            if (progress.TotalCount != 12 || progress.CollectedCount != 1)
            {
                throw new System.InvalidOperationException(
                    $"Unexpected verification progress '{progress.CollectedCount}/{progress.TotalCount}'.");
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

    private static int ValidateSceneCollectibles(FragmentCollection collection)
    {
        var errorCount = 0;
        var sceneSetup = EditorSceneManager.GetSceneManagerSetup();
        var shouldRestoreSceneSetup = sceneSetup != null && sceneSetup.Length > 0;
        var scenePaths = AssetDatabase.FindAssets("t:Scene", new[] { "Assets/Scenes" })
            .Select(AssetDatabase.GUIDToAssetPath)
            .ToArray();

        try
        {
            for (var sceneIndex = 0; sceneIndex < scenePaths.Length; sceneIndex++)
            {
                var scene = EditorSceneManager.OpenScene(scenePaths[sceneIndex], OpenSceneMode.Additive);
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

                    if (collection.TryGet(collectible.FragmentId, out _))
                    {
                        continue;
                    }

                    Debug.LogError(
                        $"[Fragments] Scene collectible '{collectible.name}' in '{scene.path}' references unknown FragmentId '{collectible.FragmentId}'.",
                        collectible);
                    errorCount++;
                }

                EditorSceneManager.CloseScene(scene, true);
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
}
#endif
