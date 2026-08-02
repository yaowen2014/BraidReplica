using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class KC018SolidMovingPlatformLeverBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC018_SolidMovingPlatformLever";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string ScenePath = SceneDirectory + "/KC018_SolidMovingPlatformLever.unity";
    private const string CommonDevicePrefabDirectory = "Assets/Common/Prefabs/Devices";
    private const string CommonEnvironmentPrefabDirectory = "Assets/Common/Prefabs/Environment";
    private const string PlatformPrefabPath = CommonEnvironmentPrefabDirectory + "/SolidMovingPlatform.prefab";
    private const string VerticalPlatformPrefabPath = CommonEnvironmentPrefabDirectory + "/SolidMovingPlatform_Vertical.prefab";
    private const string LeverPrefabPath = CommonDevicePrefabDirectory + "/LeverSwitch.prefab";
    private const string OneShotLeverPrefabPath = CommonDevicePrefabDirectory + "/LeverSwitch_OneShot.prefab";
    private const string SolidObstaclePrefabPath = "Assets/Common/Prefabs/Environment/SolidObstacle.prefab";
    private const string PlayerPrefabPath = "Assets/Common/Prefabs/Characters/Player.prefab";
    private const string EnemyPrefabPath = "Assets/Common/Prefabs/Characters/PatrolEnemy.prefab";
    private const string TimeRewindManagerPrefabPath = "Assets/Common/Prefabs/Systems/TimeRewindManager.prefab";
    private const string VerticalMetalDirectory = "Assets/Images/Environment/SolidMovingPlatform";
    private const string VerticalMetalMaskPath = VerticalMetalDirectory + "/VerticalPlatformMetalMask.png";
    private const string VerticalMetalNoisePath = VerticalMetalDirectory + "/VerticalPlatformWearNoise.png";
    private const string VerticalMetalMaterialDirectory = "Assets/Common/Materials/Sprites";
    private const string VerticalMetalMaterialPath = VerticalMetalMaterialDirectory + "/VerticalPlatformAgedMetal.mat";
    private const string VerticalMetalShaderName = "Custom/2D/VerticalPlatformAgedMetal";
    private const string TwoDMeshMaterialPath = "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Mesh2D-Lit-Default.mat";

    [MenuItem("Tools/KC018/Build Or Rebuild Solid Moving Platform Lever Assets")]
    public static void BuildOrRebuild()
    {
        EnsureDirectories();
        EnsureVerticalMetalAssets();
        var platformPrefab = LoadPrefab(PlatformPrefabPath);
        var verticalPlatformPrefab = BuildOrRebuildVerticalPlatformPrefab(platformPrefab);
        var leverPrefab = LoadPrefab(LeverPrefabPath);
        var oneShotLeverPrefab = LoadPrefab(OneShotLeverPrefabPath);
        BuildOrRebuildValidationScene(platformPrefab, verticalPlatformPrefab, leverPrefab, oneShotLeverPrefab);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }

    private static void EnsureDirectories()
    {
        Directory.CreateDirectory(SceneDirectory);
        Directory.CreateDirectory(CommonDevicePrefabDirectory);
        Directory.CreateDirectory(CommonEnvironmentPrefabDirectory);
        Directory.CreateDirectory(VerticalMetalDirectory);
        Directory.CreateDirectory(VerticalMetalMaterialDirectory);
    }

    private static void BuildOrRebuildValidationScene(
        GameObject platformPrefab,
        GameObject verticalPlatformPrefab,
        GameObject leverPrefab,
        GameObject oneShotLeverPrefab)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC018_SolidMovingPlatformLever";

        CreateMainCamera(-18f, 20f);
        PrefabUtility.InstantiatePrefab(LoadPrefab(TimeRewindManagerPrefabPath));

        var player = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(PlayerPrefabPath));
        player.name = "Player";
        player.transform.position = new Vector3(-13.6f, -2.08f, 0f);
        ConfigureCameraTarget(player);

        CreateGround("Ground_Main", new Vector3(0f, -3f, 0f), new Vector3(36f, 1f, 1f));
        CreateGround("Horizontal_Stop_Left", new Vector3(-11.41f, -0.01f, 0f), new Vector3(1f, 2.2f, 1f));
        CreateGround("Horizontal_Stop_Right", new Vector3(-2.92f, -0.13f, 0f), new Vector3(1f, 2.2f, 1f));
        CreateGround("VerticalNormal_Stop_Bottom", new Vector3(5.9f, -2.15f, 0f), new Vector3(2.2f, 0.5f, 1f));
        CreateGround("VerticalNormal_Stop_Top", new Vector3(5.9f, 4.25f, 0f), new Vector3(2.2f, 0.5f, 1f));
        CreateGround("VerticalShort_Stop_Bottom", new Vector3(12f, -2.15f, 0f), new Vector3(1.8f, 0.5f, 1f));
        CreateGround("VerticalShort_Stop_Top", new Vector3(12f, 2.8f, 0f), new Vector3(1.8f, 0.5f, 1f));
        CreateGround("OneShot_Stop_Left", new Vector3(14.5f, -0.01f, 0f), new Vector3(1f, 2.2f, 1f));
        CreateGround("OneShot_Stop_Right", new Vector3(19.3f, -0.13f, 0f), new Vector3(1f, 2.2f, 1f));

        var horizontalPlatform = (GameObject)PrefabUtility.InstantiatePrefab(platformPrefab);
        horizontalPlatform.name = "SolidMovingPlatform_Horizontal";
        horizontalPlatform.transform.position = new Vector3(-8.17f, -0.74f, 0f);
        ConfigurePlatform(
            horizontalPlatform.GetComponent<SolidMovingPlatform>(),
            SolidMovingPlatform.MovementAxis.Horizontal,
            SolidMovingPlatform.HorizontalDirection.Right,
            SolidMovingPlatform.VerticalDirection.Up,
            2.75f);
        EnsureIgnoreTimeRewind(horizontalPlatform);

        var horizontalLever = (GameObject)PrefabUtility.InstantiatePrefab(leverPrefab);
        horizontalLever.name = "Lever_Horizontal";
        horizontalLever.transform.position = new Vector3(-10.25f, -2.08f, 0f);
        ConfigureLever(horizontalLever.GetComponent<LeverSwitch2D>(), horizontalPlatform.GetComponent<SolidMovingPlatform>());

        var enemy = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(EnemyPrefabPath));
        enemy.name = "Enemy_On_Platform";
        enemy.transform.position = new Vector3(-7f, 0.2f, 0f);
        ConfigureEnemy(enemy.GetComponent<EnemyPatrol>());

        var verticalPlatform = (GameObject)PrefabUtility.InstantiatePrefab(verticalPlatformPrefab);
        verticalPlatform.name = "SolidMovingPlatform_Vertical_Normal";
        verticalPlatform.transform.position = new Vector3(5.9f, 0.8f, 0f);
        ConfigurePlatform(
            verticalPlatform.GetComponent<SolidMovingPlatform>(),
            SolidMovingPlatform.MovementAxis.Vertical,
            SolidMovingPlatform.HorizontalDirection.Right,
            SolidMovingPlatform.VerticalDirection.Up,
            2.4f);
        ConfigureVerticalVisual(verticalPlatform.GetComponent<SolidMovingPlatform>(),
            SolidMovingPlatform.VerticalHeightPreset.Normal, 0.9f, 101);
        EnsureIgnoreTimeRewind(verticalPlatform);

        var verticalLever = (GameObject)PrefabUtility.InstantiatePrefab(leverPrefab);
        verticalLever.name = "Lever_Vertical";
        verticalLever.transform.position = new Vector3(2.32f, -2.14f, 0f);
        ConfigureLever(verticalLever.GetComponent<LeverSwitch2D>(), verticalPlatform.GetComponent<SolidMovingPlatform>());

        var shortVerticalPlatform = (GameObject)PrefabUtility.InstantiatePrefab(verticalPlatformPrefab);
        shortVerticalPlatform.name = "SolidMovingPlatform_Vertical_Short";
        shortVerticalPlatform.transform.position = new Vector3(12f, -0.85f, 0f);
        ConfigurePlatform(
            shortVerticalPlatform.GetComponent<SolidMovingPlatform>(),
            SolidMovingPlatform.MovementAxis.Vertical,
            SolidMovingPlatform.HorizontalDirection.Right,
            SolidMovingPlatform.VerticalDirection.Up,
            2.1f);
        ConfigureVerticalVisual(shortVerticalPlatform.GetComponent<SolidMovingPlatform>(),
            SolidMovingPlatform.VerticalHeightPreset.Short, 0.58f, 202);
        EnsureIgnoreTimeRewind(shortVerticalPlatform);

        var oneShotPlatform = (GameObject)PrefabUtility.InstantiatePrefab(platformPrefab);
        oneShotPlatform.name = "SolidMovingPlatform_OneShot";
        oneShotPlatform.transform.position = new Vector3(16.9f, -0.74f, 0f);
        ConfigurePlatform(
            oneShotPlatform.GetComponent<SolidMovingPlatform>(),
            SolidMovingPlatform.MovementAxis.Horizontal,
            SolidMovingPlatform.HorizontalDirection.Right,
            SolidMovingPlatform.VerticalDirection.Up,
            2.75f);
        EnsureIgnoreTimeRewind(oneShotPlatform);

        var oneShotLever = (GameObject)PrefabUtility.InstantiatePrefab(oneShotLeverPrefab);
        oneShotLever.name = "Lever_OneShot";
        oneShotLever.transform.position = new Vector3(15.65f, -2.08f, 0f);
        ConfigureLever(
            oneShotLever.GetComponent<LeverSwitch2D>(),
            oneShotPlatform.GetComponent<SolidMovingPlatform>(),
            LeverSwitch2D.InteractionMode.OneShot);

        CreateCubeHierarchy();

        EditorSceneManager.SaveScene(scene, ScenePath);
    }

    private static void CreateCubeHierarchy()
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(TwoDMeshMaterialPath);
        if (material == null)
        {
            throw new FileNotFoundException($"Missing material at path: {TwoDMeshMaterialPath}");
        }

        var root = new GameObject("Cube");
        root.transform.position = new Vector3(24.27f, 0.5f, 0f);
        root.AddComponent<MeshRenderer>().sharedMaterial = material;
        root.AddComponent<BoxCollider>();

        CreateCubePart("Middle", root.transform, Vector3.zero, Vector3.zero, new Vector3(0.2f, 2f, 1f), material);
        var rotated = CreateCubePart("Rotated", root.transform, new Vector3(3.01f, -1.25f, 0f), new Vector3(0f, 0f, 20f), new Vector3(1f, 0.33f, 1f), material);
        CreateCubePart("Inner", rotated.transform, new Vector3(1f, -3.12f, 0f), Vector3.zero, new Vector3(0.2f, 1f, 1f), material);
    }

    private static GameObject CreateCubePart(
        string name,
        Transform parent,
        Vector3 localPosition,
        Vector3 localEulerAngles,
        Vector3 localScale,
        Material material)
    {
        var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
        part.name = name;
        part.transform.SetParent(parent, false);
        part.transform.localPosition = localPosition;
        part.transform.localEulerAngles = localEulerAngles;
        part.transform.localScale = localScale;
        part.GetComponent<MeshRenderer>().sharedMaterial = material;
        return part;
    }

    private static void ConfigurePlatform(
        SolidMovingPlatform platform,
        SolidMovingPlatform.MovementAxis movementAxis,
        SolidMovingPlatform.HorizontalDirection horizontalDirection,
        SolidMovingPlatform.VerticalDirection verticalDirection,
        float moveSpeed)
    {
        var serializedObject = new SerializedObject(platform);
        serializedObject.FindProperty("movementAxis").enumValueIndex = (int)movementAxis;
        serializedObject.FindProperty("defaultHorizontalDirection").enumValueIndex =
            horizontalDirection == SolidMovingPlatform.HorizontalDirection.Left ? 0 : 1;
        serializedObject.FindProperty("defaultVerticalDirection").enumValueIndex =
            verticalDirection == SolidMovingPlatform.VerticalDirection.Down ? 0 : 1;
        serializedObject.FindProperty("moveSpeed").floatValue = moveSpeed;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void ConfigureVerticalVisual(
        SolidMovingPlatform platform,
        SolidMovingPlatform.VerticalHeightPreset heightPreset,
        float middleWidth,
        int appearanceSeed)
    {
        var serializedObject = new SerializedObject(platform);
        serializedObject.FindProperty("verticalHeightPreset").enumValueIndex = (int)heightPreset;
        serializedObject.FindProperty("verticalMiddleWidth").floatValue = middleWidth;
        serializedObject.FindProperty("verticalAppearanceSeed").intValue = appearanceSeed;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();
        platform.RebuildVisuals();
    }

    private static GameObject BuildOrRebuildVerticalPlatformPrefab(GameObject basePlatformPrefab)
    {
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(basePlatformPrefab);
        instance.name = "SolidMovingPlatform_Vertical";
        PrefabUtility.UnpackPrefabInstance(
            instance,
            PrefabUnpackMode.Completely,
            InteractionMode.AutomatedAction);

        var platform = instance.GetComponent<SolidMovingPlatform>();
        var serializedObject = new SerializedObject(platform);
        serializedObject.FindProperty("movementAxis").enumValueIndex = (int)SolidMovingPlatform.MovementAxis.Vertical;
        serializedObject.FindProperty("defaultVerticalDirection").enumValueIndex = (int)SolidMovingPlatform.VerticalDirection.Up;
        serializedObject.FindProperty("verticalHeightPreset").enumValueIndex = (int)SolidMovingPlatform.VerticalHeightPreset.Normal;
        serializedObject.FindProperty("verticalMiddleWidth").floatValue = 0.76f;
        serializedObject.FindProperty("verticalAppearanceSeed").intValue = 101;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();
        platform.RebuildVisuals();

        var prefab = PrefabUtility.SaveAsPrefabAsset(instance, VerticalPlatformPrefabPath);
        Object.DestroyImmediate(instance);
        return prefab;
    }

    private static void EnsureVerticalMetalAssets()
    {
        CreateTextureAsset(VerticalMetalMaskPath, 16, true, false);
        CreateTextureAsset(VerticalMetalNoisePath, 64, false, true);

        var shader = Shader.Find(VerticalMetalShaderName);
        if (shader == null)
        {
            throw new FileNotFoundException($"Missing shader '{VerticalMetalShaderName}'.");
        }

        var material = AssetDatabase.LoadAssetAtPath<Material>(VerticalMetalMaterialPath);
        if (material == null)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, VerticalMetalMaterialPath);
        }

        material.shader = shader;
        material.SetTexture("_NoiseTex", AssetDatabase.LoadAssetAtPath<Texture2D>(VerticalMetalNoisePath));
        material.SetColor("_BaseColor", new Color(0.48f, 0.50f, 0.49f, 1f));
        material.SetColor("_LightWearColor", new Color(0.64f, 0.66f, 0.65f, 1f));
        material.SetColor("_RustColor", new Color(0.10f, 0.11f, 0.10f, 1f));
        material.SetFloat("_MetalVariation", 0.35f);
        material.SetFloat("_RustStrength", 0.72f);
        material.SetFloat("_EdgeDarkening", 0.18f);
        EditorUtility.SetDirty(material);
    }

    private static void CreateTextureAsset(string path, int size, bool isMask, bool overwriteExisting)
    {
        if (AssetDatabase.LoadAssetAtPath<Texture2D>(path) != null && !overwriteExisting)
        {
            return;
        }

        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                if (isMask)
                {
                    texture.SetPixel(x, y, Color.white);
                    continue;
                }

                var grain = ((x * 7 + y * 11 + (x / 4) * 5) & 15) / 15f;
                var blob = 0f;
                for (var blobIndex = 0; blobIndex < 11; blobIndex++)
                {
                    var centerX = (blobIndex * 23 + 9) % size;
                    var centerY = (blobIndex * 37 + 17) % size;
                    var radius = 4f + (blobIndex * 7) % 9;
                    var deltaX = Mathf.Abs(x - centerX);
                    var deltaY = Mathf.Abs(y - centerY);
                    deltaX = Mathf.Min(deltaX, size - deltaX);
                    deltaY = Mathf.Min(deltaY, size - deltaY);
                    var distanceSquared = deltaX * deltaX + deltaY * deltaY;
                    blob = Mathf.Max(blob, Mathf.Exp(-distanceSquared / (radius * radius)));
                }

                var value = Mathf.Clamp01(0.28f + grain * 0.18f + blob * 0.64f);
                texture.SetPixel(x, y, new Color(value, value, value, 1f));
            }
        }

        texture.filterMode = FilterMode.Point;
        texture.wrapMode = TextureWrapMode.Repeat;
        File.WriteAllBytes(path, texture.EncodeToPNG());
        Object.DestroyImmediate(texture);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);

        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        importer.textureType = isMask ? TextureImporterType.Sprite : TextureImporterType.Default;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.filterMode = FilterMode.Point;
        importer.wrapMode = TextureWrapMode.Repeat;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();
    }

    private static void ConfigureLever(
        LeverSwitch2D lever,
        SolidMovingPlatform platform,
        LeverSwitch2D.InteractionMode interactionMode = LeverSwitch2D.InteractionMode.Toggle)
    {
        var serializedObject = new SerializedObject(lever);
        serializedObject.FindProperty("defaultDirection").enumValueIndex = 0;
        serializedObject.FindProperty("interactionMode").enumValueIndex = (int)interactionMode;
        serializedObject.FindProperty("boundPlatform").objectReferenceValue = platform;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void EnsureIgnoreTimeRewind(GameObject target)
    {
        if (target != null && target.GetComponent<IgnoreTimeRewind>() == null)
        {
            target.AddComponent<IgnoreTimeRewind>();
        }
    }

    private static void ConfigureEnemy(EnemyPatrol enemy)
    {
        if (enemy == null)
        {
            return;
        }

        var serializedObject = new SerializedObject(enemy);
        var moveSpeedProperty = serializedObject.FindProperty("moveSpeed");
        if (moveSpeedProperty != null)
        {
            moveSpeedProperty.floatValue = 0f;
        }

        var wrapAtBoundaryProperty = serializedObject.FindProperty("wrapAtBoundary");
        if (wrapAtBoundaryProperty != null)
        {
            wrapAtBoundaryProperty.boolValue = false;
        }

        serializedObject.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void CreateGround(string name, Vector3 position, Vector3 scale)
    {
        var ground = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(SolidObstaclePrefabPath));
        ground.name = name;
        ground.transform.position = position;
        ground.transform.localScale = scale;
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

    private static void CreateMainCamera(float leftBoundaryX, float rightBoundaryX)
    {
        var cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        cameraObject.transform.position = new Vector3(0f, 0f, -10f);

        var camera = cameraObject.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 5f;
        camera.backgroundColor = new Color(0.12f, 0.12f, 0.16f, 1f);

        cameraObject.AddComponent<AudioListener>();
        var follow = cameraObject.AddComponent<CameraFollowPlayer2D>();
        var serializedObject = new SerializedObject(follow);
        serializedObject.FindProperty("leftBoundaryX").floatValue = leftBoundaryX;
        serializedObject.FindProperty("rightBoundaryX").floatValue = rightBoundaryX;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void ConfigureCameraTarget(GameObject player)
    {
        var camera = Camera.main;
        if (camera == null)
        {
            return;
        }

        var follow = camera.GetComponent<CameraFollowPlayer2D>();
        if (follow == null)
        {
            return;
        }

        var serializedObject = new SerializedObject(follow);
        serializedObject.FindProperty("target").objectReferenceValue = player.transform;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();
    }
}
