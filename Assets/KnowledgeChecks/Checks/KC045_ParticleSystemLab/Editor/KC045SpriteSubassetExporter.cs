using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Exports a selected source-texture Sprite subasset as an independent PNG next
/// to the source image. This is intended for assigning an individual atlas cell
/// to KC045's Appearance particle material.
/// </summary>
public static class KC045SpriteSubassetExporter
{
    private const string MenuPath = "Tools/KC045/Export Selected Sprite to PNG";

    [MenuItem(MenuPath)]
    private static void ExportSelectedSprite()
    {
        var selectedSprite = Selection.activeObject as Sprite;
        if (selectedSprite == null)
        {
            EditorUtility.DisplayDialog("KC045 Sprite Export", "Please select a Sprite subasset in the Project window.", "OK");
            return;
        }

        if (selectedSprite.packed)
        {
            EditorUtility.DisplayDialog(
                "KC045 Sprite Export",
                "The selected Sprite is packed in a Sprite Atlas. Select the matching Sprite under the original source texture instead.",
                "OK");
            return;
        }

        var sourcePath = AssetDatabase.GetAssetPath(selectedSprite);
        var sourceImporter = AssetImporter.GetAtPath(sourcePath) as TextureImporter;
        if (sourceImporter == null || !sourcePath.StartsWith("Assets/"))
        {
            EditorUtility.DisplayDialog("KC045 Sprite Export", "The selected Sprite does not come from an editable project texture.", "OK");
            return;
        }

        var originalReadable = sourceImporter.isReadable;
        try
        {
            EditorUtility.DisplayProgressBar("KC045 Sprite Export", "Reading source texture…", 0.25f);
            if (!originalReadable)
            {
                sourceImporter.isReadable = true;
                sourceImporter.SaveAndReimport();
            }

            var sprite = ResolveSprite(sourcePath, selectedSprite.name);
            var sourceTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(sourcePath);
            if (sprite == null || sourceTexture == null)
            {
                throw new InvalidDataException("The source Sprite or texture could not be reloaded.");
            }

            var rect = sprite.rect;
            var x = Mathf.RoundToInt(rect.x);
            var y = Mathf.RoundToInt(rect.y);
            var width = Mathf.RoundToInt(rect.width);
            var height = Mathf.RoundToInt(rect.height);
            if (x < 0 || y < 0 || width <= 0 || height <= 0 || x + width > sourceTexture.width || y + height > sourceTexture.height)
            {
                throw new InvalidDataException("The Sprite rect is outside the source texture bounds.");
            }

            EditorUtility.DisplayProgressBar("KC045 Sprite Export", "Cropping Sprite pixels…", 0.6f);
            var croppedTexture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            croppedTexture.SetPixels(sourceTexture.GetPixels(x, y, width, height));
            croppedTexture.Apply(false, false);
            var pngBytes = croppedTexture.EncodeToPNG();
            Object.DestroyImmediate(croppedTexture);

            var outputPath = CreateOutputPath(sourcePath, sprite.name);
            File.WriteAllBytes(outputPath, pngBytes);
            AssetDatabase.ImportAsset(outputPath, ImportAssetOptions.ForceUpdate);
            ConfigureExportImporter(outputPath);
            Selection.activeObject = AssetDatabase.LoadAssetAtPath<Texture2D>(outputPath);
            EditorGUIUtility.PingObject(Selection.activeObject);
            Debug.Log("KC045 exported Sprite '" + sprite.name + "' to " + outputPath);
        }
        catch (System.Exception exception)
        {
            Debug.LogException(exception);
            EditorUtility.DisplayDialog("KC045 Sprite Export", "Export failed. See the Console for details.\n\n" + exception.Message, "OK");
        }
        finally
        {
            if (!originalReadable)
            {
                sourceImporter.isReadable = false;
                sourceImporter.SaveAndReimport();
            }

            EditorUtility.ClearProgressBar();
        }
    }

    [MenuItem(MenuPath, true)]
    private static bool ValidateExportSelectedSprite()
    {
        return !EditorApplication.isPlaying && Selection.activeObject is Sprite;
    }

    private static Sprite ResolveSprite(string sourcePath, string spriteName)
    {
        return AssetDatabase.LoadAllAssetsAtPath(sourcePath)
            .OfType<Sprite>()
            .FirstOrDefault(candidate => candidate.name == spriteName);
    }

    private static string CreateOutputPath(string sourcePath, string spriteName)
    {
        var directory = Path.GetDirectoryName(sourcePath)?.Replace('\\', '/') ?? "Assets";
        var sourceName = Path.GetFileNameWithoutExtension(sourcePath);
        var sanitizedSpriteName = SanitizeFileName(spriteName);
        var requestedPath = directory + "/" + sourceName + "_" + sanitizedSpriteName + ".png";
        return AssetDatabase.GenerateUniqueAssetPath(requestedPath);
    }

    private static void ConfigureExportImporter(string outputPath)
    {
        var importer = AssetImporter.GetAtPath(outputPath) as TextureImporter;
        if (importer == null)
        {
            throw new InvalidDataException("The exported PNG could not be imported as a texture.");
        }

        importer.textureType = TextureImporterType.Default;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.SaveAndReimport();
    }

    private static string SanitizeFileName(string fileName)
    {
        var sanitized = fileName;
        foreach (var invalidCharacter in Path.GetInvalidFileNameChars())
        {
            sanitized = sanitized.Replace(invalidCharacter, '_');
        }

        return string.IsNullOrWhiteSpace(sanitized) ? "Sprite" : sanitized;
    }
}
