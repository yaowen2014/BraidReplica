using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class TyndallLightShaftAssetTests
{
    private const string PrefabPath = "Assets/Common/Prefabs/Effects/TyndallLightShaft.prefab";
    private const string MaterialPath = "Assets/Common/Materials/Sprites/TyndallLightShaftSpriteUnlit.mat";

    [Test]
    public void PrefabUsesTheSharedTyndallLightShaftMaterialAndHasNoCollider()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);

        Assert.That(prefab, Is.Not.Null);
        Assert.That(material, Is.Not.Null);
        Assert.That(material.shader.name, Is.EqualTo("Custom/2D/TyndallLightShaftSpriteUnlit"));

        var renderer = prefab.GetComponent<SpriteRenderer>();
        Assert.That(renderer, Is.Not.Null);
        Assert.That(renderer.sharedMaterial, Is.SameAs(material));
        Assert.That(prefab.GetComponent<TyndallLightShaft>(), Is.Not.Null);
        Assert.That(prefab.GetComponent<Collider2D>(), Is.Null);
        Assert.That(prefab.GetComponent<Collider>(), Is.Null);
    }
}
