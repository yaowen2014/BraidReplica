using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Ladder 下边界与下方 SolidTerrain 顶面的相对关系分类。
///
/// 背景：<see cref="ClimbableZone.CanEnterClimbFromVerticalBounds"/> 要求玩家碰撞盒下沿满足
/// <c>playerBounds.min.y >= zoneBottomY - BottomEntryTolerance</c>（容差 0.01）。也就是说，
/// 只要玩家站立的那一点地面比 Ladder 下边界低 1cm 以上，就**无法从地面起攀**，必须先跳。
/// 因此"看着几乎贴地、实际差几厘米"是最容易被漏掉的放置问题。
/// </summary>
public enum LadderGroundingClassification
{
    /// <summary>下边界高于下方 SolidTerrain，超过起攀容差但没超过 <c>SuspiciousMaxGap</c>：疑似放置问题。</summary>
    Suspicious,

    /// <summary>下边界高于下方 SolidTerrain 超过 <c>SuspiciousMaxGap</c>：间隙明显，通常是有意放置。</summary>
    WideGap,

    /// <summary>下边界在地形顶面之下，或高出不超过起攀容差：Grounded 起攀正常。</summary>
    FlushOrEmbedded,

    /// <summary>攀爬区横向范围内没有任何 SolidTerrain：梯子悬空，或脚踏面不是 SolidTerrain。</summary>
    NoTerrainBelow
}

/// <summary>扫描参数。默认值与实机起攀判定、以及关卡抽查用的采样密度一致。</summary>
public sealed class LadderGroundingSettings
{
    /// <summary>起攀容差，与 <c>ClimbableZone.BottomEntryTolerance</c> 保持一致。</summary>
    public float AttachTolerance = 0.01f;

    /// <summary>差值小于该值算"贴地没放好"；大于等于则算间隙明显。</summary>
    public float SuspiciousMaxGap = 0.2f;

    /// <summary>横向采样半宽（世界单位），覆盖攀爬区宽度即可。</summary>
    public float SampleHalfWidth = 0.5f;

    /// <summary>横向采样步长（世界单位）。</summary>
    public float SampleStep = 0.1f;
}

/// <summary>单个 Ladder 实例的检测结果。</summary>
public sealed class LadderGroundingFinding
{
    public string ScenePath;
    public string SceneName;
    public string LadderPath;
    public Vector3 LadderPosition;

    public float BottomY;
    public float ZoneXMin;
    public float ZoneXMax;

    /// <summary>横向采样点上"地面低于下边界"的最大值（最坏点）；没有正间隙时为 -Infinity。</summary>
    public float WorstGap = float.NegativeInfinity;

    /// <summary>横向采样点中最负的 gap，用来判断是否整体嵌入地形。</summary>
    public float MinGap = float.PositiveInfinity;

    public float WorstGapX;
    public string WorstGapSurface = string.Empty;

    /// <summary>最坏点处最近的非 trigger 实体碰撞体（含非 SolidTerrain，作为参考）。</summary>
    public string NearestSolid = string.Empty;
    public float NearestSolidTop = float.NaN;

    /// <summary>横向采样点里"地形顶面高于下边界"（贴合/嵌入）的个数。</summary>
    public int EmbeddedColumns;

    /// <summary>有 SolidTerrain 顶面可测的采样点个数。</summary>
    public int TerrainColumns;

    public int SampledColumns;

    /// <summary>自左向右逐点 gap（"-" 表示该点下方没有 SolidTerrain）。</summary>
    public string GapSeries = string.Empty;

    public LadderGroundingClassification Classification;

    public string DisplayName => $"[{SceneName}] {LadderPath}";
}

/// <summary>一次扫描的结果集合。</summary>
public sealed class LadderGroundingScanResult
{
    public LadderGroundingScanResult(
        IReadOnlyList<LadderGroundingFinding> findings,
        IReadOnlyList<string> errors,
        LadderGroundingSettings settings,
        int scannedSceneCount)
    {
        Findings = findings;
        Errors = errors;
        Settings = settings;
        ScannedSceneCount = scannedSceneCount;
    }

    public IReadOnlyList<LadderGroundingFinding> Findings { get; }
    public IReadOnlyList<string> Errors { get; }
    public LadderGroundingSettings Settings { get; }
    public int ScannedSceneCount { get; }

    public IEnumerable<LadderGroundingFinding> Of(LadderGroundingClassification classification)
    {
        return Findings.Where(finding => finding.Classification == classification);
    }

    public int SuspiciousCount => Findings.Count(f => f.Classification == LadderGroundingClassification.Suspicious);
}

/// <summary>
/// 扫描 Ladder 下边界与下方 SolidTerrain 顶面的间隙，找出"看着贴地、实际 Grounded 起攀不了"的实例。
///
/// 只读：扫描过程中只做加法打开（场景本来没打开才打开，扫完关掉），不修改任何对象、不保存任何场景。
/// 几何判定全部使用碰撞体多边形/盒子，不依赖 Physics2D 查询，因此不会误命中其它已加载场景的碰撞体。
/// </summary>
public static class LadderGroundingScanner
{
    /// <summary>与 <c>ClimbableZone.BottomEntryTolerance</c> 对齐的起攀容差。</summary>
    public const float ClimbAttachTolerance = 0.01f;

    public static IReadOnlyList<string> EnabledBuildScenePaths()
    {
        return EditorBuildSettings.scenes
            .Where(scene => scene.enabled && !string.IsNullOrWhiteSpace(scene.path))
            .Select(scene => scene.path)
            .ToArray();
    }

    /// <summary>扫描 Build Settings 里所有启用场景（即"正式场景"）。</summary>
    public static LadderGroundingScanResult ScanBuildSettingsScenes(
        LadderGroundingSettings settings = null,
        bool showProgress = true)
    {
        return Scan(EnabledBuildScenePaths(), settings, showProgress);
    }

    /// <summary>扫描当前已打开的场景（不打开任何额外场景）。</summary>
    public static LadderGroundingScanResult ScanOpenScenes(
        LadderGroundingSettings settings = null,
        bool showProgress = false)
    {
        var paths = new List<string>();
        for (var i = 0; i < SceneManager.sceneCount; i++)
        {
            var scene = SceneManager.GetSceneAt(i);
            if (scene.IsValid() && scene.isLoaded && !string.IsNullOrEmpty(scene.path))
            {
                paths.Add(scene.path);
            }
        }

        return Scan(paths, settings, showProgress);
    }

    public static LadderGroundingScanResult Scan(
        IEnumerable<string> scenePaths,
        LadderGroundingSettings settings = null,
        bool showProgress = true)
    {
        settings ??= new LadderGroundingSettings();

        var findings = new List<LadderGroundingFinding>();
        var errors = new List<string>();
        var paths = (scenePaths ?? Array.Empty<string>())
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        var scanned = 0;
        try
        {
            for (var i = 0; i < paths.Length; i++)
            {
                if (showProgress &&
                    EditorUtility.DisplayCancelableProgressBar(
                        "Ladder Grounding Scan",
                        paths[i],
                        paths.Length == 0 ? 0f : (float)i / paths.Length))
                {
                    errors.Add("扫描被用户取消。");
                    break;
                }

                if (ScanScene(paths[i], settings, findings, errors))
                {
                    scanned++;
                }
            }
        }
        finally
        {
            if (showProgress)
            {
                EditorUtility.ClearProgressBar();
            }
        }

        return new LadderGroundingScanResult(findings, errors, settings, scanned);
    }

    private static bool ScanScene(
        string scenePath,
        LadderGroundingSettings settings,
        List<LadderGroundingFinding> findings,
        List<string> errors)
    {
        var loadedScene = SceneManager.GetSceneByPath(scenePath);
        var openedByScanner = !loadedScene.IsValid() || !loadedScene.isLoaded;

        Scene scene;
        if (openedByScanner)
        {
            try
            {
                scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
            }
            catch (Exception exception)
            {
                errors.Add($"{scenePath}：无法打开场景（{exception.Message}）。");
                return false;
            }
        }
        else
        {
            scene = loadedScene;
        }

        try
        {
            // 只同步 Transform → 碰撞体的缓存，不改动任何数据；纯几何判定本身不依赖物理世界。
            Physics2D.SyncTransforms();

            var colliders = new List<Collider2D>();
            var ladders = new List<VariableHeightLadder>();
            foreach (var root in scene.GetRootGameObjects())
            {
                colliders.AddRange(root.GetComponentsInChildren<Collider2D>(true));
                ladders.AddRange(root.GetComponentsInChildren<VariableHeightLadder>(true));
            }

            foreach (var ladder in ladders)
            {
                var finding = Analyze(ladder, scenePath, settings, colliders);
                if (finding != null)
                {
                    findings.Add(finding);
                }
                else
                {
                    errors.Add($"{scenePath}：Ladder '{ladder.name}' 缺少 BoxCollider2D（攀爬区），已跳过。");
                }
            }

            return true;
        }
        finally
        {
            if (openedByScanner && scene.IsValid() && scene.isLoaded)
            {
                if (scene.isDirty)
                {
                    Debug.LogWarning(
                        $"[LadderGrounding] 临时打开的场景 {scenePath} 被标记为已修改（扫描本身不写入）；" +
                        "为避免污染工程，直接关闭且不保存。");
                }

                EditorSceneManager.CloseScene(scene, removeScene: true);
            }
        }
    }

    private static LadderGroundingFinding Analyze(
        VariableHeightLadder ladder,
        string scenePath,
        LadderGroundingSettings settings,
        List<Collider2D> colliders)
    {
        var zone = ladder.GetComponent<BoxCollider2D>();
        if (zone == null)
        {
            return null;
        }

        var zoneBounds = zone.bounds;
        var finding = new LadderGroundingFinding
        {
            ScenePath = scenePath,
            SceneName = System.IO.Path.GetFileNameWithoutExtension(scenePath),
            LadderPath = HierarchyPath(ladder.transform),
            LadderPosition = ladder.transform.position,
            BottomY = zoneBounds.min.y,
            ZoneXMin = zoneBounds.min.x,
            ZoneXMax = zoneBounds.max.x
        };

        var step = Mathf.Max(0.01f, settings.SampleStep);
        var halfWidth = Mathf.Max(0f, settings.SampleHalfWidth);
        var columnCount = Mathf.Max(0, Mathf.RoundToInt(halfWidth / step));
        var series = new List<string>();
        var centerX = zoneBounds.center.x;

        for (var column = -columnCount; column <= columnCount; column++)
        {
            var x = centerX + column * step;
            finding.SampledColumns++;

            // 该 X 处"可能是脚踏面"的地形：取不高于 Ladder 下边界的最高顶面（最近的下方地形）。
            Collider2D floorCollider = null;
            var floorTop = float.NaN;

            // 如果 Ladder 下边界所在的那个点已经落在地形实体内部，说明这一侧是嵌进地形的。
            var embedded = false;
            Collider2D solidCollider = null;
            var solidTop = float.NaN;

            foreach (var collider in colliders)
            {
                if (!collider.enabled || collider.isTrigger ||
                    collider.gameObject == ladder.gameObject ||
                    collider.transform.IsChildOf(ladder.transform) ||
                    IsPlayerCollider(collider))
                {
                    continue;
                }

                var top = SurfaceTopAtX(collider, x);
                if (float.IsNaN(top))
                {
                    continue;
                }

                if (IsTerrain(collider))
                {
                    if (ContainsPoint(collider, new Vector2(x, finding.BottomY)))
                    {
                        embedded = true;
                        continue;
                    }

                    if (top <= finding.BottomY + 0.001f)
                    {
                        if (float.IsNaN(floorTop) || top > floorTop)
                        {
                            floorTop = top;
                            floorCollider = collider;
                        }
                    }
                }
                else if (float.IsNaN(solidTop) || top > solidTop)
                {
                    solidTop = top;
                    solidCollider = collider;
                }
            }

            var solidDescription = solidCollider == null
                ? string.Empty
                : HierarchyPath(solidCollider.transform) + " top=" + solidTop.ToString("F3");

            if (embedded)
            {
                // Ladder 下边界在该 X 处落在地形实体内部：这一侧是嵌进地形的，不参与 gap 统计。
                finding.EmbeddedColumns++;
                series.Add("嵌入");
                continue;
            }

            if (float.IsNaN(floorTop))
            {
                // 该 X 下方没有 SolidTerrain 顶面可测（脚下不是 SolidTerrain，或完全没有实体）。
                series.Add("-");
                if (solidCollider != null &&
                    (float.IsNaN(finding.NearestSolidTop) || solidTop > finding.NearestSolidTop))
                {
                    finding.NearestSolid = solidDescription;
                    finding.NearestSolidTop = solidTop;
                }

                continue;
            }

            var gap = finding.BottomY - floorTop;
            series.Add(gap.ToString("F3"));
            finding.TerrainColumns++;
            finding.MinGap = Mathf.Min(finding.MinGap, gap);

            if (gap > finding.WorstGap)
            {
                finding.WorstGap = gap;
                finding.WorstGapX = x;
                finding.WorstGapSurface = HierarchyPath(floorCollider.transform);
                finding.NearestSolid = solidCollider == null
                    ? finding.WorstGapSurface
                    : solidDescription;
                finding.NearestSolidTop = float.IsNaN(solidTop) ? floorTop : solidTop;
            }
        }

        finding.GapSeries = string.Join(",", series);
        finding.Classification = ClassifyFinding(finding, settings);
        return finding;
    }

    private static LadderGroundingClassification ClassifyFinding(
        LadderGroundingFinding finding,
        LadderGroundingSettings settings)
    {
        if (finding.TerrainColumns == 0)
        {
            // 全列嵌入也算"正常"，只有一列地形都测不到才算悬空。
            return finding.EmbeddedColumns > 0
                ? LadderGroundingClassification.FlushOrEmbedded
                : LadderGroundingClassification.NoTerrainBelow;
        }

        return ClassifyGap(finding.WorstGap, settings);
    }

    /// <summary>
    /// 按 gap（下边界 − 地形顶面）分类。纯函数，便于单测覆盖阈值边界。
    /// </summary>
    public static LadderGroundingClassification ClassifyGap(float gap, LadderGroundingSettings settings)
    {
        settings ??= new LadderGroundingSettings();

        if (gap <= settings.AttachTolerance)
        {
            return LadderGroundingClassification.FlushOrEmbedded;
        }

        return gap < settings.SuspiciousMaxGap
            ? LadderGroundingClassification.Suspicious
            : LadderGroundingClassification.WideGap;
    }

    public static bool IsTerrain(Collider2D collider)
    {
        return collider.GetComponent<SolidObstacleMarker>() != null ||
               collider.GetComponentInParent<SolidObstacleMarker>() != null;
    }

    private static bool IsPlayerCollider(Collider2D collider)
    {
        // 玩家是动态实体，站在梯子旁边时会被当成"下方最近实体"，需要排除。
        return collider.GetComponentInParent<PlayerController>() != null;
    }

    /// <summary>
    /// 碰撞体在 x 处的上边界高度（该处顶面）。x 不在碰撞体横向范围内时返回 <see cref="float.NaN"/>。
    /// 支持 Polygon / Box / Edge，其余类型退化为包围盒顶面。
    /// </summary>
    public static float SurfaceTopAtX(Collider2D collider, float x)
    {
        if (collider == null)
        {
            return float.NaN;
        }

        switch (collider)
        {
            case PolygonCollider2D polygon:
                return PolygonTopAtX(polygon, x);
            case BoxCollider2D box:
                return BoxTopAtX(box, x);
            case EdgeCollider2D edge:
                return EdgeTopAtX(edge, x);
            default:
                var bounds = collider.bounds;
                return x >= bounds.min.x && x <= bounds.max.x ? bounds.max.y : float.NaN;
        }
    }

    private static float PolygonTopAtX(PolygonCollider2D polygon, float x)
    {
        var best = float.NaN;
        for (var path = 0; path < polygon.pathCount; path++)
        {
            var points = polygon.GetPath(path);
            for (var i = 0; i < points.Length; i++)
            {
                var a = polygon.transform.TransformPoint(points[i] + polygon.offset);
                var b = polygon.transform.TransformPoint(points[(i + 1) % points.Length] + polygon.offset);
                best = ConsiderEdge(a, b, x, best);
            }
        }

        return best;
    }

    private static float BoxTopAtX(BoxCollider2D box, float x)
    {
        var half = box.size * 0.5f;
        var a = box.transform.TransformPoint(box.offset + new Vector2(-half.x, -half.y));
        var b = box.transform.TransformPoint(box.offset + new Vector2(half.x, -half.y));
        var c = box.transform.TransformPoint(box.offset + new Vector2(half.x, half.y));
        var d = box.transform.TransformPoint(box.offset + new Vector2(-half.x, half.y));

        var best = ConsiderEdge(a, b, x, float.NaN);
        best = ConsiderEdge(b, c, x, best);
        best = ConsiderEdge(c, d, x, best);
        best = ConsiderEdge(d, a, x, best);
        return best;
    }

    private static float EdgeTopAtX(EdgeCollider2D edge, float x)
    {
        var points = edge.points;
        var best = float.NaN;
        for (var i = 0; i < points.Length - 1; i++)
        {
            var a = edge.transform.TransformPoint(points[i] + edge.offset);
            var b = edge.transform.TransformPoint(points[i + 1] + edge.offset);
            best = ConsiderEdge(a, b, x, best);
        }

        return best;
    }

    /// <summary>
    /// 世界坐标点是否落在碰撞体实体内部。用来判定"Ladder 下边界已经埋进地形"。
    /// 只支持实体型碰撞体（Polygon / Box）；Edge 没有内部，其余类型退化为包围盒。
    /// </summary>
    public static bool ContainsPoint(Collider2D collider, Vector2 worldPoint)
    {
        if (collider == null)
        {
            return false;
        }

        switch (collider)
        {
            case PolygonCollider2D polygon:
                return PolygonContainsPoint(polygon, worldPoint);
            case BoxCollider2D box:
                var local = (Vector2)box.transform.InverseTransformPoint(worldPoint) - box.offset;
                var half = box.size * 0.5f;
                return Mathf.Abs(local.x) <= half.x && Mathf.Abs(local.y) <= half.y;
            case EdgeCollider2D _:
                return false;
            default:
                return collider.bounds.Contains(worldPoint);
        }
    }

    private static bool PolygonContainsPoint(PolygonCollider2D polygon, Vector2 point)
    {
        var inside = false;
        for (var path = 0; path < polygon.pathCount; path++)
        {
            var points = polygon.GetPath(path);
            for (var i = 0; i < points.Length; i++)
            {
                var a = (Vector2)polygon.transform.TransformPoint(points[i] + polygon.offset);
                var b = (Vector2)polygon.transform.TransformPoint(points[(i + 1) % points.Length] + polygon.offset);
                if ((a.y > point.y) == (b.y > point.y))
                {
                    continue;
                }

                var crossingX = a.x + (point.y - a.y) / (b.y - a.y) * (b.x - a.x);
                if (point.x < crossingX)
                {
                    inside = !inside;
                }
            }
        }

        return inside;
    }

    private static float ConsiderEdge(Vector2 a, Vector2 b, float x, float best)
    {
        var minX = Mathf.Min(a.x, b.x);
        var maxX = Mathf.Max(a.x, b.x);
        if (x < minX || x > maxX)
        {
            return best;
        }

        var dx = b.x - a.x;
        var y = Mathf.Abs(dx) < 1e-6f
            ? Mathf.Max(a.y, b.y)
            : a.y + (b.y - a.y) * ((x - a.x) / dx);

        return float.IsNaN(best) || y > best ? y : best;
    }

    public static string HierarchyPath(Transform transform)
    {
        var parts = new List<string>();
        var current = transform;
        while (current != null)
        {
            parts.Add(current.name);
            current = current.parent;
        }

        parts.Reverse();
        return string.Join("/", parts);
    }

    /// <summary>把扫描结果整理成 Markdown 报告，便于贴到 Issue 或聊天里。</summary>
    public static string ToMarkdown(LadderGroundingScanResult result)
    {
        var builder = new StringBuilder();
        builder.AppendLine($"扫描场景数：{result.ScannedSceneCount}；Ladder 实例数：{result.Findings.Count}；" +
                           $"疑似放置问题（0 &lt; gap &lt; {result.Settings.SuspiciousMaxGap}）：{result.SuspiciousCount}");
        builder.AppendLine();

        AppendSection(builder, "A. 0 < gap < 0.2（Grounded 起攀会失败）",
            result.Of(LadderGroundingClassification.Suspicious));
        AppendSection(builder, "B. gap >= 0.2（间隙明显）",
            result.Of(LadderGroundingClassification.WideGap));
        AppendSection(builder, "C. 贴合 / 嵌入（正常）",
            result.Of(LadderGroundingClassification.FlushOrEmbedded));
        AppendSection(builder, "D. 攀爬区下方没有 SolidTerrain",
            result.Of(LadderGroundingClassification.NoTerrainBelow));

        if (result.Errors.Count > 0)
        {
            builder.AppendLine("### 扫描错误");
            foreach (var error in result.Errors)
            {
                builder.AppendLine("- " + error);
            }
        }

        return builder.ToString().TrimEnd();
    }

    private static void AppendSection(
        StringBuilder builder,
        string title,
        IEnumerable<LadderGroundingFinding> findings)
    {
        var ordered = findings
            .OrderBy(finding => finding.SceneName, StringComparer.Ordinal)
            .ThenBy(finding => finding.LadderPath, StringComparer.Ordinal)
            .ToArray();

        builder.AppendLine($"### {title}（{ordered.Length}）");
        if (ordered.Length == 0)
        {
            builder.AppendLine("（无）");
            builder.AppendLine();
            return;
        }

        builder.AppendLine("| 场景 | Ladder | 坐标 | 下边界 | gap | 下方地形 |");
        builder.AppendLine("| --- | --- | --- | --- | --- | --- |");
        foreach (var finding in ordered)
        {
            var gapText = float.IsNegativeInfinity(finding.WorstGap)
                ? "-"
                : $"{(finding.WorstGap > 0f ? finding.WorstGap : 0f):F4}（最坏 X={finding.WorstGapX:F2}，最小 {finding.MinGap:F4}）";
            builder.AppendLine(
                $"| {finding.SceneName} | {finding.LadderPath} | " +
                $"({finding.LadderPosition.x:F2}, {finding.LadderPosition.y:F2}) | " +
                $"{finding.BottomY:F3} | {gapText} | {finding.WorstGapSurface} |");
        }

        builder.AppendLine();
    }
}
