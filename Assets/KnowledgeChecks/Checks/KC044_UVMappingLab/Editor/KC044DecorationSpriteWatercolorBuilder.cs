using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Creates the standalone Issue #186 warm-highlight / cool-shadow SpriteRenderer demonstration.</summary>
public static class KC044DecorationSpriteWatercolorBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC044_UVMappingLab";
    private const string ShaderPath = CheckRoot + "/Shaders/WarmHighlightCoolShadowSprite.shader";
    private const string TexturePath = CheckRoot + "/Shaders/DecorationsSprite.png";
    private const string MaterialDirectory = CheckRoot + "/Materials";
    private const string MaterialPath = MaterialDirectory + "/WarmHighlightCoolShadowSprite.mat";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string ScenePath = SceneDirectory + "/KC044_DecorationSpriteWatercolorDemo.unity";
    private const string SpriteName = "DecorationsSprite_55";

    [MenuItem("Tools/KC044/Build Or Rebuild Warm Highlight Cool Shadow Demo")]
    public static void BuildOrRebuild()
    {
        Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
        Sprite sprite = AssetDatabase.LoadAllAssetsAtPath(TexturePath).OfType<Sprite>()
            .FirstOrDefault(candidate => candidate.name == SpriteName);
        if (shader == null || sprite == null)
        {
            Debug.LogError("KC044 warm-highlight / cool-shadow demo could not find its shader or DecorationsSprite_55 source sprite.");
            return;
        }

        EnsureDirectory(MaterialDirectory);
        EnsureDirectory(SceneDirectory);
        Material material = BuildMaterial(shader, sprite);
        BuildScene(sprite, material);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("KC044 DecorationSprite_55 warm-highlight / cool-shadow demo rebuilt: " + ScenePath);
    }

    private static Material BuildMaterial(Shader shader, Sprite sprite)
    {
        Material material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (material == null)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, MaterialPath);
        }

        material.shader = shader;
        // _MainTex is PerRendererData. SpriteRenderer supplies each sprite's own texture at render time.
        material.SetTexture("_MainTex", null);
        material.SetColor("_HighlightColor", new Color(1f, 0.84f, 0.35f, 1f));
        material.SetColor("_ShadowColor", new Color(0.04f, 0.66f, 0.82f, 1f));
        material.SetFloat("_HighlightStrength", 0.75f);
        material.SetFloat("_ShadowColorStrength", 0.6f);
        material.SetFloat("_Contrast", 1.45f);
        material.SetFloat("_TonePivot", 0.5f);
        material.SetFloat("_ToneFeather", 0.22f);
        material.SetFloat("_HighlightStart", 0.6f);
        material.SetFloat("_ShadowEnd", 0.38f);
        material.SetFloat("_EffectStrength", 1f);
        material.SetFloat("_Brightness", 1.12f);
        material.SetFloat("_Saturation", 1.1f);
        return material;
    }

    private static void BuildScene(Sprite sprite, Material material)
    {
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC044_DecorationSpriteWatercolorDemo";

        GameObject cameraObject = new("Main Camera");
        Camera camera = cameraObject.AddComponent<Camera>();
        cameraObject.tag = "MainCamera";
        camera.transform.position = new Vector3(0f, 0f, -10f);
        camera.orthographic = true;
        camera.orthographicSize = 3.5f;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.012f, 0.024f, 0.035f, 1f);

        GameObject spriteObject = new("DecorationSprite_55_WarmHighlightCoolShadow");
        SpriteRenderer spriteRenderer = spriteObject.AddComponent<SpriteRenderer>();
        spriteRenderer.sprite = sprite;
        spriteRenderer.sharedMaterial = material;
        spriteRenderer.sortingOrder = 1;
        spriteObject.transform.localScale = Vector3.one * 2.6f;

        EditorSceneManager.SaveScene(scene, ScenePath);
    }

    private static void EnsureDirectory(string assetDirectory)
    {
        if (!AssetDatabase.IsValidFolder(assetDirectory))
        {
            Directory.CreateDirectory(assetDirectory);
            AssetDatabase.Refresh();
        }
    }
}
