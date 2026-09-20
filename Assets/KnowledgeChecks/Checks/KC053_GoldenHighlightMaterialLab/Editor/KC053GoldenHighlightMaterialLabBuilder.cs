using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

public static class KC053GoldenHighlightMaterialLabBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC053_GoldenHighlightMaterialLab";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string ScenePath = SceneDirectory + "/KC053_GoldenHighlightMaterialLab.unity";
    private const string GoldenMaterialPath = "Assets/Common/Materials/Sprites/GoldenHighlightSpriteLit.mat";
    private const string World3AtlasPath = "Assets/Images/Maps/World3/World3MapSprite.png";
    private const string WoodSpriteName = "World3MapSprite_60";
    private const string NonWoodSpriteName = "World3MapSprite_66";
    private const string DefaultVolumeProfilePath = "Assets/DefaultVolumeProfile.asset";

    [MenuItem("Tools/KC053/Build Or Rebuild Golden Highlight Material Lab")]
    public static void BuildOrRebuild()
    {
        Directory.CreateDirectory(SceneDirectory);

        var goldenMaterial = AssetDatabase.LoadAssetAtPath<Material>(GoldenMaterialPath);
        var atlasSprites = AssetDatabase.LoadAllAssetsAtPath(World3AtlasPath).OfType<Sprite>().ToList();
        var woodSprite = atlasSprites.FirstOrDefault(sprite => sprite.name == WoodSpriteName);
        var nonWoodSprite = atlasSprites.FirstOrDefault(sprite => sprite.name == NonWoodSpriteName);
        var defaultVolumeProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(DefaultVolumeProfilePath);
        if (goldenMaterial == null || woodSprite == null || nonWoodSprite == null || defaultVolumeProfile == null)
        {
            throw new FileNotFoundException(
                $"KC053 缺少 GoldenHighlight 材质、World3 图集 Sprite（{WoodSpriteName} / {NonWoodSpriteName}）或默认 Volume Profile。");
        }

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC053_GoldenHighlightMaterialLab";

        CreateCamera();
        var volume = CreateLightingAndVolume(defaultVolumeProfile);
        CreateText("KC053 · Golden Highlight Material Lab", new Vector3(0f, 4.35f, 0f), 0.16f, new Color(1f, 0.85f, 0.45f));
        CreateText("Original", new Vector3(-4.3f, 3.6f, 0f), 0.14f, Color.white);
        CreateText("Primary Preview", new Vector3(0f, 3.6f, 0f), 0.14f, new Color(1f, 0.86f, 0.45f));
        CreateText("Shared Material", new Vector3(4.3f, 3.6f, 0f), 0.12f, new Color(0.78f, 0.87f, 1f));

        var original = CreateSprite("Original_Wood", woodSprite, new Vector3(-4.3f, 2.6f, 0f), 2.2f, null);
        var primary = CreateSprite("Primary_Golden_Preview", woodSprite, new Vector3(0f, 2.6f, 0f), 2.2f, goldenMaterial);
        var comparison = CreateSprite("SharedMaterial_Comparison", woodSprite, new Vector3(4.3f, 2.6f, 0f), 2.2f, goldenMaterial);
        comparison.transform.rotation = Quaternion.Euler(0f, 0f, 8f);

        CreateText("Non-wood Sprite", new Vector3(-4.5f, 1.4f, 0f), 0.11f, new Color(0.78f, 0.87f, 1f));
        CreateText("55%", new Vector3(-1.5f, 1.4f, 0f), 0.11f, Color.white);
        CreateText("100% +\nEmission", new Vector3(1.5f, 1.4f, 0f), 0.11f, Color.white);
        CreateText("Mask\nClipping", new Vector3(4.5f, 1.4f, 0f), 0.11f, new Color(0.78f, 0.87f, 1f));

        var nonWood = CreateSprite("NonWood_Golden_Preview", nonWoodSprite, new Vector3(-4.5f, 0.55f, 0f), 1.6f, goldenMaterial);
        nonWood.transform.rotation = Quaternion.Euler(0f, 0f, 12f);
        CreateComponentCase("ComponentCase_55Percent", woodSprite, new Vector3(-1.5f, 0.55f, 0f), 1.6f, goldenMaterial, 0.55f, 0.05f);
        CreateComponentCase("ComponentCase_100PercentEmission", woodSprite, new Vector3(1.5f, 0.55f, 0f), 1.6f, goldenMaterial, 1f, 1.6f);
        CreateSpriteMaskCase(new Vector3(4.5f, 0.55f, 0f), 1.6f, nonWoodSprite, woodSprite, goldenMaterial);

        var labRoot = new GameObject("KC053 Golden Highlight Lab Controller");
        var controller = labRoot.AddComponent<KC053GoldenHighlightMaterialLabController>();
        var serializedController = new SerializedObject(controller);
        serializedController.FindProperty("primaryPreview").objectReferenceValue = primary;
        serializedController.FindProperty("comparisonPreview").objectReferenceValue = comparison;
        serializedController.FindProperty("nonWoodPreview").objectReferenceValue = nonWood;
        serializedController.FindProperty("goldenHighlightMaterial").objectReferenceValue = goldenMaterial;
        serializedController.FindProperty("previewVolume").objectReferenceValue = volume;
        serializedController.FindProperty("sourceVolumeProfile").objectReferenceValue = defaultVolumeProfile;
        serializedController.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.SaveScene(scene, ScenePath);
        EnsureSceneInBuildSettings();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }

    private static void CreateCamera()
    {
        var cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        cameraObject.transform.position = new Vector3(0f, 0f, -10f);
        var camera = cameraObject.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 5.25f;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.025f, 0.04f, 0.08f, 1f);

        var cameraData = cameraObject.AddComponent<UniversalAdditionalCameraData>();
        cameraData.renderPostProcessing = true;
    }

    private static Volume CreateLightingAndVolume(VolumeProfile defaultVolumeProfile)
    {
        var globalLightObject = new GameObject("Warm Global Light 2D");
        var globalLight = globalLightObject.AddComponent<Light2D>();
        globalLight.lightType = Light2D.LightType.Global;
        globalLight.color = new Color(1f, 0.9f, 0.76f, 1f);
        globalLight.intensity = 0.85f;

        var volumeObject = new GameObject("KC053 Runtime Volume");
        var volume = volumeObject.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = 100f;
        volume.sharedProfile = defaultVolumeProfile;
        return volume;
    }

    private static SpriteRenderer CreateSprite(string objectName, Sprite sprite, Vector3 position, float scale, Material material)
    {
        var gameObject = new GameObject(objectName);
        gameObject.transform.position = position;
        gameObject.transform.localScale = Vector3.one * scale;
        var renderer = gameObject.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        if (material != null)
        {
            renderer.sharedMaterial = material;
        }
        renderer.sortingOrder = 10;
        return renderer;
    }

    // 生产组件 GoldenHighlightSpriteRenderer 的预设对照：与 Validation 场景原先的手工对象一致，
    // 让"组件怎么用、不同强度长什么样"在重建后依然可复现。
    private static SpriteRenderer CreateComponentCase(
        string objectName,
        Sprite sprite,
        Vector3 position,
        float scale,
        Material material,
        float highlightStrength,
        float emissionStrength)
    {
        var renderer = CreateSprite(objectName, sprite, position, scale, material);
        ConfigureHighlightComponent(renderer, material, highlightStrength, emissionStrength);
        return renderer;
    }

    // Sprite Mask 用例：星形遮罩 + 木纹高亮，确认 GoldenHighlightSpriteLit 在
    // maskInteraction = VisibleInsideMask 下仍按遮罩轮廓裁剪。
    private static void CreateSpriteMaskCase(
        Vector3 position,
        float scale,
        Sprite maskSprite,
        Sprite highlightedSprite,
        Material material)
    {
        var highlighted = CreateSprite("MaskCase_HighlightedWood", highlightedSprite, position, scale, material);
        highlighted.sortingOrder = 20;
        highlighted.maskInteraction = SpriteMaskInteraction.VisibleInsideMask;
        ConfigureHighlightComponent(highlighted, material, 1f, 0.8f);

        var maskObject = new GameObject("MaskCase_SpriteMask");
        maskObject.transform.position = position;
        maskObject.transform.localScale = Vector3.one * scale;
        var mask = maskObject.AddComponent<SpriteMask>();
        mask.sprite = maskSprite;
        mask.alphaCutoff = 0.2f;
        mask.frontSortingLayerID = 0;
        mask.frontSortingOrder = 21;
        mask.backSortingLayerID = 0;
        mask.backSortingOrder = 0;
    }

    private static void ConfigureHighlightComponent(
        SpriteRenderer renderer,
        Material material,
        float highlightStrength,
        float emissionStrength)
    {
        var highlight = renderer.gameObject.AddComponent<GoldenHighlightSpriteRenderer>();
        var serializedHighlight = new SerializedObject(highlight);
        serializedHighlight.FindProperty("targetRenderer").objectReferenceValue = renderer;
        serializedHighlight.FindProperty("highlightMaterial").objectReferenceValue = material;
        serializedHighlight.FindProperty("highlightEnabled").boolValue = true;
        serializedHighlight.FindProperty("highlightStrength").floatValue = highlightStrength;
        serializedHighlight.FindProperty("emissionStrength").floatValue = emissionStrength;
        serializedHighlight.FindProperty("alphaMultiplier").floatValue = 1f;
        serializedHighlight.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void CreateText(string text, Vector3 position, float characterSize, Color color)
    {
        var gameObject = new GameObject(text);
        gameObject.transform.position = position;
        var textMesh = gameObject.AddComponent<TextMesh>();
        textMesh.text = text;
        textMesh.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        textMesh.fontSize = 40;
        textMesh.characterSize = characterSize;
        textMesh.color = color;
        textMesh.anchor = TextAnchor.MiddleCenter;
        textMesh.alignment = TextAlignment.Center;
        textMesh.GetComponent<MeshRenderer>().sortingOrder = 30;
    }

    private static void EnsureSceneInBuildSettings()
    {
        var scenes = EditorBuildSettings.scenes.ToList();
        var index = scenes.FindIndex(scene => scene.path == ScenePath);
        var entry = new EditorBuildSettingsScene(ScenePath, true);
        if (index >= 0)
        {
            scenes[index] = entry;
        }
        else
        {
            scenes.Add(entry);
        }

        EditorBuildSettings.scenes = scenes.ToArray();
    }
}
