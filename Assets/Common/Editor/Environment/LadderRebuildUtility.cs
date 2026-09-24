using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Rebuilds <see cref="VariableHeightLadder"/> visuals for existing ladders.
///
/// 背景：每个梯子实例的 VisualRoot 里可能同时存在「prefab 链接的子段」与「早前在场景里生成、
/// 已变成场景本地对象的子段」。新增的接缝重叠只对**重新生成**过的梯子生效，因此需要一个批量入口，
/// 把场景里的梯子按当前重赋值重建一遍，顺带清理这些历史遗留的重复子段。
/// </summary>
public static class LadderRebuildUtility
{
    private const string MenuRoot = "Tools/Braid Replica/Environment/";

    [MenuItem(MenuRoot + "Rebuild Ladders In Open Scene(s)")]
    public static void RebuildOpenScenes()
    {
        var rebuilt = 0;
        for (var i = 0; i < SceneManager.sceneCount; i++)
        {
            rebuilt += RebuildScene(SceneManager.GetSceneAt(i), save: false);
        }

        Debug.Log($"[Ladder] 已在当前打开的场景中重建 {rebuilt} 个梯子（未保存，请确认后手动保存）。");
    }

    [MenuItem(MenuRoot + "Rebuild Ladders In All Scenes")]
    public static void RebuildAllScenes()
    {
        var scenePaths = FindScenesWithLadders();
        if (scenePaths.Count == 0)
        {
            Debug.Log("[Ladder] 未找到包含 VariableHeightLadder 的场景。");
            return;
        }

        var confirmed = EditorUtility.DisplayDialog(
            "Rebuild Ladders In All Scenes",
            $"将依次打开并保存以下 {scenePaths.Count} 个场景，重建其中的梯子子段：\n\n" +
            string.Join("\n", scenePaths),
            "继续",
            "取消");
        if (!confirmed)
        {
            return;
        }

        var activeScenePath = SceneManager.GetActiveScene().path;
        var total = 0;
        foreach (var scenePath in scenePaths)
        {
            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            total += RebuildScene(scene, save: true);
        }

        if (!string.IsNullOrEmpty(activeScenePath))
        {
            EditorSceneManager.OpenScene(activeScenePath, OpenSceneMode.Single);
        }

        Debug.Log($"[Ladder] 已重建 {scenePaths.Count} 个场景中的 {total} 个梯子。");
    }

    private static int RebuildScene(Scene scene, bool save)
    {
        if (!scene.IsValid() || !scene.isLoaded)
        {
            return 0;
        }

        var rebuilt = 0;
        foreach (var root in scene.GetRootGameObjects())
        {
            foreach (var ladder in root.GetComponentsInChildren<VariableHeightLadder>(true))
            {
                ladder.Rebuild();
                EditorUtility.SetDirty(ladder);
                EditorUtility.SetDirty(ladder.gameObject);
                rebuilt++;
            }
        }

        if (rebuilt > 0)
        {
            EditorSceneManager.MarkSceneDirty(scene);
            if (save)
            {
                EditorSceneManager.SaveScene(scene);
            }
        }

        return rebuilt;
    }

    private static List<string> FindScenesWithLadders()
    {
        var scenePaths = new List<string>();
        var sceneGuids = AssetDatabase.FindAssets("t:Scene");
        foreach (var guid in sceneGuids)
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                continue;
            }

            // 粗筛：只对文本里出现 VariableHeightLadder 的场景做精确检查。
            var text = File.ReadAllText(path);
            if (text.Contains("VariableHeightLadder"))
            {
                scenePaths.Add(path);
            }
        }

        scenePaths.Sort(System.StringComparer.Ordinal);
        return scenePaths;
    }
}
