using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class KC056EnemyPatrolSlopeTurnBackBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC056_EnemyPatrolSlopeTurnBack";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string ScenePath = SceneDirectory + "/KC056_EnemyPatrolSlopeTurnBack.unity";
    private const string EnemyPrefabPath = "Assets/Common/Prefabs/Characters/PatrolEnemy.prefab";
    private const string WhiteSpritePath = "Assets/KnowledgeChecks/Checks/KC050_PlayerSlopeTraversal/Sprites/KC050_White.png";

    [MenuItem("Tools/KC056/Build Or Rebuild Enemy Patrol Slope TurnBack Validation")]
    public static void BuildOrRebuild()
    {
        Directory.CreateDirectory(CheckRoot);
        Directory.CreateDirectory(SceneDirectory);

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC056_EnemyPatrolSlopeTurnBack";

        var whiteSprite = AssetDatabase.LoadAssetAtPath<Sprite>(WhiteSpritePath);
        CreateCamera();

        var slopeRight = CreateRightSlopeCase(whiteSprite);
        var slopeLeft = CreateLeftSlopeCase(whiteSprite);
        var flatWall = CreateFlatWallCase(whiteSprite);
        var edgeTurnBack = CreateEdgeTurnBackCase(whiteSprite);
        var walkOff = CreateWalkOffCase(whiteSprite);
        CreateLabel("SlopeRightLabel", "上坡 → 墙体 → 左下坡", new Vector2(-6f, 1.5f));
        CreateLabel("SlopeLeftLabel", "上坡 → 墙体 → 右下坡（镜像）", new Vector2(6f, 1.5f));
        CreateLabel("FlatWallLabel", "平地墙体折返", new Vector2(-6f, -4.15f));
        CreateLabel("EdgeLabel", "真实悬崖折返 / WalkOff", new Vector2(6f, -4.15f));

        var diagnosticsObject = new GameObject("EnemyPatrolSlopeTurnBackDiagnostics");
        var diagnostics = diagnosticsObject.AddComponent<KC056EnemyPatrolSlopeTurnBackDiagnostics>();
        var serializedDiagnostics = new SerializedObject(diagnostics);
        var turnBackEnemies = serializedDiagnostics.FindProperty("turnBackEnemies");
        turnBackEnemies.arraySize = 4;
        turnBackEnemies.GetArrayElementAtIndex(0).objectReferenceValue = slopeRight;
        turnBackEnemies.GetArrayElementAtIndex(1).objectReferenceValue = slopeLeft;
        turnBackEnemies.GetArrayElementAtIndex(2).objectReferenceValue = flatWall;
        turnBackEnemies.GetArrayElementAtIndex(3).objectReferenceValue = edgeTurnBack;
        serializedDiagnostics.FindProperty("walkOffEnemy").objectReferenceValue = walkOff;
        serializedDiagnostics.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.SaveScene(scene, ScenePath);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Selection.activeGameObject = diagnosticsObject;
    }

    private static EnemyPatrol CreateRightSlopeCase(Sprite sprite)
    {
        CreateSlopeSurface("SlopeRight", new Vector2(-6f, -1.8f), 6f, 25f, new Color(0.31f, 0.72f, 0.48f));
        CreateSolid("SlopeRightLedge", new Vector2(-2.5f, -0.65f), new Vector2(1f, 0.5f), 0f, sprite, new Color(0.31f, 0.72f, 0.48f));
        CreateSolid("SlopeRightWall", new Vector2(-1.8f, 0.55f), new Vector2(0.45f, 2.3f), 0f, sprite, new Color(0.78f, 0.3f, 0.3f));
        return CreatePatrol("Enemy_SlopeRight", new Vector2(-8.1f, -2.48f), EnemyPatrol.HorizontalDirection.Right, EnemyPatrol.PlatformEdgeBehavior.TurnBack);
    }

    private static EnemyPatrol CreateLeftSlopeCase(Sprite sprite)
    {
        CreateSlopeSurface("SlopeLeft", new Vector2(6f, -1.8f), 6f, -25f, new Color(0.31f, 0.72f, 0.48f));
        CreateSolid("SlopeLeftLedge", new Vector2(2.5f, -0.65f), new Vector2(1f, 0.5f), 0f, sprite, new Color(0.31f, 0.72f, 0.48f));
        CreateSolid("SlopeLeftWall", new Vector2(1.8f, 0.55f), new Vector2(0.45f, 2.3f), 0f, sprite, new Color(0.78f, 0.3f, 0.3f));
        return CreatePatrol("Enemy_SlopeLeft", new Vector2(8.1f, -2.48f), EnemyPatrol.HorizontalDirection.Left, EnemyPatrol.PlatformEdgeBehavior.TurnBack);
    }

    private static EnemyPatrol CreateFlatWallCase(Sprite sprite)
    {
        CreateSolid("FlatWallGround", new Vector2(-6f, -5.1f), new Vector2(5f, 0.5f), 0f, sprite, new Color(0.38f, 0.52f, 0.75f));
        CreateSolid("FlatWall", new Vector2(-3.7f, -4.1f), new Vector2(0.45f, 2.3f), 0f, sprite, new Color(0.78f, 0.3f, 0.3f));
        return CreatePatrol("Enemy_FlatWall", new Vector2(-7.8f, -4.5f), EnemyPatrol.HorizontalDirection.Right, EnemyPatrol.PlatformEdgeBehavior.TurnBack);
    }

    private static EnemyPatrol CreateEdgeTurnBackCase(Sprite sprite)
    {
        CreateSolid("EdgeTurnBackGround", new Vector2(4.8f, -5.1f), new Vector2(2.6f, 0.5f), 0f, sprite, new Color(0.38f, 0.52f, 0.75f));
        return CreatePatrol("Enemy_EdgeTurnBack", new Vector2(5.6f, -4.5f), EnemyPatrol.HorizontalDirection.Right, EnemyPatrol.PlatformEdgeBehavior.TurnBack);
    }

    private static EnemyPatrol CreateWalkOffCase(Sprite sprite)
    {
        CreateSolid("WalkOffGround", new Vector2(10.3f, -5.1f), new Vector2(2f, 0.5f), 0f, sprite, new Color(0.72f, 0.54f, 0.3f));
        return CreatePatrol("Enemy_WalkOff", new Vector2(10.8f, -4.5f), EnemyPatrol.HorizontalDirection.Right, EnemyPatrol.PlatformEdgeBehavior.WalkOff);
    }

    private static EnemyPatrol CreatePatrol(
        string name,
        Vector2 position,
        EnemyPatrol.HorizontalDirection direction,
        EnemyPatrol.PlatformEdgeBehavior edgeBehavior)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(EnemyPrefabPath);
        if (prefab == null)
        {
            throw new FileNotFoundException($"Missing prefab: {EnemyPrefabPath}");
        }

        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        instance.name = name;
        instance.transform.position = position;
        var patrol = instance.GetComponent<EnemyPatrol>();
        if (patrol == null)
        {
            throw new MissingComponentException($"{EnemyPrefabPath} does not contain {nameof(EnemyPatrol)}.");
        }

        var serializedPatrol = new SerializedObject(patrol);
        serializedPatrol.FindProperty("moveSpeed").floatValue = 1.5f;
        serializedPatrol.FindProperty("platformEdgeBehavior").enumValueIndex = (int)edgeBehavior;
        serializedPatrol.FindProperty("facingDirection").enumValueIndex = (int)direction;
        serializedPatrol.ApplyModifiedPropertiesWithoutUndo();
        patrol.SetFacingDirection(direction == EnemyPatrol.HorizontalDirection.Right ? Vector2.right : Vector2.left);
        return patrol;
    }

    private static void CreateSolid(string name, Vector2 position, Vector2 size, float rotation, Sprite sprite, Color color)
    {
        var solid = new GameObject(name);
        solid.transform.position = position;
        solid.transform.rotation = Quaternion.Euler(0f, 0f, rotation);
        var collider = solid.AddComponent<BoxCollider2D>();
        collider.size = size;

        if (sprite == null)
        {
            return;
        }

        var renderer = solid.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.color = color;
        renderer.drawMode = SpriteDrawMode.Sliced;
        renderer.size = size;
    }

    private static void CreateSlopeSurface(string name, Vector2 position, float width, float angle, Color color)
    {
        var slope = new GameObject(name);
        slope.transform.position = position;
        var halfWidth = width * 0.5f;
        var halfRise = Mathf.Tan(angle * Mathf.Deg2Rad) * halfWidth;
        var edge = slope.AddComponent<EdgeCollider2D>();
        edge.points = new[]
        {
            new Vector2(-halfWidth, -halfRise),
            new Vector2(halfWidth, halfRise)
        };

        var line = slope.AddComponent<LineRenderer>();
        line.useWorldSpace = false;
        line.positionCount = 2;
        line.SetPosition(0, edge.points[0]);
        line.SetPosition(1, edge.points[1]);
        line.startWidth = 0.08f;
        line.endWidth = 0.08f;
        line.material = new Material(Shader.Find("Sprites/Default"));
        line.startColor = color;
        line.endColor = color;
    }

    private static void CreateCamera()
    {
        var cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        cameraObject.transform.position = new Vector3(0f, -1.7f, -10f);
        var camera = cameraObject.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 6.6f;
        camera.backgroundColor = new Color(0.06f, 0.09f, 0.15f, 1f);
    }

    private static void CreateLabel(string name, string text, Vector2 position)
    {
        var label = new GameObject(name);
        label.transform.position = position;
        var mesh = label.AddComponent<TextMesh>();
        mesh.text = text;
        mesh.characterSize = 0.08f;
        mesh.fontSize = 32;
        mesh.anchor = TextAnchor.MiddleCenter;
        mesh.alignment = TextAlignment.Center;
        mesh.color = Color.white;
    }
}
