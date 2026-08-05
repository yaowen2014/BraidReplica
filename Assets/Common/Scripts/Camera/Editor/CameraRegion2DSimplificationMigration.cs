using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

internal static class CameraRegion2DSimplificationMigration
{
    private const float Epsilon = 0.001f;
    private const string RegionPrefabPath = "Assets/Common/Prefabs/Camera/CameraRegion2D.prefab";

    private static readonly string[] ScenePaths =
    {
        "Assets/Scenes/Main/World2/Levels/World2-LeapOfFaith.unity",
        "Assets/Scenes/Puzzles/World2/World2-LeapOfFaith-Piece-2to4.unity"
    };

    [MenuItem("Tools/Camera/Migrate CameraRegion2D Simplification")]
    private static void MigrateConfiguredAssets()
    {
        MigratePrefab();

        var previousActiveScene = SceneManager.GetActiveScene();
        try
        {
            foreach (var scenePath in ScenePaths)
            {
                MigrateScene(scenePath);
            }
        }
        finally
        {
            if (previousActiveScene.IsValid() && previousActiveScene.isLoaded)
            {
                EditorSceneManager.SetActiveScene(previousActiveScene);
            }
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        ValidateConfiguredAssets();
        Debug.Log("CameraRegion2D simplification migration completed.");
    }

    [MenuItem("Tools/Camera/Validate CameraRegion2D Simplification")]
    private static void ValidateConfiguredAssets()
    {
        var issueCount = 0;
        ValidatePrefab(ref issueCount);

        var previousActiveScene = SceneManager.GetActiveScene();
        try
        {
            foreach (var scenePath in ScenePaths)
            {
                ValidateScene(scenePath, ref issueCount);
            }
        }
        finally
        {
            if (previousActiveScene.IsValid() && previousActiveScene.isLoaded)
            {
                EditorSceneManager.SetActiveScene(previousActiveScene);
            }
        }

        Debug.Log(issueCount == 0
            ? "CameraRegion2D simplification validation passed."
            : $"CameraRegion2D simplification validation found {issueCount} issue(s). See warnings above.");
    }

    private static void MigratePrefab()
    {
        var prefabRoot = PrefabUtility.LoadPrefabContents(RegionPrefabPath);
        try
        {
            MigrateRegions(GetRegions(prefabRoot), "CameraRegion2DPrefab");
            PrefabUtility.SaveAsPrefabAsset(prefabRoot, RegionPrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(prefabRoot);
        }
    }

    private static void MigrateScene(string scenePath)
    {
        var scene = SceneManager.GetSceneByPath(scenePath);
        var wasAlreadyLoaded = scene.isLoaded;
        if (!wasAlreadyLoaded)
        {
            scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
        }

        try
        {
            MigrateRegions(GetRegions(scene), scene.name);
            EditorSceneManager.SaveScene(scene);
        }
        finally
        {
            if (!wasAlreadyLoaded)
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }
    }

    private static void ValidatePrefab(ref int issueCount)
    {
        var prefabRoot = PrefabUtility.LoadPrefabContents(RegionPrefabPath);
        try
        {
            ValidateRegions(GetRegions(prefabRoot), RegionPrefabPath, ref issueCount);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(prefabRoot);
        }
    }

    private static void ValidateScene(string scenePath, ref int issueCount)
    {
        var scene = SceneManager.GetSceneByPath(scenePath);
        var wasAlreadyLoaded = scene.isLoaded;
        if (!wasAlreadyLoaded)
        {
            scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
        }

        try
        {
            ValidateRegions(GetRegions(scene), scenePath, ref issueCount);
        }
        finally
        {
            if (!wasAlreadyLoaded)
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }
    }

    private static List<CameraRegion2D> GetRegions(Scene scene)
    {
        return scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<CameraRegion2D>(true))
            .ToList();
    }

    private static List<CameraRegion2D> GetRegions(GameObject root)
    {
        return root.GetComponentsInChildren<CameraRegion2D>(true).ToList();
    }

    private static void MigrateRegions(IEnumerable<CameraRegion2D> regions, string scope)
    {
        var regionList = regions.ToList();
        var originalIdCounts = regionList
            .GroupBy(region => region.RegionId ?? string.Empty, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
        var usedIds = new HashSet<string>(StringComparer.Ordinal);

        foreach (var region in regionList)
        {
            var currentId = region.RegionId ?? string.Empty;
            var requiresGeneratedId = string.IsNullOrWhiteSpace(currentId)
                                      || originalIdCounts[currentId] > 1;
            var baseId = requiresGeneratedId
                ? $"{scope}_{region.gameObject.name}"
                : currentId;
            var uniqueId = MakeUniqueId(baseId, usedIds);

            if (!string.Equals(currentId, uniqueId, StringComparison.Ordinal))
            {
                var serializedRegion = new SerializedObject(region);
                serializedRegion.FindProperty("regionId").stringValue = uniqueId;
                serializedRegion.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(region);
            }
        }
    }

    private static string MakeUniqueId(string baseId, ISet<string> usedIds)
    {
        var safeBaseId = string.IsNullOrWhiteSpace(baseId) ? "Region" : baseId.Trim();
        var candidate = safeBaseId;
        var index = 2;
        while (!usedIds.Add(candidate))
        {
            candidate = $"{safeBaseId}_{index++}";
        }

        return candidate;
    }

    private static void ValidateRegions(IReadOnlyList<CameraRegion2D> regions, string scope, ref int issueCount)
    {
        var duplicateIds = regions
            .GroupBy(region => region.RegionId ?? string.Empty, StringComparer.Ordinal)
            .Where(group => string.IsNullOrWhiteSpace(group.Key) || group.Count() > 1);
        foreach (var duplicateId in duplicateIds)
        {
            issueCount++;
            Debug.LogWarning($"[{scope}] CameraRegion2D RegionId must be unique: '{duplicateId.Key}'.");
        }

        foreach (var region in regions)
        {
            if (region.LeftBound > region.RightBound || region.BottomBound > region.TopBound)
            {
                issueCount++;
                Debug.LogWarning($"[{scope}] Invalid bounds on '{region.name}'.", region);
            }

            if (region.EnterFromLeftActivationOffset >= region.RightBound - region.LeftBound - Epsilon)
            {
                issueCount++;
                Debug.LogWarning($"[{scope}] Left activation offset leaves no usable width on '{region.name}'.", region);
            }

            if (region.EnterFromTopActivationOffset >= region.TopBound - region.BottomBound - Epsilon)
            {
                issueCount++;
                Debug.LogWarning($"[{scope}] Top activation offset leaves no usable height on '{region.name}'.", region);
            }
        }

        ValidateActivationCoverage(regions, scope, ref issueCount);
    }

    private static void ValidateActivationCoverage(IReadOnlyList<CameraRegion2D> regions, string scope, ref int issueCount)
    {
        for (var fromIndex = 0; fromIndex < regions.Count; fromIndex++)
        {
            var from = regions[fromIndex];
            for (var toIndex = 0; toIndex < regions.Count; toIndex++)
            {
                if (fromIndex == toIndex)
                {
                    continue;
                }

                var to = regions[toIndex];
                var sharesVerticalRange = from.BottomBound <= to.TopBound + Epsilon
                                          && to.BottomBound <= from.TopBound + Epsilon;
                if (to.LeftBound > from.LeftBound + Epsilon
                    && sharesVerticalRange
                    && from.RightBound < to.LeftBound + to.EnterFromLeftActivationOffset - Epsilon)
                {
                    issueCount++;
                    Debug.LogWarning(
                        $"[{scope}] '{from.name}' does not overlap the left activation threshold of '{to.name}'. "
                        + "Crossing may enter a no-region gap.",
                        to);
                }

                var sharesHorizontalRange = from.LeftBound <= to.RightBound + Epsilon
                                            && to.LeftBound <= from.RightBound + Epsilon;
                if (to.TopBound < from.TopBound - Epsilon
                    && sharesHorizontalRange
                    && from.BottomBound > to.TopBound - to.EnterFromTopActivationOffset + Epsilon)
                {
                    issueCount++;
                    Debug.LogWarning(
                        $"[{scope}] '{from.name}' does not overlap the top activation threshold of '{to.name}'. "
                        + "Crossing may enter a no-region gap.",
                        to);
                }
            }
        }
    }
}
