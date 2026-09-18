using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Builds the KC064 validation scene. The scene is generated from this builder and holds
/// no artist-authored values, so a rebuild is safe; the Player prefab is only instantiated,
/// never modified.
/// </summary>
public static class KC064SteepSlopeBlockingBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC064_SteepSlopeBlocking";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string SpriteDirectory = CheckRoot + "/Sprites";
    private const string ScenePath = SceneDirectory + "/KC064_SteepSlopeBlocking.unity";
    private const string SpritePath = SpriteDirectory + "/KC064_White.png";
    private const string PlayerPrefabPath = "Assets/Common/Prefabs/Characters/Player.prefab";
    private const string NoFrictionMaterialPath = "Assets/Common/PhysicsMaterials/NoFriction.physicsMaterial2D";

    [MenuItem("Tools/KC064/Build Or Rebuild Steep Slope Blocking")]
    public static void BuildOrRebuild()
    {
        EnsureDirectories();
        AssetDatabase.Refresh();

        var squareSprite = BuildOrRebuildSquareSprite();
        var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        if (playerPrefab == null)
        {
            throw new FileNotFoundException($"Missing Player prefab: {PlayerPrefabPath}");
        }

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC064_SteepSlopeBlocking";
        CreateCamera();
        CreateFloor(squareSprite);
        CreateStations(squareSprite);

        var player = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab);
        player.name = "Player";
        var start = KC064SteepSlopeBlockingLayout.PlayerStart(0);
        player.transform.position = new Vector3(start.x, start.y, 0f);
        var controller = player.GetComponent<PlayerController>();
        var body = player.GetComponent<Rigidbody2D>();
        if (controller == null || body == null)
        {
            throw new FileNotFoundException("The common Player prefab must contain PlayerController and Rigidbody2D.");
        }

        var diagnosticsObject = new GameObject("SteepSlopeBlockingDiagnostics");
        diagnosticsObject.AddComponent<KC064SteepSlopeBlockingDiagnostics>().Configure(controller, body);

        EditorSceneManager.SaveScene(scene, ScenePath);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Selection.activeGameObject = player;
    }

    private static void EnsureDirectories()
    {
        Directory.CreateDirectory(CheckRoot);
        Directory.CreateDirectory(SceneDirectory);
        Directory.CreateDirectory(SpriteDirectory);
    }

    private static Sprite BuildOrRebuildSquareSprite()
    {
        var texture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        texture.SetPixel(0, 0, Color.white);
        texture.Apply();
        File.WriteAllBytes(SpritePath, texture.EncodeToPNG());
        Object.DestroyImmediate(texture);

        AssetDatabase.ImportAsset(SpritePath, ImportAssetOptions.ForceUpdate);
        var importer = (TextureImporter)AssetImporter.GetAtPath(SpritePath);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.spritePixelsPerUnit = 1f;
        importer.filterMode = FilterMode.Point;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();

        return AssetDatabase.LoadAssetAtPath<Sprite>(SpritePath);
    }

    private static void CreateCamera()
    {
        var cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        cameraObject.transform.position = new Vector3(0f, 3f, -10f);
        var camera = cameraObject.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 8f;
        camera.backgroundColor = new Color(0.06f, 0.09f, 0.15f, 1f);
    }

    private static void CreateFloor(Sprite sprite)
    {
        var centre = new Vector2(
            0f,
            KC064SteepSlopeBlockingLayout.FloorTopY - KC064SteepSlopeBlockingLayout.FloorThickness * 0.5f);
        CreateSolidBox(
            "Floor",
            sprite,
            centre,
            new Vector2(
                KC064SteepSlopeBlockingLayout.FloorWidth,
                KC064SteepSlopeBlockingLayout.FloorThickness),
            0f);
    }

    private static void CreateStations(Sprite sprite)
    {
        for (var i = 0; i < KC064SteepSlopeBlockingLayout.StationCount; i++)
        {
            var angle = KC064SteepSlopeBlockingLayout.Angles[i];
            var centre = KC064SteepSlopeBlockingLayout.RampCenter(i);
            CreateSolidBox(
                $"Station{i + 1}_{KC064SteepSlopeBlockingLayout.Labels[i]}",
                sprite,
                centre,
                new Vector2(
                    KC064SteepSlopeBlockingLayout.RampLength,
                    KC064SteepSlopeBlockingLayout.RampThickness),
                angle);

            var expectation = KC064SteepSlopeBlockingLayout.ExpectClimbable[i] ? "climbable" : "blocked";
            var stationX = KC064SteepSlopeBlockingLayout.StationX(i);
            CreateLabel(
                $"Station{i + 1}Label",
                $"{i + 1}: {KC064SteepSlopeBlockingLayout.Labels[i]} - {expectation}",
                new Vector2(stationX, 4.2f));
        }
    }

    private static void CreateSolidBox(
        string objectName,
        Sprite sprite,
        Vector2 position,
        Vector2 size,
        float rotationZ)
    {
        var surface = CreateVisualBox(
            objectName,
            sprite,
            position,
            size,
            rotationZ,
            new Color(0.25f, 0.69f, 0.5f),
            0);
        var collider = surface.AddComponent<BoxCollider2D>();
        collider.size = Vector2.one;
        collider.sharedMaterial = AssetDatabase.LoadAssetAtPath<PhysicsMaterial2D>(NoFrictionMaterialPath);
    }

    private static GameObject CreateVisualBox(
        string objectName,
        Sprite sprite,
        Vector2 position,
        Vector2 size,
        float rotationZ,
        Color color,
        int sortingOrder)
    {
        var surface = new GameObject(objectName);
        surface.transform.position = position;
        surface.transform.rotation = Quaternion.Euler(0f, 0f, rotationZ);
        surface.transform.localScale = new Vector3(size.x, size.y, 1f);
        var renderer = surface.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.color = color;
        renderer.sortingOrder = sortingOrder;
        return surface;
    }

    private static void CreateLabel(string objectName, string text, Vector2 position)
    {
        var label = new GameObject(objectName);
        label.transform.position = position;
        var mesh = label.AddComponent<TextMesh>();
        mesh.text = text;
        mesh.characterSize = 0.06f;
        mesh.fontSize = 32;
        mesh.anchor = TextAnchor.MiddleCenter;
        mesh.alignment = TextAlignment.Center;
        mesh.color = new Color(0.9f, 0.95f, 1f);
    }
}
