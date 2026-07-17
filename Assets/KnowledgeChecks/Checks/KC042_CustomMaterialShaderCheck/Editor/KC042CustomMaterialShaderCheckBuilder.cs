using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class KC042CustomMaterialShaderCheckBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC042_CustomMaterialShaderCheck";
    private const string SceneDirectory = CheckRoot + "/Scenes";
    private const string ScenePath = SceneDirectory + "/KC042_CustomMaterialShaderCheck.unity";
    private const string MetalMaskPath = "Assets/Images/Environment/SolidMovingPlatform/VerticalPlatformMetalMask.png";
    private const string MetalMaterialPath = "Assets/Common/Materials/Sprites/VerticalPlatformAgedMetal.mat";

    [MenuItem("Tools/KC042/Build Or Rebuild Custom Material Shader Check")]
    public static void BuildOrRebuild()
    {
        Directory.CreateDirectory(SceneDirectory);
        var maskSprite = AssetDatabase.LoadAssetAtPath<Sprite>(MetalMaskPath);
        var material = AssetDatabase.LoadAssetAtPath<Material>(MetalMaterialPath);
        if (maskSprite == null || material == null)
        {
            throw new FileNotFoundException("Build KC018 vertical platform assets before building the material shader check.");
        }

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC042_CustomMaterialShaderCheck";

        CreateCamera();
        CreatePanel(maskSprite, material, "MetalStrip_Narrow", new Vector3(-2.25f, 0f, 0f), new Vector2(0.55f, 4.3f), 101);
        CreatePanel(maskSprite, material, "MetalStrip_Medium", new Vector3(0f, 0f, 0f), new Vector2(1.15f, 4.3f), 202);
        CreatePanel(maskSprite, material, "MetalStrip_Wide", new Vector3(2.25f, 0f, 0f), new Vector2(1.85f, 4.3f), 303);
        CreateLabel("Narrow", new Vector3(-2.25f, -2.65f, 0f));
        CreateLabel("Medium", new Vector3(0f, -2.65f, 0f));
        CreateLabel("Wide", new Vector3(2.25f, -2.65f, 0f));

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
        camera.orthographicSize = 3.4f;
        camera.backgroundColor = new Color(0.08f, 0.09f, 0.10f, 1f);
    }

    private static void CreatePanel(Sprite sprite, Material material, string name, Vector3 position, Vector2 size, int seed)
    {
        var panel = new GameObject(name);
        panel.transform.position = position;
        var renderer = panel.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.sharedMaterial = material;
        renderer.drawMode = SpriteDrawMode.Tiled;
        renderer.size = size;

        var properties = new MaterialPropertyBlock();
        properties.SetFloat("_WearSeed", seed);
        properties.SetFloat("_StripHalfWidth", size.x * 0.5f);
        properties.SetVector("_WearTiling", new Vector4(
            0.35f,
            0.35f,
            0f,
            0f));
        renderer.SetPropertyBlock(properties);
    }

    private static void CreateLabel(string text, Vector3 position)
    {
        var label = new GameObject(text + "_Label");
        label.transform.position = position;
        var textMesh = label.AddComponent<TextMesh>();
        textMesh.text = text;
        textMesh.anchor = TextAnchor.MiddleCenter;
        textMesh.alignment = TextAlignment.Center;
        textMesh.characterSize = 0.06f;
        textMesh.fontSize = 32;
        textMesh.color = new Color(0.78f, 0.80f, 0.80f, 1f);
    }

    private static void EnsureSceneInBuildSettings()
    {
        var scenes = EditorBuildSettings.scenes.ToList();
        var existingIndex = scenes.FindIndex(scene => scene.path == ScenePath);
        var sceneEntry = new EditorBuildSettingsScene(ScenePath, true);
        if (existingIndex >= 0)
        {
            scenes[existingIndex] = sceneEntry;
        }
        else
        {
            scenes.Add(sceneEntry);
        }

        EditorBuildSettings.scenes = scenes.ToArray();
    }
}
