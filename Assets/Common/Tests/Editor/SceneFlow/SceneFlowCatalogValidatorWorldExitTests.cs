using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 回归 #225：WorldExit 门按设计不携带显式目标（目的地在运行时从当前 World 推断），
/// 构建校验必须用 <see cref="LevelDoor.TryResolveWorldExitTarget"/> 解析目的地，
/// 而不是要求 targetMapId —— 后者会把每一扇 WorldExit 门都判成"未迁移"。
/// </summary>
public sealed class SceneFlowCatalogValidatorWorldExitTests
{
    private const string CatalogPath = "Assets/Common/Resources/SceneFlow/SceneFlowCatalog.asset";
    private const string WorldExitDoorPrefabPath = "Assets/Common/Prefabs/LevelFlow/WorldExitDoor.prefab";
    private const string MainEntryMapId = "main_entry";

    private SceneFlowCatalog catalog;

    [SetUp]
    public void LoadCatalog()
    {
        catalog = AssetDatabase.LoadAssetAtPath<SceneFlowCatalog>(CatalogPath);
        Assert.That(catalog, Is.Not.Null, $"缺少 {CatalogPath}");
    }

    [TestCase("world2_leap_of_faith", "world2_leap_of_faith_exit")]
    [TestCase("world3_tingling", "world3_tingling_exit")]
    public void WorldExitDoorInLevelValidatesCleanly(string mapId, string doorId)
    {
        Assert.That(catalog.TryGetMap(mapId, out var sourceMap), Is.True, $"catalog 里缺少 map '{mapId}'");
        Assert.That(sourceMap.MapType, Is.EqualTo(MapType.Level), $"'{mapId}' 应为关卡场景");

        var scenesByMapId = new Dictionary<string, Scene>(StringComparer.Ordinal);
        var openedScenes = new List<Scene>();
        try
        {
            IncludeScene(catalog, MainEntryMapId, scenesByMapId, openedScenes);

            using var doorScope = new DoorScope(WorldExitDoorPrefabPath, doorId);
            var messages = new List<SceneFlowValidationMessage>();

            SceneFlowCatalogValidator.ValidateDoor(catalog, sourceMap, doorScope.Door, scenesByMapId, messages);

            Assert.That(messages, Is.Empty, Describe(messages));
        }
        finally
        {
            CloseScenes(openedScenes);
        }
    }

    [Test]
    public void WorldExitDoorOutsideAnyRegisteredMapReportsError()
    {
        using var doorScope = new DoorScope(WorldExitDoorPrefabPath, "world2_leap_of_faith_exit");
        var messages = new List<SceneFlowValidationMessage>();

        SceneFlowCatalogValidator.ValidateDoor(catalog, null, doorScope.Door, EmptyScenes, messages);

        AssertHasErrorContaining(messages, "cannot resolve its destination");
    }

    [Test]
    public void WorldExitDoorInMapWithoutWorldReportsError()
    {
        // main_entry 是 MainEntry 地图，WorldId 为 0，不存在"当前 World"可用于推断出口。
        Assert.That(catalog.TryGetMap(MainEntryMapId, out var sourceMap), Is.True, $"catalog 里缺少 map '{MainEntryMapId}'");

        using var doorScope = new DoorScope(WorldExitDoorPrefabPath, "main_entry_exit");
        var messages = new List<SceneFlowValidationMessage>();

        SceneFlowCatalogValidator.ValidateDoor(catalog, sourceMap, doorScope.Door, EmptyScenes, messages);

        AssertHasErrorContaining(messages, "cannot resolve its destination");
    }

    [Test]
    public void WorldExitDoorWithoutMainEntryReportsError()
    {
        Assert.That(catalog.TryGetMap("world2_leap_of_faith", out var sourceMap), Is.True, "catalog 里缺少 map 'world2_leap_of_faith'");

        var catalogWithoutMainEntry = UnityEngine.Object.Instantiate(catalog);
        using var doorScope = new DoorScope(WorldExitDoorPrefabPath, "world2_leap_of_faith_exit");
        try
        {
            var serializedCatalog = new SerializedObject(catalogWithoutMainEntry);
            var mainEntryProperty = serializedCatalog.FindProperty("mainEntry");
            Assert.That(mainEntryProperty, Is.Not.Null, "SceneFlowCatalog.mainEntry 字段名发生变化");
            mainEntryProperty.FindPropertyRelative("mapId").stringValue = string.Empty;
            serializedCatalog.ApplyModifiedPropertiesWithoutUndo();

            Assert.That(catalogWithoutMainEntry.TryGetMainEntry(out _), Is.False, "克隆后的 catalog 仍能解析出 main entry，测试前置条件不成立");

            var messages = new List<SceneFlowValidationMessage>();
            SceneFlowCatalogValidator.ValidateDoor(catalogWithoutMainEntry, sourceMap, doorScope.Door, EmptyScenes, messages);

            AssertHasErrorContaining(messages, "cannot resolve its destination");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(catalogWithoutMainEntry);
        }
    }

    private static readonly Dictionary<string, Scene> EmptyScenes = new(StringComparer.Ordinal);

    private static void IncludeScene(
        SceneFlowCatalog catalog,
        string mapId,
        Dictionary<string, Scene> destination,
        List<Scene> openedScenes)
    {
        Assert.That(catalog.TryGetMap(mapId, out var map), Is.True, $"catalog 里缺少 map '{mapId}'");
        var scene = SceneManager.GetSceneByPath(map.ScenePath);
        if (!scene.isLoaded)
        {
            scene = EditorSceneManager.OpenScene(map.ScenePath, OpenSceneMode.Additive);
            openedScenes.Add(scene);
        }

        destination[map.MapId] = scene;
    }

    private static void CloseScenes(List<Scene> openedScenes)
    {
        for (var i = openedScenes.Count - 1; i >= 0; i--)
        {
            EditorSceneManager.CloseScene(openedScenes[i], removeScene: true);
        }

        openedScenes.Clear();
    }

    private static void AssertHasErrorContaining(IReadOnlyList<SceneFlowValidationMessage> messages, string expectedFragment)
    {
        var errors = messages
            .Where(message => message.Severity == SceneFlowValidationSeverity.Error)
            .Select(message => message.Message)
            .ToArray();

        Assert.That(errors, Is.Not.Empty, $"期望至少一条 Error，实际消息：\n{Describe(messages)}");
        Assert.That(
            errors.Any(error => error.Contains(expectedFragment, StringComparison.Ordinal)),
            Is.True,
            $"期望报错包含 '{expectedFragment}'，实际：\n{string.Join("\n", errors)}");
    }

    private static string Describe(IReadOnlyList<SceneFlowValidationMessage> messages)
    {
        return messages.Count == 0
            ? "(no messages)"
            : string.Join("\n", messages.Select(message => $"{message.Severity}: {message.Message}"));
    }

    /// <summary>
    /// 在独立临时场景里实例化真实预制体，避免把测试对象写进用户当前打开的场景。
    /// </summary>
    private sealed class DoorScope : IDisposable
    {
        private readonly Scene previousActiveScene;
        private readonly Scene scratchScene;

        public DoorScope(string prefabPath, string doorId)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            Assert.That(prefab, Is.Not.Null, $"缺少 {prefabPath}");

            previousActiveScene = SceneManager.GetActiveScene();
            scratchScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            EditorSceneManager.SetActiveScene(scratchScene);

            try
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                Door = instance.GetComponentInChildren<LevelDoor>(true);
                Assert.That(Door, Is.Not.Null, $"'{prefabPath}' 上没有 LevelDoor");

                var serializedDoor = new SerializedObject(Door);
                serializedDoor.FindProperty("doorId").stringValue = doorId;
                serializedDoor.ApplyModifiedPropertiesWithoutUndo();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public LevelDoor Door { get; }

        public void Dispose()
        {
            if (previousActiveScene.IsValid() && previousActiveScene.isLoaded)
            {
                EditorSceneManager.SetActiveScene(previousActiveScene);
            }

            if (scratchScene.IsValid() && scratchScene.isLoaded)
            {
                EditorSceneManager.CloseScene(scratchScene, removeScene: true);
            }
        }
    }
}
