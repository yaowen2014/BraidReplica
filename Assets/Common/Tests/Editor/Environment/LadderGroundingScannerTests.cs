using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Ladder 贴地扫描的几何与分类判定。因为 EditMode 里不能可靠地依赖物理世界查询，
/// 扫描器用的是碰撞体几何（多边形/盒子/边），这里直接对这些纯函数做边界覆盖。
/// </summary>
public sealed class LadderGroundingScannerTests
{
    private GameObject root;

    [TearDown]
    public void TearDown()
    {
        if (root != null)
        {
            Object.DestroyImmediate(root);
            root = null;
        }
    }

    private T AddCollider<T>() where T : Collider2D
    {
        root = new GameObject("LadderGroundingTest");
        return root.AddComponent<T>();
    }

    [Test]
    public void BoxSurfaceTopIsTheBoxTopInsideItsWidth()
    {
        var box = AddCollider<BoxCollider2D>();
        box.size = new Vector2(2f, 4f);
        box.offset = new Vector2(0f, 1f);

        Assert.That(LadderGroundingScanner.SurfaceTopAtX(box, 0f), Is.EqualTo(3f).Within(1e-4f));
        Assert.That(LadderGroundingScanner.SurfaceTopAtX(box, 0.9f), Is.EqualTo(3f).Within(1e-4f));
        Assert.That(float.IsNaN(LadderGroundingScanner.SurfaceTopAtX(box, 1.5f)), Is.True,
            "横向范围外应返回 NaN，避免把旁边的地形算成梯子脚下的地面");
    }

    [Test]
    public void PolygonSurfaceTopFollowsTheSlope()
    {
        var polygon = AddCollider<PolygonCollider2D>();
        polygon.pathCount = 1;
        polygon.SetPath(0, new[]
        {
            new Vector2(-1f, -1f),
            new Vector2(1f, -1f),
            new Vector2(0f, 1f)
        });

        Assert.That(LadderGroundingScanner.SurfaceTopAtX(polygon, 0f), Is.EqualTo(1f).Within(1e-4f));
        // 顶点 (0,1) 到 (1,-1) 的斜边：x=0.5 处 y=0；左侧斜边对称。
        Assert.That(LadderGroundingScanner.SurfaceTopAtX(polygon, 0.5f), Is.EqualTo(0f).Within(1e-4f));
        Assert.That(LadderGroundingScanner.SurfaceTopAtX(polygon, -0.5f), Is.EqualTo(0f).Within(1e-4f));
        Assert.That(float.IsNaN(LadderGroundingScanner.SurfaceTopAtX(polygon, 2f)), Is.True);
    }

    [Test]
    public void EdgeSurfaceTopUsesTheHighestEdgeAtThatX()
    {
        var edge = AddCollider<EdgeCollider2D>();
        edge.points = new[]
        {
            new Vector2(-2f, 0f),
            new Vector2(0f, 1f),
            new Vector2(2f, -1f)
        };

        Assert.That(LadderGroundingScanner.SurfaceTopAtX(edge, 0f), Is.EqualTo(1f).Within(1e-4f));
        Assert.That(LadderGroundingScanner.SurfaceTopAtX(edge, -1f), Is.EqualTo(0.5f).Within(1e-4f));
        Assert.That(LadderGroundingScanner.SurfaceTopAtX(edge, 3f), Is.NaN);
    }

    [Test]
    public void GapClassificationRespectsAttachToleranceAndWideGapBoundary()
    {
        var settings = new LadderGroundingSettings
        {
            AttachTolerance = 0.01f,
            SuspiciousMaxGap = 0.2f
        };

        Assert.That(LadderGroundingScanner.ClassifyGap(-0.05f, settings),
            Is.EqualTo(LadderGroundingClassification.FlushOrEmbedded), "嵌入地形属于正常");
        Assert.That(LadderGroundingScanner.ClassifyGap(0f, settings),
            Is.EqualTo(LadderGroundingClassification.FlushOrEmbedded), "完全贴合属于正常");
        Assert.That(LadderGroundingScanner.ClassifyGap(0.01f, settings),
            Is.EqualTo(LadderGroundingClassification.FlushOrEmbedded), "恰好在起攀容差内仍可起攀");
        Assert.That(LadderGroundingScanner.ClassifyGap(0.011f, settings),
            Is.EqualTo(LadderGroundingClassification.Suspicious), "超出容差即无法从地面起攀");
        Assert.That(LadderGroundingScanner.ClassifyGap(0.199f, settings),
            Is.EqualTo(LadderGroundingClassification.Suspicious));
        Assert.That(LadderGroundingScanner.ClassifyGap(0.2f, settings),
            Is.EqualTo(LadderGroundingClassification.WideGap), "0.2 起算间隙明显");
        Assert.That(LadderGroundingScanner.ClassifyGap(3f, settings),
            Is.EqualTo(LadderGroundingClassification.WideGap));
    }

    [Test]
    public void TerrainDetectionFollowsSolidObstacleMarker()
    {
        var plain = AddCollider<BoxCollider2D>();
        Assert.That(LadderGroundingScanner.IsTerrain(plain), Is.False, "没有 SolidObstacleMarker 的不算 SolidTerrain");

        root.AddComponent<SolidObstacleMarker>();
        Assert.That(LadderGroundingScanner.IsTerrain(plain), Is.True, "带 SolidObstacleMarker 的算 SolidTerrain");
    }

    [Test]
    public void ContainsPointDetectsEmbeddedLadderBase()
    {
        var box = AddCollider<BoxCollider2D>();
        box.size = new Vector2(2f, 2f);
        box.offset = Vector2.zero;

        Assert.That(LadderGroundingScanner.ContainsPoint(box, Vector2.zero), Is.True, "盒内点算嵌入");
        Assert.That(LadderGroundingScanner.ContainsPoint(box, new Vector2(0f, 1.5f)), Is.False, "盒外点不算嵌入");
        Assert.That(LadderGroundingScanner.ContainsPoint(box, new Vector2(1.5f, 0f)), Is.False);

        var polygon = root.AddComponent<PolygonCollider2D>();
        polygon.pathCount = 1;
        polygon.SetPath(0, new[]
        {
            new Vector2(-1f, -1f),
            new Vector2(1f, -1f),
            new Vector2(0f, 1f)
        });

        Assert.That(LadderGroundingScanner.ContainsPoint(polygon, new Vector2(0f, 0f)), Is.True,
            "三角形内部算嵌入");
        Assert.That(LadderGroundingScanner.ContainsPoint(polygon, new Vector2(0.9f, 0.9f)), Is.False,
            "三角形外部不算嵌入");
    }
}
