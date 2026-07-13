using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class KC042Physics2DLeverTorqueLabBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC042_Physics2D_LeverTorqueLab";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string SpritesDirectory = CheckRoot + "/Sprites";
    private const string ScenePath = SceneDirectory + "/KC042_Physics2D_LeverTorqueLab.unity";
    private const string SquareSpritePath = SpritesDirectory + "/KC042_WhiteSquare.png";
    private const string CircleSpritePath = SpritesDirectory + "/KC042_WhiteCircle.png";
    private const float LeverLength = 7.4f;

    [MenuItem("Tools/KC042/Build Or Rebuild Physics2D Lever Torque Lab")]
    public static void BuildOrRebuild()
    {
        EnsureDirectories();
        var squareSprite = BuildOrRebuildSprite(SquareSpritePath, false);
        var circleSprite = BuildOrRebuildSprite(CircleSpritePath, true);

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC042_Physics2D_LeverTorqueLab";

        var camera = CreateCamera();
        CreateBackdrop(squareSprite);
        var pivotBody = CreateFulcrum(squareSprite, circleSprite);
        var lever = CreateLever(squareSprite, pivotBody);
        var forcePoint = CreateForcePoint(lever.transform, squareSprite);
        var forceIndicator = CreateForceArrow(forcePoint.position, squareSprite);
        var forceLabel = CreateLabels(camera, forcePoint.position);
        ConfigureController(lever, pivotBody.transform, forcePoint, camera);
        ConfigureForceIndicator(lever, forcePoint, forceIndicator, forceLabel);

        EditorSceneManager.SaveScene(scene, ScenePath);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }

    private static void EnsureDirectories()
    {
        Directory.CreateDirectory(CheckRoot);
        Directory.CreateDirectory(SceneDirectory);
        Directory.CreateDirectory(SpritesDirectory);
    }

    private static Sprite BuildOrRebuildSprite(string path, bool circle)
    {
        const int size = 64;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        var pixels = new Color[size * size];
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var isInside = !circle || Vector2.Distance(new Vector2(x, y), new Vector2(31.5f, 31.5f)) <= 31.5f;
                pixels[y * size + x] = isInside ? Color.white : Color.clear;
            }
        }

        texture.SetPixels(pixels);
        texture.Apply();
        File.WriteAllBytes(path, texture.EncodeToPNG());
        Object.DestroyImmediate(texture);

        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.mipmapEnabled = false;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    private static Camera CreateCamera()
    {
        var cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        cameraObject.transform.position = new Vector3(0f, 0f, -10f);
        var camera = cameraObject.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 5f;
        camera.backgroundColor = new Color(0.08f, 0.12f, 0.18f, 1f);
        cameraObject.AddComponent<AudioListener>();
        return camera;
    }

    private static void CreateBackdrop(Sprite squareSprite)
    {
        CreateSpriteObject("Ground", squareSprite, new Vector3(0f, -3.25f, 0f), new Vector3(16f, 0.35f, 1f), new Color(0.18f, 0.24f, 0.3f, 1f), 0);
        CreateSpriteObject("Header", squareSprite, new Vector3(0f, 4.25f, 0f), new Vector3(16f, 0.8f, 1f), new Color(0.12f, 0.2f, 0.3f, 1f), 0);
    }

    private static Rigidbody2D CreateFulcrum(Sprite squareSprite, Sprite circleSprite)
    {
        var baseObject = CreateSpriteObject("Fulcrum_Base", squareSprite, new Vector3(0f, -0.92f, 0f), new Vector3(1.35f, 1.85f, 1f), new Color(0.33f, 0.4f, 0.46f, 1f), 2);
        baseObject.transform.rotation = Quaternion.Euler(0f, 0f, 45f);

        var pivot = CreateSpriteObject("Fulcrum", circleSprite, Vector3.zero, new Vector3(0.62f, 0.62f, 1f), new Color(0.95f, 0.72f, 0.24f, 1f), 5);
        var body = pivot.AddComponent<Rigidbody2D>();
        body.bodyType = RigidbodyType2D.Static;
        pivot.AddComponent<CircleCollider2D>().radius = 0.5f;
        return body;
    }

    private static GameObject CreateLever(Sprite squareSprite, Rigidbody2D pivotBody)
    {
        var lever = CreateSpriteObject("Rigid_Wooden_Lever", squareSprite, Vector3.zero, new Vector3(LeverLength, 0.42f, 1f), new Color(0.56f, 0.29f, 0.1f, 1f), 4);
        var body = lever.AddComponent<Rigidbody2D>();
        body.mass = 2.5f;
        body.gravityScale = 1f;
        body.angularDamping = 2.2f;
        body.linearDamping = 0.1f;
        body.interpolation = RigidbodyInterpolation2D.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        lever.AddComponent<BoxCollider2D>().size = Vector2.one;

        var hinge = lever.AddComponent<HingeJoint2D>();
        hinge.connectedBody = pivotBody;
        hinge.autoConfigureConnectedAnchor = false;
        hinge.anchor = Vector2.zero;
        hinge.connectedAnchor = Vector2.zero;
        hinge.enableCollision = false;
        hinge.useLimits = true;
        hinge.limits = new JointAngleLimits2D { min = -38f, max = 38f };
        return lever;
    }

    private static Transform CreateForcePoint(Transform lever, Sprite squareSprite)
    {
        var point = CreateSpriteObject("Right_Force_Point", squareSprite, lever.position + Vector3.right * (LeverLength * 0.5f), new Vector3(0.32f, 0.72f, 1f), new Color(0.94f, 0.35f, 0.22f, 1f), 6);
        point.transform.SetParent(lever, true);
        return point.transform;
    }

    private static Transform CreateForceArrow(Vector3 position, Sprite squareSprite)
    {
        var root = new GameObject("Force_Indicator").transform;
        root.position = position;
        var shaft = CreateSpriteObject("Force_Arrow_Shaft", squareSprite, position + Vector3.up * 1.1f, new Vector3(0.1f, 1.35f, 1f), new Color(1f, 0.42f, 0.25f, 1f), 6);
        var head = CreateSpriteObject("Force_Arrow_Head", squareSprite, position + Vector3.up * 0.48f, new Vector3(0.34f, 0.34f, 1f), new Color(1f, 0.42f, 0.25f, 1f), 6);
        head.transform.rotation = Quaternion.Euler(0f, 0f, 45f);
        shaft.transform.SetParent(root, true);
        head.transform.SetParent(root, true);
        return root;
    }

    private static TextMesh CreateLabels(Camera camera, Vector3 forcePoint)
    {
        CreateText("Title", new Vector3(0f, 4.18f, 0f), "LEVER TORQUE LAB", 0.075f, new Color(0.95f, 0.95f, 1f, 1f), TextAnchor.MiddleCenter);
        CreateText("Instructions", new Vector3(0f, 3.55f, 0f), "Hold SPACE or hold left mouse on the red right end.  Press R to reset.", 0.035f, new Color(0.8f, 0.88f, 0.96f, 1f), TextAnchor.MiddleCenter);
        var forceLabel = CreateText("RightForceLabel", forcePoint + new Vector3(0f, 1.9f, 0f), "DOWNWARD FORCE", 0.038f, new Color(1f, 0.58f, 0.4f, 1f), TextAnchor.MiddleCenter);
        CreateText("LeftLiftLabel", new Vector3(-3.35f, 1.1f, 0f), "LEFT END\nRAISES", 0.04f, new Color(0.55f, 0.9f, 0.6f, 1f), TextAnchor.MiddleCenter);
        CreateText("FulcrumLabel", new Vector3(0f, -1.85f, 0f), "FIXED FULCRUM", 0.038f, new Color(0.9f, 0.8f, 0.48f, 1f), TextAnchor.MiddleCenter);
        var status = CreateText("Status", new Vector3(0f, -2.7f, 0f), "Ready: apply force to the highlighted right end", 0.04f, Color.white, TextAnchor.MiddleCenter);
        status.name = "Status";
        return forceLabel;
    }

    private static void ConfigureController(GameObject lever, Transform pivot, Transform forcePoint, Camera camera)
    {
        var controller = lever.AddComponent<LeverTorque2D>();
        var serialized = new SerializedObject(controller);
        serialized.FindProperty("leverBody").objectReferenceValue = lever.GetComponent<Rigidbody2D>();
        serialized.FindProperty("pivot").objectReferenceValue = pivot;
        serialized.FindProperty("rightForcePoint").objectReferenceValue = forcePoint;
        serialized.FindProperty("sceneCamera").objectReferenceValue = camera;
        serialized.FindProperty("statusLabel").objectReferenceValue = GameObject.Find("Status").GetComponent<TextMesh>();
        serialized.FindProperty("downwardForce").floatValue = 22f;
        serialized.FindProperty("pointerRadius").floatValue = 0.85f;
        serialized.FindProperty("raisedHeightThreshold").floatValue = 0.28f;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void ConfigureForceIndicator(GameObject lever, Transform forcePoint, Transform indicatorRoot, TextMesh forceLabel)
    {
        var indicator = lever.AddComponent<ForceIndicator2D>();
        var serialized = new SerializedObject(indicator);
        serialized.FindProperty("forcePoint").objectReferenceValue = forcePoint;
        serialized.FindProperty("indicatorRoot").objectReferenceValue = indicatorRoot;
        serialized.FindProperty("forceLabel").objectReferenceValue = forceLabel;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private static GameObject CreateSpriteObject(string name, Sprite sprite, Vector3 position, Vector3 scale, Color color, int order)
    {
        var gameObject = new GameObject(name);
        gameObject.transform.position = position;
        gameObject.transform.localScale = scale;
        var renderer = gameObject.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.color = color;
        renderer.sortingOrder = order;
        return gameObject;
    }

    private static TextMesh CreateText(string name, Vector3 position, string text, float characterSize, Color color, TextAnchor anchor)
    {
        var gameObject = new GameObject(name);
        gameObject.transform.position = position;
        var textMesh = gameObject.AddComponent<TextMesh>();
        textMesh.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        textMesh.text = text;
        textMesh.characterSize = characterSize;
        textMesh.fontSize = 64;
        textMesh.anchor = anchor;
        textMesh.alignment = TextAlignment.Center;
        textMesh.color = color;
        textMesh.GetComponent<MeshRenderer>().sortingOrder = 10;
        return textMesh;
    }
}
