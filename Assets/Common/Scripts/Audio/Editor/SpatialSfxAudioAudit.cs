using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class SpatialSfxAudioAudit
{
    [MenuItem("Tools/Audio/Validate Non-BGM Spatial Audio")]
    public static void ValidateFromMenu()
    {
        var issueCount = ValidateAll(logResults: true);
        if (issueCount > 0)
        {
            throw new System.InvalidOperationException(
                $"Non-BGM spatial audio validation found {issueCount} issue(s). See Console for details.");
        }
    }

    public static int ValidateAll(bool logResults)
    {
        var issueCount = 0;
        var checkedSourceCount = 0;
        var prefabPaths = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Common/Prefabs" })
            .Select(AssetDatabase.GUIDToAssetPath)
            .OrderBy(path => path);

        foreach (var prefabPath in prefabPaths)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null || prefab.GetComponentInChildren<BackgroundMusicRewindPlayer>(true) != null)
            {
                continue;
            }

            foreach (var audioSource in prefab.GetComponentsInChildren<AudioSource>(true))
            {
                checkedSourceCount++;
                var objectPath = GetObjectPath(audioSource.transform, prefab.transform);
                var binding = audioSource.GetComponent<SfxSpatialProfileBinding>();
                if (binding == null)
                {
                    LogIssue(prefabPath, objectPath, "Missing SfxSpatialProfileBinding.");
                    issueCount++;
                    continue;
                }

                var profile = binding.EffectiveProfile;
                if (profile == null)
                {
                    LogIssue(prefabPath, objectPath, "No default or override SfxSpatialProfile could be resolved.");
                    issueCount++;
                    continue;
                }

                if (!profile.IsValid(out var validationMessage))
                {
                    LogIssue(prefabPath, objectPath, validationMessage);
                    issueCount++;
                }
            }
        }

        if (logResults)
        {
            var message = issueCount == 0
                ? $"[SpatialSfxAudioAudit] Passed. Checked {checkedSourceCount} non-BGM AudioSource component(s)."
                : $"[SpatialSfxAudioAudit] Found {issueCount} issue(s) across {checkedSourceCount} non-BGM AudioSource component(s).";
            Debug.Log(message);
        }

        return issueCount;
    }

    private static void LogIssue(string prefabPath, string objectPath, string message)
    {
        Debug.LogWarning($"[SpatialSfxAudioAudit] {prefabPath} :: {objectPath} — {message}");
    }

    private static string GetObjectPath(Transform target, Transform prefabRoot)
    {
        var segments = new List<string>();
        for (var current = target; current != null; current = current.parent)
        {
            segments.Add(current.name);
            if (current == prefabRoot)
            {
                break;
            }
        }

        segments.Reverse();
        return string.Join("/", segments);
    }
}
