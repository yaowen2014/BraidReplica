using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class KC044UVMappingLabBuilder
{
    private const string CheckRoot = "Assets/KnowledgeChecks/Checks/KC044_UVMappingLab";
    private const string EditorDirectory = CheckRoot + "/Editor";
    private const string ScriptsDirectory = CheckRoot + "/Scripts";
    private const string ShadersDirectory = CheckRoot + "/Shaders";
    private const string MaterialsDirectory = CheckRoot + "/Materials";
    private const string ScenesDirectory = CheckRoot + "/Scenes";
    private const string TexturesDirectory = CheckRoot + "/Textures";
    private const string ShaderPath = ShadersDirectory + "/KC044_UVMappingLab.shader";
    private const string MaterialPath = MaterialsDirectory + "/KC044_UVMappingLab.mat";
    private const string TexturePath = TexturesDirectory + "/KC044_UVTestPattern.png";
    private const string ScenePath = ScenesDirectory + "/KC044_UVMappingLab.unity";

    [MenuItem("Tools/KC044/Build Or Rebuild UV Mapping Lab")]
    public static void BuildOrRebuild()
    {
        EnsureDirectories();
        AssetDatabase.Refresh();

        var texture = BuildOrRebuildTestTexture();
        var shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
        if (shader == null)
        {
            throw new FileNotFoundException("KC044 shader was not imported. Check the Console for shader compilation errors.", ShaderPath);
        }

        var material = BuildOrRebuildMaterial(shader, texture);
        BuildScene(material);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }

    private static void EnsureDirectories()
    {
        Directory.CreateDirectory(CheckRoot);
        Directory.CreateDirectory(EditorDirectory);
        Directory.CreateDirectory(ScriptsDirectory);
        Directory.CreateDirectory(ShadersDirectory);
        Directory.CreateDirectory(MaterialsDirectory);
        Directory.CreateDirectory(ScenesDirectory);
        Directory.CreateDirectory(TexturesDirectory);
    }

    private static Texture2D BuildOrRebuildTestTexture()
    {
        const int size = 512;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var u = x / (float)(size - 1);
                var v = y / (float)(size - 1);
                var checker = ((x / 64) + (y / 64)) % 2 == 0 ? 0.18f : 0f;
                texture.SetPixel(x, y, new Color(Mathf.Clamp01(u * 0.7f + checker), Mathf.Clamp01(v * 0.7f + checker), 0.12f + checker, 1f));
            }
        }

        for (var line = 0; line <= size; line += 64)
        {
            DrawLine(texture, new Vector2Int(Mathf.Min(line, size - 1), 0), new Vector2Int(Mathf.Min(line, size - 1), size - 1), Color.white, 2);
            DrawLine(texture, new Vector2Int(0, Mathf.Min(line, size - 1)), new Vector2Int(size - 1, Mathf.Min(line, size - 1)), Color.white, 2);
        }

        FillRect(texture, 8, size - 56, 48, 48, Color.red);
        FillRect(texture, size - 56, size - 56, 48, 48, Color.green);
        FillRect(texture, 8, 8, 48, 48, Color.blue);
        FillRect(texture, size - 56, 8, 48, 48, Color.yellow);
        DrawCircle(texture, new Vector2Int(size / 2, size / 2), 18, Color.white);
        DrawLine(texture, new Vector2Int(70, 40), new Vector2Int(210, 40), Color.cyan, 5);
        DrawLine(texture, new Vector2Int(210, 40), new Vector2Int(185, 25), Color.cyan, 5);
        DrawLine(texture, new Vector2Int(210, 40), new Vector2Int(185, 55), Color.cyan, 5);
        DrawLine(texture, new Vector2Int(40, 70), new Vector2Int(40, 210), new Color(1f, 0.2f, 1f), 5);
        DrawLine(texture, new Vector2Int(40, 210), new Vector2Int(25, 185), new Color(1f, 0.2f, 1f), 5);
        DrawLine(texture, new Vector2Int(40, 210), new Vector2Int(55, 185), new Color(1f, 0.2f, 1f), 5);
        texture.Apply();

        File.WriteAllBytes(TexturePath, texture.EncodeToPNG());
        Object.DestroyImmediate(texture);
        AssetDatabase.ImportAsset(TexturePath, ImportAssetOptions.ForceUpdate);
        var importer = (TextureImporter)AssetImporter.GetAtPath(TexturePath);
        importer.textureType = TextureImporterType.Default;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.filterMode = FilterMode.Bilinear;
        importer.mipmapEnabled = false;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();

        return AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath);
    }

    private static Material BuildOrRebuildMaterial(Shader shader, Texture2D texture)
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (material == null)
        {
            material = new Material(shader) { name = "KC044_UVMappingLab" };
            AssetDatabase.CreateAsset(material, MaterialPath);
        }

        material.shader = shader;
        material.mainTexture = texture;
        material.SetVector("_Center", new Vector4(0.5f, 0.5f, 0f, 0f));
        material.SetVector("_Scale", new Vector4(1f, 1f, 0f, 0f));
        material.SetFloat("_WrapMode", 1f);
        EditorUtility.SetDirty(material);
        return material;
    }

    private static void BuildScene(Material material)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        scene.name = "KC044_UVMappingLab";
        CreateCamera();

        var original = CreatePanel("A_OriginalTexture", material, new Vector3(-2.9f, 2.05f, 0f));
        var transformed = CreatePanel("B_TransformedTexture", material, new Vector3(2.9f, 2.05f, 0f));
        var uvColor = CreatePanel("C_TransformedUVColor", material, new Vector3(-2.9f, -0.25f, 0f));
        var displacement = CreatePanel("D_UVDisplacement", material, new Vector3(2.9f, -0.25f, 0f));

        var controllerObject = new GameObject("UVMappingLabController");
        var controller = controllerObject.AddComponent<KC044UVMappingLabController>();
        var serialized = new SerializedObject(controller);
        serialized.FindProperty("originalPanel").objectReferenceValue = original;
        serialized.FindProperty("transformedPanel").objectReferenceValue = transformed;
        serialized.FindProperty("uvColorPanel").objectReferenceValue = uvColor;
        serialized.FindProperty("displacementPanel").objectReferenceValue = displacement;
        serialized.FindProperty("transformIndex").intValue = 1;
        serialized.FindProperty("wrapMode").intValue = 1;
        serialized.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.SaveScene(scene, ScenePath);
        EnsureSceneInBuildSettings();
    }

    private static Renderer CreatePanel(string name, Material material, Vector3 position)
    {
        var panel = GameObject.CreatePrimitive(PrimitiveType.Quad);
        panel.name = name;
        panel.transform.position = position;
        panel.transform.localScale = new Vector3(4.9f, 1.8f, 1f);
        var collider = panel.GetComponent<Collider>();
        if (collider != null)
        {
            Object.DestroyImmediate(collider);
        }

        var renderer = panel.GetComponent<Renderer>();
        renderer.sharedMaterial = material;
        return renderer;
    }

    private static void CreateCamera()
    {
        var cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        cameraObject.transform.position = new Vector3(0f, 0f, -10f);
        var camera = cameraObject.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 3.75f;
        camera.backgroundColor = new Color(0.035f, 0.045f, 0.075f, 1f);
        camera.clearFlags = CameraClearFlags.SolidColor;
    }

    private static void CreateWorldLabel(string text, Vector3 position, float characterSize, Color color)
    {
        var labelObject = new GameObject(text + "_Label");
        labelObject.transform.position = position;
        var label = labelObject.AddComponent<TextMesh>();
        label.text = text;
        label.anchor = TextAnchor.MiddleCenter;
        label.alignment = TextAlignment.Center;
        label.characterSize = characterSize;
        label.fontSize = 48;
        label.color = color;
    }

    private static void EnsureSceneInBuildSettings()
    {
        var scenes = EditorBuildSettings.scenes.ToList();
        var index = scenes.FindIndex(entry => entry.path == ScenePath);
        var entry = new EditorBuildSettingsScene(ScenePath, true);
        if (index < 0)
        {
            scenes.Add(entry);
        }
        else
        {
            scenes[index] = entry;
        }

        EditorBuildSettings.scenes = scenes.ToArray();
    }

    private static void FillRect(Texture2D texture, int x, int y, int width, int height, Color color)
    {
        for (var py = y; py < y + height; py++)
        {
            for (var px = x; px < x + width; px++)
            {
                texture.SetPixel(px, py, color);
            }
        }
    }

    private static void DrawCircle(Texture2D texture, Vector2Int center, int radius, Color color)
    {
        for (var y = -radius; y <= radius; y++)
        {
            for (var x = -radius; x <= radius; x++)
            {
                if (x * x + y * y <= radius * radius)
                {
                    texture.SetPixel(center.x + x, center.y + y, color);
                }
            }
        }
    }

    private static void DrawLine(Texture2D texture, Vector2Int start, Vector2Int end, Color color, int thickness)
    {
        var steps = Mathf.Max(Mathf.Abs(end.x - start.x), Mathf.Abs(end.y - start.y));
        for (var i = 0; i <= steps; i++)
        {
            var t = steps == 0 ? 0f : i / (float)steps;
            var point = Vector2Int.RoundToInt(Vector2.Lerp(start, end, t));
            for (var y = -thickness; y <= thickness; y++)
            {
                for (var x = -thickness; x <= thickness; x++)
                {
                    var px = point.x + x;
                    var py = point.y + y;
                    if (px >= 0 && px < texture.width && py >= 0 && py < texture.height)
                    {
                        texture.SetPixel(px, py, color);
                    }
                }
            }
        }
    }
}
