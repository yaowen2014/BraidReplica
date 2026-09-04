using NUnit.Framework;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class TyndallLightShaftBatchTests
{
    private const string BatchPrefabPath = "Assets/Common/Prefabs/Effects/TyndallLightShaftBatch.prefab";
    private const string ScenePath = "Assets/KnowledgeChecks/Checks/KC060_TyndallLightShaftLab/Scenes/KC060_ParallelSwayLab.unity";

    [Test]
    public void LengthDistributionUsesOnlyHorizontalDistanceFromTheEmissionCenter()
    {
        Assert.That(TyndallLightShaftBatch.CalculateLength(0f, 3f, 10f, 1f), Is.EqualTo(10f).Within(0.0001f));
        Assert.That(TyndallLightShaftBatch.CalculateLength(-1f, 3f, 10f, 1f), Is.EqualTo(3f).Within(0.0001f));
        Assert.That(TyndallLightShaftBatch.CalculateLength(0.5f, 3f, 10f, 1f), Is.EqualTo(6.5f).Within(0.0001f));
        Assert.That(TyndallLightShaftBatch.CalculateLength(-0.5f, 3f, 10f, 1f), Is.EqualTo(6.5f).Within(0.0001f));
    }

    [Test]
    public void BatchPrefabUsesATriggerRectangleAndSharedShaftTemplate()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BatchPrefabPath);
        Assert.That(prefab, Is.Not.Null);
        var batch = prefab.GetComponent<TyndallLightShaftBatch>();
        var area = prefab.GetComponent<BoxCollider2D>();
        Assert.That(batch, Is.Not.Null);
        Assert.That(area, Is.Not.Null);
        Assert.That(area.isTrigger, Is.True);
        Assert.That(prefab.GetComponent<Rigidbody2D>(), Is.Null);
    }

    [Test]
    public void ReusedKc060SceneContainsThreeBatchExamplesAndNoLegacySwayGroup()
    {
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
        try
        {
            Assert.That(scene.GetRootGameObjects().Any(root => root.name == "Parallel Sway Group"), Is.False);
            var batches = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<TyndallLightShaftBatch>()).ToArray();
            Assert.That(batches, Has.Length.EqualTo(3));
            Assert.That(batches.All(batch => batch.EmissionArea != null && batch.EmissionArea.isTrigger), Is.True);
            Assert.That(System.Array.Exists(EditorBuildSettings.scenes, entry => entry.path == ScenePath && entry.enabled), Is.True);
        }
        finally
        {
            EditorSceneManager.CloseScene(scene, true);
        }
    }
}
