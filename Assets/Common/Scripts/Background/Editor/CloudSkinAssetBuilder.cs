using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

public static class CloudSkinAssetBuilder
{
    private const string SourceAtlasPath = "Assets/Images/Maps/LevelEntry/LevelEntrySprite.png";
    private const string OutputDirectory = "Assets/Images/Maps/LevelEntry/CloudSkins";
    private static readonly Regex CloudSpriteNamePattern = new Regex(
        @"^Cloud_Row(?<row>\d{2})_(?<index>\d+)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    [MenuItem("Tools/Braid Replica/Background/Rebuild Cloud Skins")]
    public static void RebuildCloudSkins()
    {
        var spritesByRow = AssetDatabase.LoadAllAssetsAtPath(SourceAtlasPath)
            .OfType<Sprite>()
            .Select(sprite => new { sprite, match = CloudSpriteNamePattern.Match(sprite.name) })
            .Where(entry => entry.match.Success)
            .GroupBy(entry => entry.match.Groups["row"].Value)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .ToArray();

        if (spritesByRow.Length == 0)
        {
            throw new InvalidOperationException($"No Cloud_RowXX_* sprites were found in '{SourceAtlasPath}'.");
        }

        EnsureFolderExists(OutputDirectory);

        foreach (var group in spritesByRow)
        {
            var skinName = $"Skin{group.Key}";
            var assetPath = $"{OutputDirectory}/{skinName}.asset";
            var skin = AssetDatabase.LoadAssetAtPath<CloudSkin>(assetPath);
            if (skin == null)
            {
                skin = ScriptableObject.CreateInstance<CloudSkin>();
                AssetDatabase.CreateAsset(skin, assetPath);
            }

            var sprites = group
                .OrderBy(entry => int.Parse(entry.match.Groups["index"].Value))
                .ThenBy(entry => entry.sprite.name, StringComparer.Ordinal)
                .Select(entry => entry.sprite)
                .ToArray();
            skin.Configure(skinName, sprites);
            EditorUtility.SetDirty(skin);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[{nameof(CloudSkinAssetBuilder)}] Rebuilt {spritesByRow.Length} Cloud Skin assets from '{SourceAtlasPath}'.");
    }

    private static void EnsureFolderExists(string assetFolder)
    {
        if (AssetDatabase.IsValidFolder(assetFolder))
        {
            return;
        }

        var parentFolder = Path.GetDirectoryName(assetFolder)?.Replace('\\', '/');
        var folderName = Path.GetFileName(assetFolder);
        if (string.IsNullOrEmpty(parentFolder) || string.IsNullOrEmpty(folderName))
        {
            throw new InvalidOperationException($"Invalid asset folder path '{assetFolder}'.");
        }

        EnsureFolderExists(parentFolder);
        AssetDatabase.CreateFolder(parentFolder, folderName);
    }
}
