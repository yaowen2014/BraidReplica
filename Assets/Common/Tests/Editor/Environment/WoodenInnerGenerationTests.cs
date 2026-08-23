using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class WoodenInnerGenerationTests
{
    private const string TemporaryPrefabPath = "Assets/Common/Tests/Editor/Environment/WoodenInnerGenerationTests_Temporary.prefab";

    [Test]
    public void GeneratingSecondInstanceDoesNotInvalidateFirstInstanceSprites()
    {
        GameObject prefabContents = null;
        string firstLibraryPath = null;
        string secondLibraryPath = null;
        try
        {
            CreateTemporaryPrefab();
            prefabContents = PrefabUtility.LoadPrefabContents(TemporaryPrefabPath);
            var woodenInners = prefabContents.GetComponentsInChildren<WoodenInner>();
            var first = woodenInners.Single(woodenInner => woodenInner.name == "Wooden Inner First");
            var second = woodenInners.Single(woodenInner => woodenInner.name == "Wooden Inner Second");

            WoodenInnerEditorUtility.Generate(first);
            var firstSprites = first.GeneratedFragmentsRoot.GetComponentsInChildren<SpriteRenderer>()
                .Select(renderer => renderer.sprite)
                .ToArray();
            firstLibraryPath = AssetDatabase.GetAssetPath(first.GeneratedSpriteLibrary);

            WoodenInnerEditorUtility.Generate(second);
            secondLibraryPath = AssetDatabase.GetAssetPath(second.GeneratedSpriteLibrary);

            Assert.That(firstSprites, Is.Not.Empty);
            Assert.That(firstSprites.All(sprite => sprite != null), Is.True);
            Assert.That(first.GeneratedFragmentsRoot.GetComponentsInChildren<SpriteRenderer>()
                .Select(renderer => renderer.sprite), Is.EqualTo(firstSprites));
            Assert.That(second.GeneratedFragmentsRoot.GetComponentsInChildren<SpriteRenderer>()
                .All(renderer => renderer.sprite != null), Is.True);
            Assert.That(firstLibraryPath, Is.Not.EqualTo(secondLibraryPath));
        }
        finally
        {
            if (prefabContents != null)
            {
                PrefabUtility.UnloadPrefabContents(prefabContents);
            }

            DeleteAssetIfPresent(firstLibraryPath);
            DeleteAssetIfPresent(secondLibraryPath);
            DeleteAssetIfPresent(TemporaryPrefabPath);
            AssetDatabase.SaveAssets();
        }
    }

    private static void CreateTemporaryPrefab()
    {
        var root = new GameObject("Wooden Inner Generation Test Root");
        try
        {
            var first = new GameObject("Wooden Inner First");
            first.transform.SetParent(root.transform, false);
            first.AddComponent<WoodenInner>();

            var second = new GameObject("Wooden Inner Second");
            second.transform.SetParent(root.transform, false);
            second.AddComponent<WoodenInner>();

            PrefabUtility.SaveAsPrefabAsset(root, TemporaryPrefabPath);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static void DeleteAssetIfPresent(string assetPath)
    {
        if (!string.IsNullOrWhiteSpace(assetPath) && AssetDatabase.LoadMainAssetAtPath(assetPath) != null)
        {
            AssetDatabase.DeleteAsset(assetPath);
        }
    }
}
