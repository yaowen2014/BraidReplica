using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class KC054FigmaStyleImageAdjustmentShaderBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC054_FigmaStyleImageAdjustmentShader";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string ScenePath = SceneDirectory + "/KC054_FigmaStyleImageAdjustmentShader.unity";
    private const string ShaderName = "Custom/2D/FigmaStyleImageAdjustmentSpriteUnlit";
    private const string MaterialDirectory = "Assets/Common/Materials/Sprites";
    private const string MaterialPath = MaterialDirectory + "/FigmaStyleImageAdjustmentSpriteUnlit.mat";
    private const string SourcePreviewMaterialPath = MaterialDirectory + "/KC054SourceSpriteUnlit.mat";
    private const string DecorationsSpritePath = "Assets/KnowledgeChecks/Checks/KC044_UVMappingLab/Shaders/DecorationsSprite.png";
    private const string DecorationsSpriteName = "DecorationsSprite_55";

    [MenuItem("Tools/KC054/Build Or Rebuild Figma-Style Image Adjustment Shader")]
    public static void BuildOrRebuild()
    {
        Directory.CreateDirectory(SceneDirectory);
        Directory.CreateDirectory(MaterialDirectory);

        var adjustmentMaterial = EnsureMaterial();
        var sourcePreviewMaterial = EnsureSourcePreviewMaterial();
        var decorationSprite = AssetDatabase.LoadAllAssetsAtPath(DecorationsSpritePath)
            .OfType<Sprite>()
            .FirstOrDefault(sprite => sprite.name == DecorationsSpriteName);
        if (adjustmentMaterial == null || sourcePreviewMaterial == null || decorationSprite == null)
        {
            throw new FileNotFoundException($"KC054 缺少调色材质或 {DecorationsSpriteName} 验证 Sprite。");
        }

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC054_FigmaStyleImageAdjustmentShader";
        CreateCamera();
        CreateText("KC054 · Figma-Style Image Adjustment Shader", new Vector3(0f, 4.42f, 0f), 0.17f, new Color(0.62f, 0.88f, 1f));
        CreateText("Original", new Vector3(-5.34f, 2.49f, 0f), 0.16f, Color.white);
        CreateText("Live Adjustment", new Vector3(-0.05f, 2.69f, 0f), 0.15f, new Color(1f, 0.86f, 0.45f));
        CreateText("Shared Material\nDifferent MPB", new Vector3(5.35f, 2.66f, 0f), 0.11f, new Color(0.7f, 0.92f, 1f));
        CreateText("Transparent Sprite / Alpha Check", new Vector3(0.07f, -1.83f, 0f), 0.13f, new Color(0.76f, 0.84f, 0.94f));

        var validationScale = new Vector3(1f, 1f, 3f);
        var original = CreateSprite("Original", decorationSprite, new Vector3(-5.34f, 1.11f, 0f), validationScale, sourcePreviewMaterial);
        var primary = CreateSprite("Live_Adjustment", decorationSprite, new Vector3(-0.05f, 1.31f, 0f), validationScale, adjustmentMaterial);
        var comparison = CreateSprite("Shared_Material_Comparison", decorationSprite, new Vector3(5.35f, 1.28f, 0f), validationScale, adjustmentMaterial);
        comparison.transform.rotation = Quaternion.Euler(0f, 0f, 8f);
        var alphaPreview = CreateSprite("Alpha_Check", decorationSprite, new Vector3(0.07f, -3.06f, 0f), validationScale, adjustmentMaterial);
        alphaPreview.transform.rotation = Quaternion.Euler(0f, 0f, 12f);

        var controllerObject = new GameObject("KC054 Figma-Style Image Adjustment Controller");
        var controller = controllerObject.AddComponent<KC054FigmaStyleImageAdjustmentShaderController>();
        var serializedController = new SerializedObject(controller);
        serializedController.FindProperty("primaryPreview").objectReferenceValue = primary;
        serializedController.FindProperty("comparisonPreview").objectReferenceValue = comparison;
        serializedController.FindProperty("alphaPreview").objectReferenceValue = alphaPreview;
        serializedController.FindProperty("adjustmentMaterial").objectReferenceValue = adjustmentMaterial;
        serializedController.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.SaveScene(scene, ScenePath);
        EnsureSceneInBuildSettings();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }

    private static Material EnsureMaterial()
    {
        return EnsureMaterial(MaterialPath, ShaderName, "FigmaStyleImageAdjustmentSpriteUnlit");
    }

    private static Material EnsureSourcePreviewMaterial()
    {
        return EnsureMaterial(SourcePreviewMaterialPath, "Universal Render Pipeline/2D/Sprite-Unlit-Default", "KC054SourceSpriteUnlit");
    }

    private static Material EnsureMaterial(string materialPath, string shaderName, string materialName)
    {
        var shader = Shader.Find(shaderName);
        if (shader == null)
        {
            throw new FileNotFoundException($"找不到 Shader: {shaderName}");
        }

        var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
        if (material == null)
        {
            material = new Material(shader) { name = materialName };
            AssetDatabase.CreateAsset(material, materialPath);
        }
        else if (material.shader != shader)
        {
            material.shader = shader;
            EditorUtility.SetDirty(material);
        }

        return material;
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
    }

    private static SpriteRenderer CreateSprite(string objectName, Sprite sprite, Vector3 position, Vector3 scale, Material material)
    {
        var gameObject = new GameObject(objectName);
        gameObject.transform.position = position;
        gameObject.transform.localScale = scale;
        var renderer = gameObject.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.sharedMaterial = material;
        renderer.sortingOrder = 10;
        return renderer;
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
        var entry = new EditorBuildSettingsScene(ScenePath, true);
        var index = scenes.FindIndex(scene => scene.path == ScenePath);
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
