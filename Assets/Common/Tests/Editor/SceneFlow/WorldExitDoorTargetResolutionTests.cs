using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// WorldExit doors resolve their destination at runtime: leave the current world and land
/// on the Main scene door of that world (world{N}_entry).
/// </summary>
public sealed class WorldExitDoorTargetResolutionTests
{
    private const string CatalogPath = "Assets/Common/Resources/SceneFlow/SceneFlowCatalog.asset";
    private const string WorldExitDoorPrefabPath = "Assets/Common/Prefabs/LevelFlow/WorldExitDoor.prefab";
    private const string WorldDoorPrefabPath = "Assets/Common/Prefabs/LevelFlow/WorldDoor.prefab";

    private SceneFlowCatalog catalog;

    [SetUp]
    public void LoadCatalog()
    {
        catalog = AssetDatabase.LoadAssetAtPath<SceneFlowCatalog>(CatalogPath);
        Assert.That(catalog, Is.Not.Null, $"缺少 {CatalogPath}");
    }

    [TestCase("world2_hunt", "world2_entry")]
    [TestCase("world2_leap_of_faith", "world2_entry")]
    [TestCase("world3_tingling", "world3_entry")]
    [TestCase("world3_phase", "world3_entry")]
    public void WorldExitTargetUsesCurrentWorldEntryDoorInMain(string mapId, string expectedTargetDoorId)
    {
        Assert.That(catalog.TryGetMap(mapId, out var currentMap), Is.True, $"catalog 里缺少 map '{mapId}'");

        var resolved = LevelDoor.TryResolveWorldExitTarget(
            catalog, currentMap, out var targetMapId, out var targetDoorId, out var error);

        Assert.That(resolved, Is.True, error);
        Assert.That(targetMapId, Is.EqualTo("main_entry"));
        Assert.That(targetDoorId, Is.EqualTo(expectedTargetDoorId));
    }

    [TestCase("world2_leap_of_faith")]
    [TestCase("world3_tingling")]
    public void ResolvedTargetIsAValidDoorRouteFromTheLevel(string mapId)
    {
        Assert.That(catalog.TryGetMap(mapId, out var currentMap), Is.True, $"catalog 里缺少 map '{mapId}'");
        Assert.That(currentMap.MapType, Is.EqualTo(MapType.Level), $"'{mapId}' 应为关卡场景");

        Assert.That(
            LevelDoor.TryResolveWorldExitTarget(catalog, currentMap, out var targetMapId, out _, out var resolveError),
            Is.True,
            resolveError);
        Assert.That(catalog.TryGetMap(targetMapId, out var targetMap), Is.True);

        // 回归保护：解析出来的目标必须是 SceneFlowNavigation 允许的路线，
        // 否则门会在运行时被 LevelTransitionManager 拒绝。
        var isValid = SceneFlowNavigation.TryValidateTransition(
            currentMap, targetMap, SceneFlowEntryReason.Door, out var routeError);

        Assert.That(isValid, Is.True, routeError);
    }

    [Test]
    public void SceneWithoutWorldIdIsRejected()
    {
        Assert.That(catalog.TryGetMap("main_entry", out var mainEntryMap), Is.True);

        var resolved = LevelDoor.TryResolveWorldExitTarget(
            catalog, mainEntryMap, out _, out _, out var error);

        Assert.That(resolved, Is.False);
        Assert.That(error, Does.Contain("does not belong to a world"));
    }

    [Test]
    public void SceneMissingFromCatalogIsRejected()
    {
        var resolved = LevelDoor.TryResolveWorldExitTarget(
            catalog, null, out _, out _, out var error);

        Assert.That(resolved, Is.False);
        Assert.That(error, Does.Contain("not registered in SceneFlowCatalog"));
    }

    [Test]
    public void MissingCatalogIsRejected()
    {
        catalog.TryGetMap("world3_tingling", out var currentMap);

        var resolved = LevelDoor.TryResolveWorldExitTarget(
            null, currentMap, out _, out _, out var error);

        Assert.That(resolved, Is.False);
        Assert.That(error, Does.Contain("SceneFlowCatalog is missing"));
    }

    [Test]
    public void PrefabUsesWorldExitModeAndKeepsWorldDoorAppearance()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(WorldExitDoorPrefabPath);
        Assert.That(prefab, Is.Not.Null, $"缺少 {WorldExitDoorPrefabPath}");

        var door = prefab.GetComponentInChildren<LevelDoor>(true);
        Assert.That(door, Is.Not.Null, "WorldExitDoor 上没有 LevelDoor");
        Assert.That(door.TargetMode, Is.EqualTo(LevelDoorTargetMode.WorldExit));
        Assert.That(door.DoorRole, Is.EqualTo(DoorEndpointRole.Exit));
        Assert.That(door.TargetMapId, Is.Empty, "WorldExit 模式下不应保留显式目标 map");
        Assert.That(door.TargetDoorId, Is.Empty, "WorldExit 模式下不应保留显式目标门 id");
        Assert.That(DoorIdGenerationPolicy.GetKind(door), Is.EqualTo(DoorIdGenerationKind.WorldExitDoor));

        var worldDoorPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(WorldDoorPrefabPath);
        Assert.That(worldDoorPrefab, Is.Not.Null);
        Assert.That(
            DescribeSprite(prefab),
            Is.EqualTo(DescribeSprite(worldDoorPrefab)),
            "WorldExitDoor 应与 WorldDoor 共用外观");
    }

    private static string DescribeSprite(GameObject prefab)
    {
        var renderer = prefab.GetComponentInChildren<SpriteRenderer>(true);
        if (renderer == null)
        {
            return "no-sprite-renderer";
        }

        var spriteName = renderer.sprite != null ? renderer.sprite.name : "null";
        return $"{spriteName}|order={renderer.sortingOrder}|scale={renderer.transform.localScale}";
    }
}
