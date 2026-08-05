using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

public static class KC047SortingGroupBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC047_SortingGroup";
    private const string PrefabDirectory = CheckRoot + "/Prefabs";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string ScenePath = SceneDirectory + "/KC047_SortingGroup.unity";
    private const string HighOrderPrefabPath = PrefabDirectory + "/SortingGroupDemoA.prefab";
    private const string LowOrderPrefabPath = PrefabDirectory + "/SortingGroupDemoB.prefab";
    private const string SpikeSpritePath = "Assets/Images/Environment/DeadlySurface/SpikesSprite.png";

    [MenuItem("Tools/KC047/Build Or Rebuild SortingGroup Validation")]
    public static void BuildOrRebuild()
    {
        EnsureDirectories();

        var previousActiveScene = SceneManager.GetActiveScene();
        var validationScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        EditorSceneManager.SetActiveScene(validationScene);

        try
        {
            var sprite = LoadDemoSprite();
            var highOrderPrefab = CreateDemoPrefab(
                "SortingGroupDemoA",
                HighOrderPrefabPath,
                sprite,
                sortingOrder: 10,
                new[]
                {
                    new Color(0.12f, 0.43f, 0.92f, 1f),
                    new Color(0.18f, 0.72f, 1f, 1f),
                    new Color(0.78f, 0.94f, 1f, 1f)
                });
            var lowOrderPrefab = CreateDemoPrefab(
                "SortingGroupDemoB",
                LowOrderPrefabPath,
                sprite,
                sortingOrder: 0,
                new[]
                {
                    new Color(0.92f, 0.2f, 0.18f, 1f),
                    new Color(1f, 0.52f, 0.12f, 1f),
                    new Color(1f, 0.88f, 0.22f, 1f)
                });

            CreateCamera();
            CreateDemoInstance(highOrderPrefab, "SortingGroupDemoA_HighOrder", Vector3.zero);
            CreateDemoInstance(lowOrderPrefab, "SortingGroupDemoB_LowOrder", Vector3.zero);
            CreateInstructions();

            EditorSceneManager.SaveScene(validationScene, ScenePath);
        }
        finally
        {
            if (previousActiveScene.IsValid() && previousActiveScene.isLoaded)
            {
                EditorSceneManager.SetActiveScene(previousActiveScene);
            }

            EditorSceneManager.CloseScene(validationScene, true);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }
    }

    private static void EnsureDirectories()
    {
        Directory.CreateDirectory(CheckRoot);
        Directory.CreateDirectory(PrefabDirectory);
        Directory.CreateDirectory(SceneDirectory);
    }

    private static Sprite LoadDemoSprite()
    {
        var sprite = AssetDatabase.LoadAllAssetsAtPath(SpikeSpritePath)
            .OfType<Sprite>()
            .FirstOrDefault(candidate => candidate.name == "SpikesSprite_Big");
        if (sprite == null)
        {
            throw new MissingReferenceException($"Missing demo sprite 'SpikesSprite_Big' at '{SpikeSpritePath}'.");
        }

        return sprite;
    }

    private static GameObject CreateDemoPrefab(
        string prefabName,
        string prefabPath,
        Sprite sprite,
        int sortingOrder,
        Color[] colors)
    {
        var root = new GameObject(prefabName, typeof(SortingGroup));
        try
        {
            var sortingGroup = root.GetComponent<SortingGroup>();
            sortingGroup.sortingLayerName = "Default";
            sortingGroup.sortingOrder = sortingOrder;

            var offsets = new[]
            {
                new Vector3(-0.55f, 0.26f, 0f),
                new Vector3(0f, 0f, 0f),
                new Vector3(0.55f, -0.26f, 0f)
            };
            var names = new[] { "Back", "Middle", "Front" };
            for (var index = 0; index < 3; index++)
            {
                var child = new GameObject(names[index], typeof(SpriteRenderer));
                child.transform.SetParent(root.transform, false);
                child.transform.localPosition = offsets[index];

                var renderer = child.GetComponent<SpriteRenderer>();
                renderer.sprite = sprite;
                renderer.color = colors[index];
                renderer.sortingLayerName = "Default";
                renderer.sortingOrder = index;
            }

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            if (prefab == null)
            {
                throw new InvalidOperationException($"Failed to save '{prefabPath}'.");
            }

            return prefab;
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    private static void CreateCamera()
    {
        var cameraObject = new GameObject("Main Camera", typeof(Camera));
        cameraObject.tag = "MainCamera";
        cameraObject.transform.position = new Vector3(0f, 0f, -10f);

        var camera = cameraObject.GetComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 3.6f;
        camera.backgroundColor = new Color(0.08f, 0.1f, 0.15f, 1f);
        camera.clearFlags = CameraClearFlags.SolidColor;
    }

    private static void CreateDemoInstance(GameObject prefab, string instanceName, Vector3 position)
    {
        var instance = PrefabUtility.InstantiatePrefab(prefab) as GameObject;
        if (instance == null)
        {
            throw new InvalidOperationException($"Failed to instantiate '{prefab.name}'.");
        }

        instance.name = instanceName;
        instance.transform.position = position;
    }

    private static void CreateInstructions()
    {
        var instructions = new GameObject("Instructions", typeof(TextMesh));
        instructions.transform.position = new Vector3(-4.5f, 2.55f, 0f);

        var textMesh = instructions.GetComponent<TextMesh>();
        textMesh.text = "SortingGroup Demo\nA: Order 10 (blue)\nB: Order 0 (orange)\nChange A Order in Layer to -10 to reverse the group stacking.";
        textMesh.characterSize = 0.18f;
        textMesh.fontSize = 48;
        textMesh.anchor = TextAnchor.UpperLeft;
        textMesh.alignment = TextAlignment.Left;
        textMesh.color = Color.white;
    }
}
