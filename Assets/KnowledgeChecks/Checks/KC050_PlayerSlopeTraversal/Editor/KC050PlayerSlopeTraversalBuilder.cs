using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class KC050PlayerSlopeTraversalBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC050_PlayerSlopeTraversal";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string SpriteDirectory = CheckRoot + "/Sprites";
    private const string ScenePath = SceneDirectory + "/KC050_PlayerSlopeTraversal.unity";
    private const string SpritePath = SpriteDirectory + "/KC050_White.png";
    private const string PlayerPrefabPath = "Assets/Common/Prefabs/Characters/Player.prefab";
    private const string NoFrictionMaterialPath = "Assets/Common/PhysicsMaterials/NoFriction.physicsMaterial2D";

    [MenuItem("Tools/KC050/Build Or Rebuild Player Slope Traversal")]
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
        scene.name = "KC050_PlayerSlopeTraversal";
        CreateCamera();
        CreateBackground(squareSprite);
        CreateGround(squareSprite);

        var player = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab);
        player.name = "Player";
        player.transform.position = new Vector3(-11f, -1.1f, 0f);
        var controller = player.GetComponent<PlayerController>();
        var body = player.GetComponent<Rigidbody2D>();
        if (controller == null || body == null)
        {
            throw new FileNotFoundException("The common Player prefab must contain PlayerController and Rigidbody2D.");
        }

        var diagnosticsObject = new GameObject("SlopeTraversalDiagnostics");
        diagnosticsObject.AddComponent<KC050SlopeTraversalDiagnostics>().Configure(controller, body);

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
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        texture.SetPixels(new[] { Color.white, Color.white, Color.white, Color.white });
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
        cameraObject.transform.position = new Vector3(1.5f, 0.5f, -10f);
        var camera = cameraObject.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 7.5f;
        camera.backgroundColor = new Color(0.06f, 0.09f, 0.15f, 1f);
    }

    private static void CreateBackground(Sprite sprite)
    {
        CreateVisualBox("Backdrop", sprite, new Vector2(1.5f, 0f), new Vector2(32f, 16f), 0f, new Color(0.12f, 0.17f, 0.27f), -2);
    }

    private static void CreateGround(Sprite sprite)
    {
        CreateSolidBox("LeftFlat", sprite, new Vector2(-10f, -2.3f), new Vector2(6.5f, 0.7f), 0f);
        CreateSolidBox("Slope10_893", sprite, new Vector2(-2.82f, -1.539f), new Vector2(8f, 0.7f), 10.893f);
        CreateSolidBox("MiddleFlat", sprite, new Vector2(2.6f, -0.79f), new Vector2(3f, 0.7f), 0f);
        CreateSolidBox("Slope25", sprite, new Vector2(7.58f, 0.933f), new Vector2(8f, 0.7f), 25f);
        CreateSolidBox("RightFlat", sprite, new Vector2(13f, 2.59f), new Vector2(4f, 0.7f), 0f);

        CreateLabel("Slope10Label", "10.893° continuous slope", new Vector2(-2.8f, 1.3f));
        CreateLabel("Slope25Label", "25° continuous slope", new Vector2(7.6f, 4.6f));
        CreateLabel("DirectionLabel", "← downhill       uphill →", new Vector2(2.6f, 5.3f));
    }

    private static void CreateSolidBox(string objectName, Sprite sprite, Vector2 position, Vector2 size, float rotationZ)
    {
        var surface = CreateVisualBox(objectName, sprite, position, size, rotationZ, new Color(0.25f, 0.69f, 0.5f), 0);
        var collider = surface.AddComponent<BoxCollider2D>();
        collider.size = Vector2.one;
        collider.sharedMaterial = AssetDatabase.LoadAssetAtPath<PhysicsMaterial2D>(NoFrictionMaterialPath);
    }

    private static GameObject CreateVisualBox(string objectName, Sprite sprite, Vector2 position, Vector2 size, float rotationZ, Color color, int sortingOrder)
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
