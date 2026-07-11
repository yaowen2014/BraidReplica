using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class KC040Physics2DCollisionLabBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC040_Physics2D_CollisionLab";
    private const string EditorDirectory = CheckRoot + "/Editor";
    private const string MaterialsDirectory = CheckRoot + "/Materials";
    private const string PrefabsDirectory = CheckRoot + "/Prefabs";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string ScriptsDirectory = CheckRoot + "/Scripts";
    private const string SpritesDirectory = CheckRoot + "/Sprites";
    private const string ScenePath = SceneDirectory + "/KC040_Physics2D_CollisionLab.unity";
    private const string BallPrefabPath = PrefabsDirectory + "/KC040_Ball.prefab";
    private const string SquarePrefabPath = PrefabsDirectory + "/KC040_Square.prefab";
    private const string WallPrefabPath = PrefabsDirectory + "/KC040_Wall.prefab";
    private const string BallAMaterialPath = MaterialsDirectory + "/KC040_BallA.physicsMaterial2D";
    private const string BallBMaterialPath = MaterialsDirectory + "/KC040_BallB.physicsMaterial2D";
    private const string WallMaterialPath = MaterialsDirectory + "/KC040_Wall.physicsMaterial2D";
    private const string SquareSpriteTexturePath = SpritesDirectory + "/KC040_WhiteSquare.png";
    private const string CircleSpriteTexturePath = SpritesDirectory + "/KC040_WhiteCircle.png";

    [MenuItem("Tools/KC040/Build Or Rebuild Physics2D Collision Lab")]
    public static void BuildOrRebuild()
    {
        EnsureDirectories();
        AssetDatabase.Refresh();

        var squareSprite = BuildOrRebuildSolidSprite(SquareSpriteTexturePath, 100, 100, false);
        var circleSprite = BuildOrRebuildSolidSprite(CircleSpriteTexturePath, 100, 100, true);
        var ballAMaterial = BuildOrRebuildPhysicsMaterial(BallAMaterialPath, "KC040_BallA", 0f, 1f);
        var ballBMaterial = BuildOrRebuildPhysicsMaterial(BallBMaterialPath, "KC040_BallB", 0f, 1f);
        var wallMaterial = BuildOrRebuildPhysicsMaterial(WallMaterialPath, "KC040_Wall", 0f, 1f);
        var ballPrefab = BuildOrRebuildBallPrefab(circleSprite, ballAMaterial);
        var squarePrefab = BuildOrRebuildSquarePrefab(squareSprite, ballAMaterial);
        var wallPrefab = BuildOrRebuildWallPrefab(squareSprite, wallMaterial);

        BuildOrRebuildScene(ballPrefab, squarePrefab, wallPrefab, ballAMaterial, ballBMaterial, wallMaterial);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }

    private static void EnsureDirectories()
    {
        Directory.CreateDirectory(CheckRoot);
        Directory.CreateDirectory(EditorDirectory);
        Directory.CreateDirectory(MaterialsDirectory);
        Directory.CreateDirectory(PrefabsDirectory);
        Directory.CreateDirectory(SceneDirectory);
        Directory.CreateDirectory(ScriptsDirectory);
        Directory.CreateDirectory(SpritesDirectory);
    }

    private static PhysicsMaterial2D BuildOrRebuildPhysicsMaterial(
        string path,
        string materialName,
        float friction,
        float bounciness)
    {
        var material = AssetDatabase.LoadAssetAtPath<PhysicsMaterial2D>(path);
        if (material == null)
        {
            material = new PhysicsMaterial2D(materialName);
            AssetDatabase.CreateAsset(material, path);
        }

        material.friction = friction;
        material.bounciness = bounciness;
        EditorUtility.SetDirty(material);
        return material;
    }

    private static Sprite BuildOrRebuildSolidSprite(string texturePath, int width, int height, bool circle)
    {
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
        var center = new Vector2((width - 1) * 0.5f, (height - 1) * 0.5f);
        var radius = Mathf.Min(width, height) * 0.5f - 0.5f;

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var color = Color.white;
                if (circle)
                {
                    var distance = Vector2.Distance(new Vector2(x, y), center);
                    color.a = distance <= radius ? 1f : 0f;
                }

                texture.SetPixel(x, y, color);
            }
        }

        texture.Apply();
        File.WriteAllBytes(texturePath, texture.EncodeToPNG());
        Object.DestroyImmediate(texture);

        AssetDatabase.ImportAsset(texturePath, ImportAssetOptions.ForceUpdate);
        var importer = (TextureImporter)AssetImporter.GetAtPath(texturePath);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.filterMode = FilterMode.Bilinear;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();

        var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(texturePath);
        if (sprite == null)
        {
            throw new FileNotFoundException($"Failed to create sprite at path: {texturePath}");
        }

        return sprite;
    }

    private static GameObject BuildOrRebuildBallPrefab(Sprite circleSprite, PhysicsMaterial2D colliderMaterial)
    {
        var root = new GameObject("KC040_Ball");
        var renderer = root.AddComponent<SpriteRenderer>();
        renderer.sprite = circleSprite;
        renderer.color = Color.white;
        renderer.sortingLayerName = "Default";
        renderer.sortingOrder = 2;

        var body = root.AddComponent<Rigidbody2D>();
        body.gravityScale = 0f;
        body.linearDamping = 0f;
        body.angularDamping = 0f;
        body.interpolation = RigidbodyInterpolation2D.None;
        body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        body.constraints = RigidbodyConstraints2D.FreezeRotation;
        body.mass = 1f;

        var collider = root.AddComponent<CircleCollider2D>();
        collider.radius = 0.5f;
        collider.sharedMaterial = colliderMaterial;

        root.AddComponent<CollisionProbe2D>();

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, BallPrefabPath);
        Object.DestroyImmediate(root);
        return prefab;
    }

    private static GameObject BuildOrRebuildSquarePrefab(Sprite squareSprite, PhysicsMaterial2D colliderMaterial)
    {
        var root = new GameObject("KC040_Square");
        var renderer = root.AddComponent<SpriteRenderer>();
        renderer.sprite = squareSprite;
        renderer.color = Color.white;
        renderer.sortingLayerName = "Default";
        renderer.sortingOrder = 2;

        var body = root.AddComponent<Rigidbody2D>();
        body.gravityScale = 0f;
        body.linearDamping = 0f;
        body.angularDamping = 0f;
        body.interpolation = RigidbodyInterpolation2D.None;
        body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        body.constraints = RigidbodyConstraints2D.None;
        body.mass = 1f;

        var collider = root.AddComponent<BoxCollider2D>();
        collider.size = Vector2.one;
        collider.sharedMaterial = colliderMaterial;

        root.AddComponent<CollisionProbe2D>();

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, SquarePrefabPath);
        Object.DestroyImmediate(root);
        return prefab;
    }

    private static GameObject BuildOrRebuildWallPrefab(Sprite squareSprite, PhysicsMaterial2D wallMaterial)
    {
        var root = new GameObject("KC040_Wall");
        var renderer = root.AddComponent<SpriteRenderer>();
        renderer.sprite = squareSprite;
        renderer.color = new Color(0.62f, 0.62f, 0.68f, 1f);
        renderer.sortingLayerName = "Default";
        renderer.sortingOrder = 1;

        var collider = root.AddComponent<BoxCollider2D>();
        collider.size = Vector2.one;
        collider.sharedMaterial = wallMaterial;

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, WallPrefabPath);
        Object.DestroyImmediate(root);
        return prefab;
    }

    private static void BuildOrRebuildScene(
        GameObject ballPrefab,
        GameObject squarePrefab,
        GameObject wallPrefab,
        PhysicsMaterial2D ballAMaterial,
        PhysicsMaterial2D ballBMaterial,
        PhysicsMaterial2D wallMaterial)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC040_Physics2D_CollisionLab";

        CreateMainCamera();

        var ballA = (GameObject)PrefabUtility.InstantiatePrefab(ballPrefab);
        ballA.name = "Ball_A";
        ballA.transform.position = new Vector3(-4f, 0f, 0f);
        ConfigureBallInstance(ballA, new Color(0.95f, 0.35f, 0.35f, 1f), ballAMaterial);

        var squareA = (GameObject)PrefabUtility.InstantiatePrefab(squarePrefab);
        squareA.name = "Square_A";
        squareA.transform.position = new Vector3(-4f, 2.5f, 0f);
        ConfigureSquareInstance(squareA, new Color(0.98f, 0.75f, 0.22f, 1f), ballAMaterial);

        var ballB = (GameObject)PrefabUtility.InstantiatePrefab(ballPrefab);
        ballB.name = "Ball_B";
        ballB.transform.position = new Vector3(0f, 0f, 0f);
        ConfigureBallInstance(ballB, new Color(0.24f, 0.62f, 0.95f, 1f), ballBMaterial);

        var wall = (GameObject)PrefabUtility.InstantiatePrefab(wallPrefab);
        wall.name = "Wall";
        wall.transform.position = Vector3.zero;
        wall.transform.localScale = new Vector3(0.35f, 4f, 1f);
        var wallCollider = wall.GetComponent<BoxCollider2D>();
        if (wallCollider != null)
        {
            wallCollider.sharedMaterial = wallMaterial;
        }

        var runnerObject = new GameObject("TestRunner");
        var runner = runnerObject.AddComponent<TestRunner2D>();
        runnerObject.AddComponent<KC040RuntimeTestCasePanel>();
        var runnerSerializedObject = new SerializedObject(runner);
        runnerSerializedObject.FindProperty("ballABody").objectReferenceValue = ballA.GetComponent<Rigidbody2D>();
        runnerSerializedObject.FindProperty("ballACollider").objectReferenceValue = ballA.GetComponent<CircleCollider2D>();
        runnerSerializedObject.FindProperty("ballAProbe").objectReferenceValue = ballA.GetComponent<CollisionProbe2D>();
        runnerSerializedObject.FindProperty("ballAMaterial").objectReferenceValue = ballAMaterial;
        runnerSerializedObject.FindProperty("squareABody").objectReferenceValue = squareA.GetComponent<Rigidbody2D>();
        runnerSerializedObject.FindProperty("squareACollider").objectReferenceValue = squareA.GetComponent<BoxCollider2D>();
        runnerSerializedObject.FindProperty("squareAProbe").objectReferenceValue = squareA.GetComponent<CollisionProbe2D>();
        runnerSerializedObject.FindProperty("squareAMaterial").objectReferenceValue = ballAMaterial;
        runnerSerializedObject.FindProperty("ballBBody").objectReferenceValue = ballB.GetComponent<Rigidbody2D>();
        runnerSerializedObject.FindProperty("ballBCollider").objectReferenceValue = ballB.GetComponent<CircleCollider2D>();
        runnerSerializedObject.FindProperty("ballBProbe").objectReferenceValue = ballB.GetComponent<CollisionProbe2D>();
        runnerSerializedObject.FindProperty("ballBMaterial").objectReferenceValue = ballBMaterial;
        runnerSerializedObject.FindProperty("wallTransform").objectReferenceValue = wall.transform;
        runnerSerializedObject.FindProperty("wallCollider").objectReferenceValue = wall.GetComponent<BoxCollider2D>();
        runnerSerializedObject.FindProperty("wallMaterial").objectReferenceValue = wallMaterial;
        runnerSerializedObject.FindProperty("runOnStart").boolValue = false;
        runnerSerializedObject.FindProperty("autoResetAfterCollision").boolValue = false;
        runnerSerializedObject.FindProperty("launchDelaySeconds").floatValue = 0.1f;
        runnerSerializedObject.FindProperty("autoResetDelaySeconds").floatValue = 0.5f;
        runnerSerializedObject.FindProperty("completionTimeoutSeconds").floatValue = 3f;
        runnerSerializedObject.FindProperty("selectedTestIndex").intValue = 0;
        runnerSerializedObject.ApplyModifiedPropertiesWithoutUndo();

        runner.LoadDefaultTestCases();
        runner.ApplySelectedTestCase();

        EditorSceneManager.SaveScene(scene, ScenePath);
    }

    private static void ConfigureBallInstance(GameObject ball, Color color, PhysicsMaterial2D material)
    {
        var renderer = ball.GetComponent<SpriteRenderer>();
        if (renderer != null)
        {
            renderer.color = color;
        }

        var collider = ball.GetComponent<CircleCollider2D>();
        if (collider != null)
        {
            collider.sharedMaterial = material;
        }
    }

    private static void ConfigureSquareInstance(GameObject square, Color color, PhysicsMaterial2D material)
    {
        var renderer = square.GetComponent<SpriteRenderer>();
        if (renderer != null)
        {
            renderer.color = color;
        }

        var collider = square.GetComponent<BoxCollider2D>();
        if (collider != null)
        {
            collider.sharedMaterial = material;
        }
    }

    private static void CreateMainCamera()
    {
        var cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        cameraObject.transform.position = new Vector3(0f, 0f, -10f);

        var camera = cameraObject.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 5f;
        camera.backgroundColor = new Color(0.12f, 0.12f, 0.16f, 1f);

        cameraObject.AddComponent<AudioListener>();
    }
}
