using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class KC039PlayerPlatformEdgeJumpCollisionValidationBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC039_PlayerPlatformEdgeJumpCollisionValidation";
    private const string EditorDirectory = CheckRoot + "/Editor";
    private const string MaterialsDirectory = CheckRoot + "/Materials";
    private const string PrefabsDirectory = CheckRoot + "/Prefabs";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string ScriptsDirectory = CheckRoot + "/Scripts";
    private const string SpritesDirectory = CheckRoot + "/Sprites";
    private const string ScenePath = SceneDirectory + "/KC039_PlayerPlatformEdgeJumpCollisionValidation.unity";
    private const string PlayerPrefabPath = PrefabsDirectory + "/KC039_TestPlayer.prefab";
    private const string ObstaclePrefabPath = PrefabsDirectory + "/KC039_TestObstacle.prefab";
    private const string PlayerMaterialPath = MaterialsDirectory + "/KC039_TestPlayer.physicsMaterial2D";
    private const string ObstacleMaterialPath = MaterialsDirectory + "/KC039_TestObstacle.physicsMaterial2D";
    private const string SquareSpriteTexturePath = SpritesDirectory + "/KC039_WhiteSquare.png";
    private const string CircleSpriteTexturePath = SpritesDirectory + "/KC039_WhiteCircle.png";
    private const string CommonPlayerPrefabPath = "Assets/Common/Prefabs/Characters/Player.prefab";
    private const string CommonObstaclePrefabPath = "Assets/Common/Prefabs/Environment/SolidObstacle.prefab";

    [MenuItem("Tools/KC039/Build Or Rebuild Platform Edge Jump Collision Validation")]
    public static void BuildOrRebuild()
    {
        EnsureDirectories();
        AssetDatabase.Refresh();

        var playerMaterial = BuildOrRebuildPhysicsMaterial(PlayerMaterialPath, "KC039_TestPlayer", 0f, 0f);
        var obstacleMaterial = BuildOrRebuildPhysicsMaterial(ObstacleMaterialPath, "KC039_TestObstacle", 0.4f, 0f);
        var squareSprite = BuildOrRebuildSolidSprite(SquareSpriteTexturePath, 64, 64, false);
        var circleSprite = BuildOrRebuildSolidSprite(CircleSpriteTexturePath, 64, 64, true);
        var playerPrefab = BuildOrRebuildPlayerPrefab(playerMaterial, squareSprite, circleSprite);
        var obstaclePrefab = BuildOrRebuildObstaclePrefab(obstacleMaterial, squareSprite, circleSprite);

        BuildOrRebuildScene(playerPrefab, obstaclePrefab);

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

    private static GameObject BuildOrRebuildPlayerPrefab(
        PhysicsMaterial2D playerMaterial,
        Sprite squareSprite,
        Sprite circleSprite)
    {
        var sourcePrefab = LoadPrefab(CommonPlayerPrefabPath);
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(sourcePrefab);
        instance.name = "KC039_TestPlayer";

        RemoveChildIfPresent(instance.transform, "HandSocket");

        DestroyImmediateIfPresent(instance.GetComponent<Animator>());
        DestroyImmediateIfPresent(instance.GetComponent<PlayerAnimationValidationDriver>());
        DestroyImmediateIfPresent(instance.GetComponent<PlayerHeldKeyVisual>());
        DestroyImmediateIfPresent(instance.GetComponent<PlayerKeyState>());
        DestroyImmediateIfPresent(instance.GetComponent<AudioSource>());
        DestroyImmediateIfPresent(instance.GetComponent<SpriteRenderer>());

        var playerController = instance.GetComponent<PlayerController>();
        if (playerController == null)
        {
            throw new FileNotFoundException("PlayerController missing on common player prefab.");
        }

        var climbBoundsCollider = FindChildComponent<BoxCollider2D>(instance.transform, "ClimbBounds");
        if (climbBoundsCollider == null)
        {
            throw new FileNotFoundException("ClimbBounds collider missing on common player prefab.");
        }

        var capsuleCollider = instance.GetComponent<CapsuleCollider2D>();
        if (capsuleCollider == null)
        {
            throw new FileNotFoundException("CapsuleCollider2D missing on common player prefab.");
        }

        capsuleCollider.sharedMaterial = playerMaterial;

        var boxCollider = instance.GetComponent<BoxCollider2D>();
        if (boxCollider == null)
        {
            boxCollider = instance.AddComponent<BoxCollider2D>();
        }

        boxCollider.offset = capsuleCollider.offset;
        boxCollider.size = capsuleCollider.size;
        boxCollider.edgeRadius = 0f;
        boxCollider.sharedMaterial = playerMaterial;
        boxCollider.enabled = false;

        var configurator = instance.GetComponent<KC039TestPlayerConfigurator>();
        if (configurator == null)
        {
            configurator = instance.AddComponent<KC039TestPlayerConfigurator>();
        }

        var configuratorSerializedObject = new SerializedObject(configurator);
        configuratorSerializedObject.FindProperty("capsuleCollider").objectReferenceValue = capsuleCollider;
        configuratorSerializedObject.FindProperty("boxCollider").objectReferenceValue = boxCollider;
        configuratorSerializedObject.FindProperty("climbBoundsCollider").objectReferenceValue = climbBoundsCollider;
        configuratorSerializedObject.FindProperty("colliderMaterial").objectReferenceValue = playerMaterial;
        configuratorSerializedObject.FindProperty("friction").floatValue = 0f;
        configuratorSerializedObject.FindProperty("bounciness").floatValue = 0f;
        configuratorSerializedObject.FindProperty("squareSprite").objectReferenceValue = squareSprite;
        configuratorSerializedObject.FindProperty("circleSprite").objectReferenceValue = circleSprite;
        configuratorSerializedObject.FindProperty("visualColor").colorValue = new Color(0.22f, 0.85f, 0.95f, 1f);
        configuratorSerializedObject.FindProperty("sortingOrder").intValue = 3;
        configuratorSerializedObject.ApplyModifiedPropertiesWithoutUndo();

        var controllerSerializedObject = new SerializedObject(playerController);
        controllerSerializedObject.FindProperty("jumpClips").arraySize = 0;
        controllerSerializedObject.FindProperty("stompBounceMidClip").objectReferenceValue = null;
        controllerSerializedObject.FindProperty("stompBounceHighClip").objectReferenceValue = null;
        controllerSerializedObject.FindProperty("deathClips").arraySize = 0;
        controllerSerializedObject.FindProperty("enemyKillClip").objectReferenceValue = null;
        controllerSerializedObject.FindProperty("audioSource").objectReferenceValue = null;
        controllerSerializedObject.ApplyModifiedPropertiesWithoutUndo();

        configurator.ApplyConfiguration();

        var prefab = PrefabUtility.SaveAsPrefabAsset(instance, PlayerPrefabPath);
        Object.DestroyImmediate(instance);
        return prefab;
    }

    private static GameObject BuildOrRebuildObstaclePrefab(
        PhysicsMaterial2D obstacleMaterial,
        Sprite squareSprite,
        Sprite circleSprite)
    {
        var sourcePrefab = LoadPrefab(CommonObstaclePrefabPath);
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(sourcePrefab);
        instance.name = "KC039_TestObstacle";

        DestroyImmediateIfPresent(instance.GetComponent<SpriteRenderer>());

        var boxCollider = instance.GetComponent<BoxCollider2D>();
        if (boxCollider == null)
        {
            throw new FileNotFoundException("BoxCollider2D missing on common obstacle prefab.");
        }

        boxCollider.sharedMaterial = obstacleMaterial;
        boxCollider.edgeRadius = 0f;

        var configurator = instance.GetComponent<KC039TestObstacleConfigurator>();
        if (configurator == null)
        {
            configurator = instance.AddComponent<KC039TestObstacleConfigurator>();
        }

        var configuratorSerializedObject = new SerializedObject(configurator);
        configuratorSerializedObject.FindProperty("boxCollider").objectReferenceValue = boxCollider;
        configuratorSerializedObject.FindProperty("colliderMaterial").objectReferenceValue = obstacleMaterial;
        configuratorSerializedObject.FindProperty("friction").floatValue = 0.4f;
        configuratorSerializedObject.FindProperty("bounciness").floatValue = 0f;
        configuratorSerializedObject.FindProperty("roundedEdgeRadius").floatValue = 0.12f;
        configuratorSerializedObject.FindProperty("squareSprite").objectReferenceValue = squareSprite;
        configuratorSerializedObject.FindProperty("circleSprite").objectReferenceValue = circleSprite;
        configuratorSerializedObject.FindProperty("visualColor").colorValue = new Color(0.88f, 0.68f, 0.22f, 1f);
        configuratorSerializedObject.FindProperty("sortingOrder").intValue = 1;
        configuratorSerializedObject.ApplyModifiedPropertiesWithoutUndo();

        configurator.ApplyConfiguration();

        var prefab = PrefabUtility.SaveAsPrefabAsset(instance, ObstaclePrefabPath);
        Object.DestroyImmediate(instance);
        return prefab;
    }

    private static void BuildOrRebuildScene(GameObject playerPrefab, GameObject obstaclePrefab)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC039_PlayerPlatformEdgeJumpCollisionValidation";

        CreateMainCamera();

        var obstacle = (GameObject)PrefabUtility.InstantiatePrefab(obstaclePrefab);
        obstacle.name = "TestObstacle";
        obstacle.transform.position = new Vector3(0f, -1.5f, 0f);
        obstacle.transform.localScale = new Vector3(6f, 1f, 1f);

        var player = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab);
        player.name = "TestPlayer";
        player.transform.position = new Vector3(2.15f, -0.48f, 0f);

        EditorSceneManager.SaveScene(scene, ScenePath);
    }

    private static void CreateMainCamera()
    {
        var cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        cameraObject.transform.position = new Vector3(0f, -0.4f, -10f);

        var camera = cameraObject.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 4f;
        camera.backgroundColor = new Color(0.12f, 0.12f, 0.16f, 1f);

        cameraObject.AddComponent<AudioListener>();
    }

    private static T FindChildComponent<T>(Transform root, string childName) where T : Component
    {
        var child = root.Find(childName);
        return child != null ? child.GetComponent<T>() : null;
    }

    private static void RemoveChildIfPresent(Transform root, string childName)
    {
        var child = root.Find(childName);
        if (child != null)
        {
            Object.DestroyImmediate(child.gameObject);
        }
    }

    private static void DestroyImmediateIfPresent(Object target)
    {
        if (target != null)
        {
            Object.DestroyImmediate(target);
        }
    }

    private static GameObject LoadPrefab(string path)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null)
        {
            throw new FileNotFoundException($"Missing prefab at path: {path}");
        }

        return prefab;
    }
}
