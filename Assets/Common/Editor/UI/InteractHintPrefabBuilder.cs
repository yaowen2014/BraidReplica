using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Builds the interaction hint assets for Issue #218:
/// the shared hint prefab, the two variants (time rewind / door), the Resources-backed
/// catalog the runtime service loads, and the player's HintSocket anchor.
///
/// Non-destructive: existing prefabs are loaded and only missing structure is added, so
/// artist tweaks (scale, offsets, sprite swaps) survive a rebuild.
/// </summary>
public static class InteractHintPrefabBuilder
{
    private const string AtlasPath = "Assets/Images/Maps/Common/InteractHintSprite.png";
    private const string SpriteBackgroundName = "InteractHintSprite_14";
    private const string SpriteDoorKeyName = "InteractHintSprite_16";
    private const string FontPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset";
    private const string PrefabFolder = "Assets/Common/Prefabs/UI";
    private const string BasePrefabPath = PrefabFolder + "/InteractHint.prefab";
    private const string TimeRewindPrefabPath = PrefabFolder + "/TimeRewindInteractHint.prefab";
    private const string DoorPrefabPath = PrefabFolder + "/DoorInteractHint.prefab";
    // Lever hints get their own asset so the styling can diverge later; it starts out identical to
    // the door hint (same up-key icon, no label).
    private const string LeverPrefabPath = PrefabFolder + "/LeverInteractHint.prefab";
    private const string CatalogFolder = "Assets/Common/Resources/UI";
    private const string CatalogPath = CatalogFolder + "/InteractHintCatalog.asset";
    private const string PlayerPrefabPath = "Assets/Common/Prefabs/Characters/Player.prefab";
    private const string HintSocketName = "HintSocket";
    private const string TimeRewindText = "SHIFT";
    private const int HintSortingOrder = 2000;
    private const string MenuPath = "Tools/UI/Build Interact Hint Prefabs";

    [MenuItem(MenuPath)]
    public static void BuildOrUpdate()
    {
        var backgroundSprite = LoadSprite(SpriteBackgroundName);
        var doorKeySprite = LoadSprite(SpriteDoorKeyName);
        var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        if (backgroundSprite == null || doorKeySprite == null || font == null)
        {
            throw new FileNotFoundException(
                $"InteractHint 需要 '{AtlasPath}' 的子图 {SpriteBackgroundName}/{SpriteDoorKeyName} 与字体 '{FontPath}'。");
        }

        EnsureFolder(PrefabFolder);
        EnsureFolder(CatalogFolder);

        BuildBasePrefab(font);
        var basePrefabObject = AssetDatabase.LoadAssetAtPath<GameObject>(BasePrefabPath);
        if (basePrefabObject == null)
        {
            throw new InvalidDataException($"无法创建 {BasePrefabPath}。");
        }

        var timeRewindPrefab = BuildVariant(TimeRewindPrefabPath, basePrefabObject, backgroundSprite, TimeRewindText, hideLabel: false);
        var doorPrefab = BuildVariant(DoorPrefabPath, basePrefabObject, doorKeySprite, string.Empty, hideLabel: true);
        var leverPrefab = BuildVariant(LeverPrefabPath, basePrefabObject, doorKeySprite, string.Empty, hideLabel: true);
        UpdateCatalog(timeRewindPrefab, doorPrefab, leverPrefab);
        EnsurePlayerHintSocket();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Verify(backgroundSprite, doorKeySprite);
    }

    private static InteractHint BuildBasePrefab(TMP_FontAsset font)
    {
        var existing = AssetDatabase.LoadAssetAtPath<GameObject>(BasePrefabPath);
        if (existing != null)
        {
            var contents = PrefabUtility.LoadPrefabContents(BasePrefabPath);
            try
            {
                EnsureStructure(contents, font);
                PrefabUtility.SaveAsPrefabAsset(contents, BasePrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }

            return AssetDatabase.LoadAssetAtPath<InteractHint>(BasePrefabPath);
        }

        var root = new GameObject("InteractHint");
        try
        {
            root.AddComponent<InteractHint>();
            EnsureStructure(root, font);
            PrefabUtility.SaveAsPrefabAsset(root, BasePrefabPath);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }

        return AssetDatabase.LoadAssetAtPath<InteractHint>(BasePrefabPath);
    }

    private static InteractHint BuildVariant(
        string variantPath,
        GameObject basePrefab,
        Sprite sprite,
        string labelText,
        bool hideLabel)
    {
        var existing = AssetDatabase.LoadAssetAtPath<GameObject>(variantPath);
        var contents = existing != null
            ? PrefabUtility.LoadPrefabContents(variantPath)
            : PrefabUtility.InstantiatePrefab(basePrefab) as GameObject;
        if (contents == null)
        {
            throw new InvalidDataException($"无法创建 {variantPath}。");
        }

        try
        {
            contents.name = Path.GetFileNameWithoutExtension(variantPath);
            var background = contents.transform.Find(BackgroundName);
            var backgroundRenderer = background != null ? background.GetComponent<SpriteRenderer>() : null;
            if (backgroundRenderer != null && backgroundRenderer.sprite == null)
            {
                // Only fills in a missing sprite so a hand-picked artwork stays.
                backgroundRenderer.sprite = sprite;
                CenterOnSprite(background, sprite);
            }

            var label = contents.transform.Find(LabelName);
            if (label != null)
            {
                label.gameObject.SetActive(!hideLabel);
                var text = label.GetComponent<TMP_Text>();
                if (text != null && !string.IsNullOrEmpty(labelText))
                {
                    text.text = labelText;
                }
            }

            PrefabUtility.SaveAsPrefabAsset(contents, variantPath);
        }
        finally
        {
            if (existing != null)
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
            else
            {
                Object.DestroyImmediate(contents);
            }
        }

        return AssetDatabase.LoadAssetAtPath<InteractHint>(variantPath);
    }

    private const string BackgroundName = "Background";
    private const string LabelName = "Label";

    private static void EnsureStructure(GameObject root, TMP_FontAsset font)
    {
        if (root.GetComponent<InteractHint>() == null)
        {
            root.AddComponent<InteractHint>();
        }

        var background = root.transform.Find(BackgroundName);
        if (background == null)
        {
            background = new GameObject(BackgroundName).transform;
            background.SetParent(root.transform, false);
        }

        var backgroundRenderer = background.GetComponent<SpriteRenderer>();
        var createdBackgroundRenderer = backgroundRenderer == null;
        if (backgroundRenderer == null)
        {
            backgroundRenderer = background.gameObject.AddComponent<SpriteRenderer>();
        }

        if (createdBackgroundRenderer)
        {
            backgroundRenderer.sortingOrder = HintSortingOrder;
        }

        var label = root.transform.Find(LabelName);
        if (label == null)
        {
            label = new GameObject(LabelName).transform;
            label.SetParent(root.transform, false);
        }

        var textComponent = label.GetComponent<TextMeshPro>();
        var createdText = textComponent == null;
        if (textComponent == null)
        {
            textComponent = label.gameObject.AddComponent<TextMeshPro>();
        }

        if (createdText)
        {
            // Defaults are applied only to freshly created components so artist edits survive.
            textComponent.font = font;
            textComponent.fontSize = 6f;
            textComponent.alignment = TextAlignmentOptions.Center;
            textComponent.color = new Color(0.20f, 0.15f, 0.10f, 1f);
        }

        if (createdText && textComponent.renderer != null)
        {
            textComponent.renderer.sortingOrder = HintSortingOrder + 1;
        }
    }

    /// <summary>
    /// The atlas sprites use a bottom-left pivot, so the visual children are offset to keep
    /// the artwork centred on the hint root (which the service positions at the socket).
    /// </summary>
    private static void CenterOnSprite(Transform child, Sprite sprite)
    {
        if (child == null || sprite == null)
        {
            return;
        }

        var bounds = sprite.bounds;
        child.localPosition = new Vector3(
            -(bounds.min.x + bounds.max.x) * 0.5f,
            -(bounds.min.y + bounds.max.y) * 0.5f,
            0f);
    }

    private static void UpdateCatalog(InteractHint timeRewindPrefab, InteractHint doorPrefab, InteractHint leverPrefab)
    {
        var catalog = AssetDatabase.LoadAssetAtPath<InteractHintCatalog>(CatalogPath);
        if (catalog == null)
        {
            catalog = ScriptableObject.CreateInstance<InteractHintCatalog>();
            AssetDatabase.CreateAsset(catalog, CatalogPath);
        }

        var serialized = new SerializedObject(catalog);
        serialized.FindProperty("timeRewindHintPrefab").objectReferenceValue = timeRewindPrefab;
        serialized.FindProperty("doorHintPrefab").objectReferenceValue = doorPrefab;
        serialized.FindProperty("leverHintPrefab").objectReferenceValue = leverPrefab;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void EnsurePlayerHintSocket()
    {
        var contents = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
        if (contents == null)
        {
            throw new FileNotFoundException($"缺少玩家预制体 '{PlayerPrefabPath}'。");
        }

        try
        {
            if (contents.transform.Find(HintSocketName) == null)
            {
                var socket = new GameObject(HintSocketName).transform;
                socket.SetParent(contents.transform, false);
                socket.localPosition = new Vector3(0f, 0.85f, 0f);
                PrefabUtility.SaveAsPrefabAsset(contents, PlayerPrefabPath);
                Debug.Log($"[InteractHint] 已在玩家预制体上新增 {HintSocketName}（位置可由美术调整）。");
            }
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(contents);
        }
    }

    private static Sprite LoadSprite(string spriteName)
    {
        return AssetDatabase.LoadAllAssetsAtPath(AtlasPath)
            .OfType<Sprite>()
            .FirstOrDefault(sprite => sprite.name == spriteName);
    }

    private static void EnsureFolder(string folderPath)
    {
        if (AssetDatabase.IsValidFolder(folderPath))
        {
            return;
        }

        var parent = Path.GetDirectoryName(folderPath)?.Replace('\\', '/');
        var leaf = Path.GetFileName(folderPath);
        if (!string.IsNullOrEmpty(parent))
        {
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }

    private static void Verify(Sprite backgroundSprite, Sprite doorKeySprite)
    {
        var timeRewind = AssetDatabase.LoadAssetAtPath<InteractHint>(TimeRewindPrefabPath);
        var door = AssetDatabase.LoadAssetAtPath<InteractHint>(DoorPrefabPath);
        var catalog = AssetDatabase.LoadAssetAtPath<InteractHintCatalog>(CatalogPath);
        if (timeRewind == null || door == null || catalog == null ||
            catalog.TimeRewindHintPrefab != timeRewind || catalog.DoorHintPrefab != door)
        {
            throw new InvalidDataException("InteractHint 预制体或 catalog 生成失败。");
        }

        Debug.Log(
            $"[InteractHint] 资产已生成/更新：{BasePrefabPath}、{TimeRewindPrefabPath}（{backgroundSprite.name} + '{TimeRewindText}'）、" +
            $"{DoorPrefabPath}（{doorKeySprite.name}）、{CatalogPath}");
    }
}
