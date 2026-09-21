using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Idempotent builder for the uncollected gold border (Issue #220).
///
/// It creates the shared gold border material and, inside <c>Collectible.prefab</c>, adds the
/// <c>Border</c> child node under <c>Visual_Uncollected</c>. Existing nodes, sprites, scales and
/// sorting values are preserved; only missing structure and missing references are written.
/// </summary>
public static class UncollectedBorderPrefabBuilder
{
    private const string PrefabPath = "Assets/Common/Prefabs/Collectibles/Collectible.prefab";
    private const string VisualRootName = "Visual_Uncollected";
    private const string BorderName = "Border";
    private const string MaterialPath = "Assets/Common/Materials/Sprites/CollectibleGoldBorderSpriteLit.mat";
    private const string ShaderPath = "Assets/Common/Shaders/Sprites/GoldenHighlightSpriteLit.shader";
    private const string MenuPath = "Tools/Collectibles/Ensure Uncollected Border";

    private static readonly Color GoldColor = new(1f, 0.66f, 0.08f, 1f);
    private static readonly Color GoldEmissionColor = new(1f, 0.48f, 0.03f, 1f);
    private static readonly Color GoldShadowColor = new(0.22f, 0.075f, 0.005f, 1f);

    [MenuItem(MenuPath)]
    public static void EnsureUncollectedBorder()
    {
        var material = EnsureMaterial();
        var contents = PrefabUtility.LoadPrefabContents(PrefabPath);
        if (contents == null)
        {
            throw new FileNotFoundException($"缺少预制体 '{PrefabPath}'。");
        }

        var created = false;
        try
        {
            var visual = contents.transform.Find(VisualRootName);
            if (visual == null)
            {
                throw new InvalidDataException($"'{PrefabPath}' 里找不到 '{VisualRootName}' 节点。");
            }

            var visualRenderer = visual.GetComponent<SpriteRenderer>();
            if (visualRenderer == null)
            {
                throw new InvalidDataException($"'{VisualRootName}' 缺少 SpriteRenderer。");
            }

            var border = visual.Find(BorderName);
            if (border == null)
            {
                border = new GameObject(BorderName).transform;
                border.SetParent(visual, false);
                created = true;
            }

            var borderRenderer = border.GetComponent<SpriteRenderer>();
            if (borderRenderer == null)
            {
                borderRenderer = border.gameObject.AddComponent<SpriteRenderer>();
                created = true;
            }

            if (created)
            {
                // Defaults are written only for freshly created structure so artist tweaks survive.
                border.localPosition = Vector3.zero;
                border.localScale = Vector3.one;
                borderRenderer.sortingLayerID = visualRenderer.sortingLayerID;
                borderRenderer.sortingOrder = visualRenderer.sortingOrder - 1;
                borderRenderer.sharedMaterial = material;
                borderRenderer.color = Color.white;
            }

            var borderVisual = border.GetComponent<CollectibleUncollectedBorderVisual>();
            if (borderVisual == null)
            {
                borderVisual = border.gameObject.AddComponent<CollectibleUncollectedBorderVisual>();
                created = true;
            }

            RepairBorderReferences(borderVisual, visualRenderer, borderRenderer, material);
            RepairCollectibleReference(contents, borderVisual);

            PrefabUtility.SaveAsPrefabAsset(contents, PrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(contents);
        }

        AssetDatabase.SaveAssets();
        Verify(material, created);
    }

    private static void RepairBorderReferences(
        CollectibleUncollectedBorderVisual borderVisual,
        SpriteRenderer visualRenderer,
        SpriteRenderer borderRenderer,
        Material material)
    {
        var serialized = new SerializedObject(borderVisual);
        var materialProperty = serialized.FindProperty("borderMaterial");
        if (materialProperty.objectReferenceValue == null)
        {
            materialProperty.objectReferenceValue = material;
        }

        var rendererProperty = serialized.FindProperty("borderRenderer");
        if (rendererProperty.objectReferenceValue == null)
        {
            rendererProperty.objectReferenceValue = borderRenderer;
        }

        var targetProperty = serialized.FindProperty("targetRenderer");
        if (targetProperty.objectReferenceValue == null)
        {
            targetProperty.objectReferenceValue = visualRenderer;
        }

        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void RepairCollectibleReference(GameObject prefabContents, CollectibleUncollectedBorderVisual borderVisual)
    {
        var collectible = prefabContents.GetComponent<Collectible>();
        if (collectible == null)
        {
            return;
        }

        var serialized = new SerializedObject(collectible);
        var property = serialized.FindProperty("uncollectedBorderVisual");
        if (property.objectReferenceValue == null)
        {
            property.objectReferenceValue = borderVisual;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    private static Material EnsureMaterial()
    {
        var existing = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (existing != null)
        {
            return existing;
        }

        var shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
        if (shader == null)
        {
            throw new FileNotFoundException($"缺少 shader '{ShaderPath}'。");
        }

        var folder = Path.GetDirectoryName(MaterialPath)?.Replace('\\', '/');
        if (!string.IsNullOrEmpty(folder) && !AssetDatabase.IsValidFolder(folder))
        {
            throw new InvalidDataException($"材质目录 '{folder}' 不存在。");
        }

        var material = new Material(shader) { name = Path.GetFileNameWithoutExtension(MaterialPath) };
        material.SetColor("_HighlightColor", GoldColor);
        material.SetColor("_ShadowColor", GoldShadowColor);
        material.SetColor("_EmissionColor", GoldEmissionColor);
        material.SetFloat("_HighlightStrength", 1f);
        material.SetFloat("_Brightness", 1f);
        material.SetFloat("_Contrast", 1f);
        material.SetFloat("_Saturation", 1f);
        material.SetFloat("_ShadowStrength", 0f);
        material.SetFloat("_EmissionStrength", 0f);
        material.SetFloat("_AlphaMultiplier", 1f);
        AssetDatabase.CreateAsset(material, MaterialPath);
        return material;
    }

    private static void Verify(Material material, bool created)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        var visual = prefab != null ? prefab.transform.Find(VisualRootName) : null;
        var border = visual != null ? visual.Find(BorderName) : null;
        if (border == null)
        {
            throw new InvalidDataException($"{PrefabPath} 缺少 {VisualRootName}/{BorderName}。");
        }

        var borderVisual = border.GetComponent<CollectibleUncollectedBorderVisual>();
        if (borderVisual == null)
        {
            throw new InvalidDataException($"{VisualRootName}/{BorderName} 缺少 CollectibleUncollectedBorderVisual。");
        }

        var collectibleProperty = new SerializedObject(prefab.GetComponent<Collectible>()).FindProperty("uncollectedBorderVisual");
        if (collectibleProperty.objectReferenceValue != borderVisual)
        {
            throw new InvalidDataException("Collectible.uncollectedBorderVisual 未指向边框组件。");
        }

        Debug.Log(
            $"[CollectibleBorder] 金色边框已就绪：材质 {AssetDatabase.GetAssetPath(material)}，" +
            $"节点 {PrefabPath}#{VisualRootName}/{BorderName}（本次{(created ? "新建" : "已存在，仅修复缺失引用")}）。");
    }
}
