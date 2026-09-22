using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Covers the §3.14 resolution order: instance override first, then the catalog by map id, then by
/// scene path, and finally "no BGM" (silence, no error).
/// </summary>
public sealed class BgmCatalogTests
{
    private sealed class FakeLevelKeys : IBgmLevelKeySource
    {
        public readonly System.Collections.Generic.Dictionary<string, string> MapIdsByScene = new System.Collections.Generic.Dictionary<string, string>();

        public bool TryGetMapId(string scenePath, out string mapId)
        {
            return MapIdsByScene.TryGetValue(scenePath ?? string.Empty, out mapId);
        }
    }

    private static BgmCatalog CreateCatalog(params (string mapId, string scenePath, string sourceId)[] rows)
    {
        var catalog = ScriptableObject.CreateInstance<BgmCatalog>();
        var entries = new System.Collections.Generic.List<BgmCatalogEntry>();
        foreach (var row in rows)
        {
            var entry = new BgmCatalogEntry();
            entry.Configure(row.mapId, row.scenePath, row.sourceId, BgmSourceKind.ResidentAudioClip, null, string.Empty, 0.75f, 0.5f, 0.5f);
            entries.Add(entry);
        }

        catalog.SetEntries(entries);
        return catalog;
    }

    [TearDown]
    public void TearDown()
    {
        foreach (var catalog in Object.FindObjectsByType<BgmCatalog>(FindObjectsSortMode.None))
        {
            Object.DestroyImmediate(catalog);
        }
    }

    [Test]
    public void InstanceOverride_WinsOverTheCatalog()
    {
        var catalog = CreateCatalog(("world2_three_easy_pieces", string.Empty, "0x1000"));
        var levelKeys = new FakeLevelKeys();
        levelKeys.MapIdsByScene["Assets/Scenes/Main/World2/Levels/World2-ThreeEasyPieces.unity"] = "world2_three_easy_pieces";

        var resolved = catalog.Resolve(levelKeys, "Assets/Scenes/Main/World2/Levels/World2-ThreeEasyPieces.unity", "0xB6000002");

        Assert.AreEqual(BgmSourceResolution.InstanceOverride, resolved.Resolution);
        Assert.AreEqual(0xB6000002UL, resolved.SourceId);
        Assert.IsNull(resolved.Entry);
        Assert.IsTrue(resolved.HasSource);
    }

    [Test]
    public void Catalog_AnswersByMapId()
    {
        var catalog = CreateCatalog(
            ("world2_three_easy_pieces", string.Empty, "0x1000"),
            ("world3_tingling", string.Empty, "0x2000"));
        var levelKeys = new FakeLevelKeys();
        levelKeys.MapIdsByScene["Assets/Scenes/Main/World3/Levels/World3-Tingling.unity"] = "world3_tingling";

        var resolved = catalog.Resolve(levelKeys, "Assets/Scenes/Main/World3/Levels/World3-Tingling.unity", string.Empty);

        Assert.AreEqual(BgmSourceResolution.CatalogEntry, resolved.Resolution);
        Assert.AreEqual("world3_tingling", resolved.Entry.MapId);
        Assert.IsTrue(resolved.Entry.TryGetSourceId(out var sourceId));
        Assert.AreEqual(0x2000UL, sourceId);
    }

    [Test]
    public void Catalog_FallsBackToScenePathWhenTheLevelIsUnknown()
    {
        var catalog = CreateCatalog(
            (string.Empty, "Assets/Scenes/Main/Main.unity", "0x3000"));
        var levelKeys = new FakeLevelKeys();     // no map id for this scene

        var resolved = catalog.Resolve(levelKeys, "Assets/Scenes/Main/Main.unity", null);

        Assert.AreEqual(BgmSourceResolution.CatalogEntry, resolved.Resolution);
        Assert.AreEqual("Assets/Scenes/Main/Main.unity", resolved.Entry.ScenePath);
    }

    [Test]
    public void NoEntry_MeansNoBgmAndDoesNotThrow()
    {
        var catalog = CreateCatalog(("world2_three_easy_pieces", string.Empty, "0x1000"));
        var levelKeys = new FakeLevelKeys();
        levelKeys.MapIdsByScene["Assets/Scenes/Main/World2/Levels/World2-Hunt.unity"] = "world2_hunt";

        var resolved = catalog.Resolve(levelKeys, "Assets/Scenes/Main/World2/Levels/World2-Hunt.unity", "  ");

        Assert.AreEqual(BgmSourceResolution.None, resolved.Resolution);
        Assert.IsFalse(resolved.HasSource);
        Assert.IsNull(resolved.Entry);
    }
}
