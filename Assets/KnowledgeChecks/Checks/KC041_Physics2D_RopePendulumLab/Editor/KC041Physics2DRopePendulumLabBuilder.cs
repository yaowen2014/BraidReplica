using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class KC041Physics2DRopePendulumLabBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC041_Physics2D_RopePendulumLab";
    private const string MaterialsDirectory = CheckRoot + "/Materials";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string SpritesDirectory = CheckRoot + "/Sprites";
    private const string ScenePath = SceneDirectory + "/KC041_Physics2D_RopePendulumLab.unity";
    private const string SpritePath = SpritesDirectory + "/KC041_WhiteSquare.png";
    private const string RopeMaterialPath = MaterialsDirectory + "/KC041_RopeLine.mat";

    [MenuItem("Tools/KC041/Build Or Rebuild Physics2D Rope Pendulum Lab")]
    public static void BuildOrRebuild()
    {
        EnsureDirectories();
        var squareSprite = BuildOrRebuildSquareSprite();
        var ropeMaterial = BuildOrRebuildRopeMaterial();

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC041_Physics2D_RopePendulumLab";

        CreateCamera();
        var platformBody = CreatePlatform(squareSprite);
        var anchor = CreateAnchor(platformBody.transform);
        var payload = CreatePayload(squareSprite);
        var pendulum = CreatePendulum(anchor, platformBody, payload, ropeMaterial);
        ConfigurePreviewLine(pendulum.GetComponent<LineRenderer>(), anchor.position, payload.transform.position);

        EditorSceneManager.SaveScene(scene, ScenePath);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }

    private static void EnsureDirectories()
    {
        Directory.CreateDirectory(CheckRoot);
        Directory.CreateDirectory(MaterialsDirectory);
        Directory.CreateDirectory(SceneDirectory);
        Directory.CreateDirectory(SpritesDirectory);
    }

    private static Sprite BuildOrRebuildSquareSprite()
    {
        var texture = new Texture2D(64, 64, TextureFormat.RGBA32, false);
        var pixels = new Color[64 * 64];
        for (var i = 0; i < pixels.Length; i++)
        {
            pixels[i] = Color.white;
        }

        texture.SetPixels(pixels);
        texture.Apply();
        File.WriteAllBytes(SpritePath, texture.EncodeToPNG());
        Object.DestroyImmediate(texture);

        AssetDatabase.ImportAsset(SpritePath, ImportAssetOptions.ForceUpdate);
        var importer = (TextureImporter)AssetImporter.GetAtPath(SpritePath);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.mipmapEnabled = false;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(SpritePath);
    }

    private static Material BuildOrRebuildRopeMaterial()
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(RopeMaterialPath);
        if (material == null)
        {
            var shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default") ?? Shader.Find("Sprites/Default");
            material = new Material(shader) { name = "KC041_RopeLine" };
            AssetDatabase.CreateAsset(material, RopeMaterialPath);
        }

        return material;
    }

    private static Rigidbody2D CreatePlatform(Sprite sprite)
    {
        var platform = new GameObject("FloatingPlatform");
        platform.transform.position = new Vector3(0f, 3.5f, 0f);
        platform.transform.localScale = new Vector3(5.5f, 0.45f, 1f);

        var renderer = platform.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.color = new Color(0.25f, 0.44f, 0.62f, 1f);
        renderer.sortingOrder = 1;

        var body = platform.AddComponent<Rigidbody2D>();
        body.bodyType = RigidbodyType2D.Static;
        var collider = platform.AddComponent<BoxCollider2D>();
        collider.size = Vector2.one;
        return body;
    }

    private static Transform CreateAnchor(Transform platform)
    {
        var anchor = new GameObject("RopeAnchor");
        anchor.transform.position = platform.position + Vector3.down * 0.35f;
        anchor.AddComponent<Rigidbody2D>().bodyType = RigidbodyType2D.Static;
        return anchor.transform;
    }

    private static GameObject CreatePayload(Sprite sprite)
    {
        var payload = new GameObject("Payload");
        payload.transform.position = new Vector3(0f, -0.5f, 0f);
        payload.transform.localScale = new Vector3(0.6f, 0.6f, 1f);

        var renderer = payload.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.color = new Color(0.96f, 0.62f, 0.2f, 1f);
        renderer.sortingOrder = 3;

        var body = payload.AddComponent<Rigidbody2D>();
        body.gravityScale = 1f;
        body.mass = 1f;
        body.linearDamping = 0.02f;
        body.angularDamping = 0.03f;
        body.interpolation = RigidbodyInterpolation2D.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        var collider = payload.AddComponent<BoxCollider2D>();
        collider.size = Vector2.one;
        return payload;
    }

    private static RopePendulum2D CreatePendulum(Transform anchor, Rigidbody2D platformBody, GameObject payload, Material ropeMaterial)
    {
        var pendulumObject = new GameObject("RopePendulum");
        var line = pendulumObject.AddComponent<LineRenderer>();
        line.material = ropeMaterial;
        line.useWorldSpace = true;
        line.startWidth = 0.07f;
        line.endWidth = 0.07f;
        line.numCapVertices = 4;
        line.startColor = new Color(0.88f, 0.76f, 0.46f, 1f);
        line.endColor = new Color(0.88f, 0.76f, 0.46f, 1f);
        line.sortingOrder = 2;

        var pendulum = pendulumObject.AddComponent<RopePendulum2D>();
        var serialized = new SerializedObject(pendulum);
        serialized.FindProperty("anchor").objectReferenceValue = anchor;
        serialized.FindProperty("anchorBody").objectReferenceValue = anchor.GetComponent<Rigidbody2D>();
        serialized.FindProperty("payloadBody").objectReferenceValue = payload.GetComponent<Rigidbody2D>();
        serialized.FindProperty("payloadCollider").objectReferenceValue = payload.GetComponent<BoxCollider2D>();
        serialized.FindProperty("ropeLine").objectReferenceValue = line;
        serialized.FindProperty("enableHardLengthConstraint").boolValue = true;
        serialized.FindProperty("maxLengthError").floatValue = 0.003f;
        serialized.FindProperty("logLengthConstraintWarnings").boolValue = false;
        serialized.FindProperty("useLocalPhysicsSubsteps").boolValue = true;
        serialized.FindProperty("physicsSubsteps").intValue = 8;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        return pendulum;
    }

    private static void ConfigurePreviewLine(LineRenderer line, Vector3 anchorPosition, Vector3 payloadPosition)
    {
        const int segmentCount = 12;
        line.positionCount = segmentCount + 2;
        for (var i = 0; i < line.positionCount; i++)
        {
            var t = i / (float)(line.positionCount - 1);
            line.SetPosition(i, Vector3.Lerp(anchorPosition, payloadPosition, t));
        }
    }

    private static void CreateCamera()
    {
        var cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        cameraObject.transform.position = new Vector3(0f, 0f, -10f);
        var camera = cameraObject.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 5f;
        camera.backgroundColor = new Color(0.07f, 0.1f, 0.15f, 1f);
        cameraObject.AddComponent<AudioListener>();
    }
}
