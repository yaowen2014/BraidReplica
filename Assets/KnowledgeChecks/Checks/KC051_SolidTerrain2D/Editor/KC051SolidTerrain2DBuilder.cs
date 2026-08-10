using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class KC051SolidTerrain2DBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC051_SolidTerrain2D";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string MaterialDirectory = CheckRoot + "/Materials";
    private const string ScenePath = SceneDirectory + "/KC051_SolidTerrain2D.unity";
    private const string OutlineMaterialPath = MaterialDirectory + "/KC051_SolidTerrain2D_Outline.mat";
    private const string TerrainPrefabPath = "Assets/Common/Prefabs/Environment/SolidTerrain2D.prefab";
    private const string SolidObstaclePrefabPath = "Assets/Common/Prefabs/Environment/SolidObstacle.prefab";
    private const string PlayerPrefabPath = "Assets/Common/Prefabs/Characters/Player.prefab";
    private const string ProjectilePrefabPath = "Assets/Common/Prefabs/Projectiles/CannonProjectile.prefab";

    [MenuItem("Tools/KC051/Build Or Rebuild SolidTerrain2D")]
    public static void BuildOrRebuild()
    {
        EnsureDirectories();
        AssetDatabase.Refresh();

        var terrainPrefab = GetOrCreateTerrainPrefab();
        var outlineMaterial = GetOrCreateOutlineMaterial();
        var previousActiveScene = SceneManager.GetActiveScene();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(scene);

        CreateCamera();
        CreateTerrainSamples(terrainPrefab, outlineMaterial);
        CreatePlayer();
        CreateProjectile();
        CreateLabels();

        EditorSceneManager.SaveScene(scene, ScenePath);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        SceneManager.SetActiveScene(previousActiveScene);
        EditorSceneManager.CloseScene(scene, true);
        Selection.activeObject = terrainPrefab;
        Debug.Log("KC051 SolidTerrain2D prefab and validation scene created.");
    }

    private static void EnsureDirectories()
    {
        Directory.CreateDirectory(CheckRoot);
        Directory.CreateDirectory(SceneDirectory);
        Directory.CreateDirectory(MaterialDirectory);
        var prefabDirectory = Path.GetDirectoryName(TerrainPrefabPath);
        if (!string.IsNullOrEmpty(prefabDirectory))
        {
            Directory.CreateDirectory(prefabDirectory);
        }
    }

    private static GameObject GetOrCreateTerrainPrefab()
    {
        var existing = AssetDatabase.LoadAssetAtPath<GameObject>(TerrainPrefabPath);
        if (existing != null)
        {
            return existing;
        }

        var root = new GameObject("SolidTerrain2D");
        var collider = root.AddComponent<PolygonCollider2D>();
        collider.points = CreateSolidPolygon(new[]
        {
            new Vector2(-2f, 0f),
            new Vector2(2f, 0f)
        }, -1f);

        var referenceObstacle = AssetDatabase.LoadAssetAtPath<GameObject>(SolidObstaclePrefabPath);
        var referenceCollider = referenceObstacle != null ? referenceObstacle.GetComponent<BoxCollider2D>() : null;
        collider.sharedMaterial = referenceCollider != null ? referenceCollider.sharedMaterial : null;
        root.AddComponent<SolidObstacleMarker>();

        var visualRoot = new GameObject("Visual");
        visualRoot.transform.SetParent(root.transform, false);

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, TerrainPrefabPath);
        UnityEngine.Object.DestroyImmediate(root);
        return prefab;
    }

    private static Material GetOrCreateOutlineMaterial()
    {
        var existing = AssetDatabase.LoadAssetAtPath<Material>(OutlineMaterialPath);
        if (existing != null)
        {
            return existing;
        }

        var material = new Material(Shader.Find("Sprites/Default"));
        material.name = "KC051_SolidTerrain2D_Outline";
        AssetDatabase.CreateAsset(material, OutlineMaterialPath);
        return material;
    }

    private static void CreateCamera()
    {
        var cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        cameraObject.transform.position = new Vector3(0f, 0f, -10f);

        var camera = cameraObject.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 10f;
        camera.backgroundColor = new Color(0.055f, 0.08f, 0.13f, 1f);
    }

    private static void CreateTerrainSamples(GameObject terrainPrefab, Material outlineMaterial)
    {
        CreateTerrainSample(
            terrainPrefab,
            outlineMaterial,
            "FoldedSlope",
            new Vector2(-15f, -2.5f),
            new[]
            {
                new Vector2(-3.5f, 0f), new Vector2(-1.8f, 1.3f), new Vector2(0f, 0.35f),
                new Vector2(1.8f, 1.55f), new Vector2(3.5f, 0.75f)
            },
            -3.2f,
            new Color(0.28f, 0.78f, 0.55f));

        CreateTerrainSample(
            terrainPrefab,
            outlineMaterial,
            "ConvexPlatform",
            new Vector2(-5f, -2.5f),
            new[]
            {
                new Vector2(-3.2f, 0f), new Vector2(0f, 1.9f), new Vector2(3.2f, 0f)
            },
            -3.2f,
            new Color(0.95f, 0.63f, 0.24f));

        CreateTerrainSample(
            terrainPrefab,
            outlineMaterial,
            "ConcaveCorner",
            new Vector2(5f, -2.5f),
            new[]
            {
                new Vector2(-3.2f, 1.2f), new Vector2(-1.3f, 1.2f), new Vector2(0f, -0.25f),
                new Vector2(1.3f, 1.2f), new Vector2(3.2f, 1.2f)
            },
            -3.2f,
            new Color(0.44f, 0.62f, 0.98f));

        CreateTerrainSample(
            terrainPrefab,
            outlineMaterial,
            "IrregularTop",
            new Vector2(15f, -2.5f),
            new[]
            {
                new Vector2(-3.5f, 0.25f), new Vector2(-2.2f, 1.2f), new Vector2(-0.8f, 0.7f),
                new Vector2(0.6f, 1.6f), new Vector2(2.1f, 0.95f), new Vector2(3.5f, 1.25f)
            },
            -3.2f,
            new Color(0.78f, 0.39f, 0.86f));
    }

    private static void CreateTerrainSample(
        GameObject terrainPrefab,
        Material outlineMaterial,
        string sampleName,
        Vector2 position,
        Vector2[] topProfile,
        float bottomY,
        Color color)
    {
        var terrain = PrefabUtility.InstantiatePrefab(terrainPrefab) as GameObject;
        terrain.name = sampleName;
        terrain.transform.position = position;
        terrain.GetComponent<PolygonCollider2D>().points = CreateSolidPolygon(topProfile, bottomY);

        var visualRoot = terrain.transform.Find("Visual");
        var outline = new GameObject("Outline");
        outline.transform.SetParent(visualRoot, false);
        var line = outline.AddComponent<LineRenderer>();
        line.sharedMaterial = outlineMaterial;
        line.useWorldSpace = false;
        line.loop = true;
        line.widthMultiplier = 0.12f;
        line.positionCount = topProfile.Length + 2;
        line.startColor = color;
        line.endColor = color;

        var closedOutline = new Vector3[topProfile.Length + 2];
        closedOutline[0] = new Vector3(topProfile[0].x, bottomY, 0f);
        closedOutline[1] = new Vector3(topProfile[topProfile.Length - 1].x, bottomY, 0f);
        for (var index = 0; index < topProfile.Length; index++)
        {
            closedOutline[index + 2] = topProfile[topProfile.Length - 1 - index];
        }

        line.SetPositions(closedOutline);
    }

    private static Vector2[] CreateSolidPolygon(Vector2[] topProfile, float bottomY)
    {
        var points = new Vector2[topProfile.Length + 2];
        points[0] = new Vector2(topProfile[0].x, bottomY);
        points[1] = new Vector2(topProfile[topProfile.Length - 1].x, bottomY);

        for (var index = 0; index < topProfile.Length; index++)
        {
            points[index + 2] = topProfile[topProfile.Length - 1 - index];
        }

        return points;
    }

    private static void CreatePlayer()
    {
        var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        if (playerPrefab == null)
        {
            throw new FileNotFoundException($"Missing Player prefab: {PlayerPrefabPath}");
        }

        var player = PrefabUtility.InstantiatePrefab(playerPrefab) as GameObject;
        player.name = "Player - Folded Slope Start";
        player.transform.position = new Vector3(-18.3f, -1.3f, 0f);
    }

    private static void CreateProjectile()
    {
        var projectilePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ProjectilePrefabPath);
        if (projectilePrefab == null)
        {
            throw new FileNotFoundException($"Missing CannonProjectile prefab: {ProjectilePrefabPath}");
        }

        var projectile = PrefabUtility.InstantiatePrefab(projectilePrefab) as GameObject;
        projectile.name = "Projectile - SolidTerrain2D Target";
        projectile.transform.position = new Vector3(10f, -0.5f, 0f);
        projectile.GetComponent<CannonProjectile>().Initialize(null, Vector2.right, 6f);
    }

    private static void CreateLabels()
    {
        CreateLabel("Title", "KC051 — SolidTerrain2D PolygonCollider2D Validation", new Vector2(0f, 8.4f), 0.09f, Color.white);
        CreateLabel("FoldedSlopeLabel", "1. Folded slope", new Vector2(-15f, 2.5f), 0.07f, new Color(0.6f, 1f, 0.75f));
        CreateLabel("ConvexPlatformLabel", "2. Convex platform", new Vector2(-5f, 2.5f), 0.07f, new Color(1f, 0.78f, 0.5f));
        CreateLabel("ConcaveCornerLabel", "3. Concave corner", new Vector2(5f, 2.5f), 0.07f, new Color(0.65f, 0.8f, 1f));
        CreateLabel("IrregularTopLabel", "4. Irregular top + projectile", new Vector2(15f, 2.5f), 0.07f, new Color(0.95f, 0.65f, 1f));
        CreateLabel("Instruction", "Move with A/D or arrows. Observe stable grounding, corner blocking, and projectile deactivation.", new Vector2(0f, -8.5f), 0.055f, new Color(0.78f, 0.85f, 0.95f));
    }

    private static void CreateLabel(string objectName, string text, Vector2 position, float characterSize, Color color)
    {
        var label = new GameObject(objectName);
        label.transform.position = position;
        var mesh = label.AddComponent<TextMesh>();
        mesh.text = text;
        mesh.characterSize = characterSize;
        mesh.fontSize = 48;
        mesh.anchor = TextAnchor.MiddleCenter;
        mesh.alignment = TextAlignment.Center;
        mesh.color = color;
    }
}
