using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Ladder 贴地检查窗口：扫描正式场景（Build Settings）里的 Ladder，列出"下边界高于下方
/// SolidTerrain、但差值小于 SuspiciousMaxGap"的实例，并支持一键定位到场景中的对象。
///
/// 只读工具：不修改、不保存任何场景或对象。
/// </summary>
public sealed class LadderGroundingWindow : EditorWindow
{
    private const string MenuPath = "Tools/Braid Replica/Environment/Validate Ladder Grounding";

    private readonly LadderGroundingSettings settings = new LadderGroundingSettings();
    private LadderGroundingScanResult result;
    private Vector2 scrollPosition;
    private string status = "尚未扫描。";

    [MenuItem(MenuPath)]
    public static void Open()
    {
        var window = GetWindow<LadderGroundingWindow>("Ladder Grounding");
        window.minSize = new Vector2(560f, 320f);
        window.Show();
    }

    /// <summary>命令行/REPL 用的无窗口入口：扫描并写 Console 报告。</summary>
    [MenuItem("Tools/Braid Replica/Environment/Validate Ladder Grounding (Log Report)")]
    public static void ScanAndLog()
    {
        var scanResult = LadderGroundingScanner.ScanBuildSettingsScenes();
        var suspicious = scanResult.Of(LadderGroundingClassification.Suspicious).ToArray();

        Debug.Log($"[LadderGrounding] 扫描 {scanResult.ScannedSceneCount} 个场景、" +
                  $"{scanResult.Findings.Count} 个 Ladder；疑似放置问题 {suspicious.Length} 个。\n" +
                  LadderGroundingScanner.ToMarkdown(scanResult));

        if (suspicious.Length == 0)
        {
            return;
        }

        Debug.LogWarning($"[LadderGrounding] 有 {suspicious.Length} 个 Ladder 的下边界高于下方地形：" +
                         string.Join("；", suspicious.Select(finding =>
                             $"{finding.DisplayName} gap={finding.WorstGap:F4} @X={finding.WorstGapX:F2}")));
    }

    private void OnGUI()
    {
        DrawSettings();
        DrawToolbar();
        DrawSummary();

        var listArea = EditorGUILayout.BeginScrollView(scrollPosition);
        scrollPosition = listArea;

        if (result == null)
        {
            EditorGUILayout.HelpBox(status, MessageType.Info);
        }
        else
        {
            DrawSection("A. 0 < gap < " + settings.SuspiciousMaxGap.ToString("F2") + "（Grounded 起攀会失败，重点看这里）",
                LadderGroundingClassification.Suspicious);
            DrawSection("B. gap >= " + settings.SuspiciousMaxGap.ToString("F2") + "（间隙明显，通常是有意放置）",
                LadderGroundingClassification.WideGap);
            DrawSection("C. 贴合 / 嵌入（正常）",
                LadderGroundingClassification.FlushOrEmbedded);
            DrawSection("D. 攀爬区下方没有 SolidTerrain",
                LadderGroundingClassification.NoTerrainBelow);
        }

        EditorGUILayout.EndScrollView();
    }

    private void DrawSettings()
    {
        EditorGUILayout.LabelField("扫描参数", EditorStyles.boldLabel);
        using (new EditorGUILayout.HorizontalScope())
        {
            settings.SuspiciousMaxGap = EditorGUILayout.FloatField("疑似间隙上限", settings.SuspiciousMaxGap);
            settings.AttachTolerance = EditorGUILayout.FloatField("起攀容差", settings.AttachTolerance);
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            settings.SampleHalfWidth = EditorGUILayout.FloatField("横向采样半宽", settings.SampleHalfWidth);
            settings.SampleStep = EditorGUILayout.FloatField("采样步长", settings.SampleStep);
        }

        settings.SuspiciousMaxGap = Mathf.Max(0.001f, settings.SuspiciousMaxGap);
        settings.AttachTolerance = Mathf.Max(0f, settings.AttachTolerance);
        settings.SampleHalfWidth = Mathf.Max(0f, settings.SampleHalfWidth);
        settings.SampleStep = Mathf.Max(0.01f, settings.SampleStep);

        EditorGUILayout.HelpBox(
            "起攀判定：ClimbableZone 要求玩家脚底 >= Ladder 下边界 − 起攀容差（默认 0.01）。" +
            "因此 gap 只要超过起攀容差，站在对应地面就无法起攀，必须先跳。",
            MessageType.None);
    }

    private void DrawToolbar()
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("扫描正式场景（Build Settings）", GUILayout.Height(24f)))
            {
                Scan(LadderGroundingScanner.ScanBuildSettingsScenes(settings));
            }

            if (GUILayout.Button("只扫描已打开场景", GUILayout.Height(24f)))
            {
                Scan(LadderGroundingScanner.ScanOpenScenes(settings));
            }

            using (new EditorGUI.DisabledScope(result == null))
            {
                if (GUILayout.Button("复制 Markdown 报告", GUILayout.Height(24f)))
                {
                    EditorGUIUtility.systemCopyBuffer = LadderGroundingScanner.ToMarkdown(result);
                    status = "报告已复制到剪贴板。";
                }
            }
        }
    }

    private void Scan(LadderGroundingScanResult scanResult)
    {
        result = scanResult;
        status = $"已扫描 {scanResult.ScannedSceneCount} 个场景、" +
                 $"{scanResult.Findings.Count} 个 Ladder，" +
                 $"疑似放置问题 {scanResult.SuspiciousCount} 个。";

        if (scanResult.Errors.Count > 0)
        {
            foreach (var error in scanResult.Errors)
            {
                Debug.LogWarning($"[LadderGrounding] {error}");
            }
        }

        var suspicious = scanResult.Of(LadderGroundingClassification.Suspicious).ToArray();
        if (suspicious.Length == 0)
        {
            Debug.Log($"[LadderGrounding] {status} 未发现贴地不足的 Ladder。");
        }
        else
        {
            Debug.LogWarning($"[LadderGrounding] {status} " + string.Join("；", suspicious.Select(finding =>
                $"{finding.DisplayName} gap={finding.WorstGap:F4}")));
        }
    }

    private void DrawSummary()
    {
        if (result == null)
        {
            return;
        }

        var messageType = result.SuspiciousCount > 0 ? MessageType.Warning : MessageType.Info;
        EditorGUILayout.HelpBox(status, messageType);
    }

    private void DrawSection(
        string title,
        LadderGroundingClassification classification)
    {
        var findings = result
            .Of(classification)
            .OrderBy(finding => finding.SceneName, System.StringComparer.Ordinal)
            .ThenBy(finding => finding.LadderPath, System.StringComparer.Ordinal)
            .ToArray();

        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField($"{title} —— {findings.Length} 个", EditorStyles.boldLabel);
        if (findings.Length == 0)
        {
            return;
        }

        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            foreach (var finding in findings)
            {
                DrawFinding(finding);
            }
        }
    }

    private void DrawFinding(LadderGroundingFinding finding)
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            EditorGUILayout.LabelField(
                $"{finding.DisplayName}   坐标=({finding.LadderPosition.x:F2}, {finding.LadderPosition.y:F2})" +
                $"   下边界={finding.BottomY:F3}   gap={finding.WorstGap:F4} @X={finding.WorstGapX:F2}" +
                $"   下方地形={finding.WorstGapSurface}",
                GUILayout.MinWidth(320f));

            if (GUILayout.Button("选中", GUILayout.Width(52f)))
            {
                SelectLadder(finding);
            }

            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.TextField(finding.GapSeries, GUILayout.Width(240f));
            }
        }
    }

    private void SelectLadder(LadderGroundingFinding finding)
    {
        var scene = SceneManager.GetSceneByPath(finding.ScenePath);
        if (!scene.IsValid() || !scene.isLoaded)
        {
            scene = EditorSceneManager.OpenScene(finding.ScenePath, OpenSceneMode.Additive);
        }

        var target = FindByPath(scene, finding.LadderPath);
        if (target == null)
        {
            Debug.LogWarning($"[LadderGrounding] 在 {finding.ScenePath} 中找不到 {finding.LadderPath}。");
            return;
        }

        Selection.activeGameObject = target;
        EditorGUIUtility.PingObject(target);
        SceneView.lastActiveSceneView?.FrameSelected();
        status = $"已选中 {finding.DisplayName}。";
    }

    private static GameObject FindByPath(Scene scene, string hierarchyPath)
    {
        var parts = hierarchyPath.Split('/');
        if (parts.Length == 0 || !scene.IsValid())
        {
            return null;
        }

        GameObject current = null;
        foreach (var root in scene.GetRootGameObjects())
        {
            if (root.name == parts[0])
            {
                current = root;
                break;
            }
        }

        for (var i = 1; current != null && i < parts.Length; i++)
        {
            var next = current.transform.Find(parts[i]);
            current = next == null ? null : next.gameObject;
        }

        return current;
    }
}
