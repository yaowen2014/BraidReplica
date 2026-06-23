using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class ProjectileCannonSmokeAssetUtility
{
    public const string SmokeEffectPrefabPath = "Assets/Common/Prefabs/Effects/ProjectileCannonMuzzleSmoke.prefab";
    public const string ProjectileCannonPrefabPath = "Assets/Common/Prefabs/Devices/ProjectileCannon.prefab";

    private const string SmokeSpriteSheetPath = "Assets/Images/CannonSprite.png";
    private static readonly string[] SmokeSpriteNames = { "SmokePiece_0", "SmokePiece_1", "SmokePiece_2" };

    public static CannonMuzzleSmokeEffect BuildOrRebuildSmokeEffectPrefab()
    {
        Directory.CreateDirectory("Assets/Common/Prefabs/Effects");

        var smokeSprites = LoadSmokeSprites();
        var root = new GameObject("ProjectileCannonMuzzleSmoke");
        var smokeEffect = root.AddComponent<CannonMuzzleSmokeEffect>();
        var serializedObject = new SerializedObject(smokeEffect);

        var smokeSpritesProperty = serializedObject.FindProperty("smokeSprites");
        smokeSpritesProperty.arraySize = smokeSprites.Length;
        for (var i = 0; i < smokeSprites.Length; i++)
        {
            smokeSpritesProperty.GetArrayElementAtIndex(i).objectReferenceValue = smokeSprites[i];
        }

        serializedObject.FindProperty("pieceCount").intValue = 6;
        serializedObject.FindProperty("duration").floatValue = 0.45f;
        serializedObject.FindProperty("spawnRadius").floatValue = 0.12f;
        serializedObject.FindProperty("outwardDistanceRange").vector2Value = new Vector2(0.2f, 0.75f);
        serializedObject.FindProperty("lateralDistanceRange").vector2Value = new Vector2(-0.18f, 0.18f);
        serializedObject.FindProperty("riseDistanceRange").vector2Value = new Vector2(0.08f, 0.4f);
        serializedObject.FindProperty("startScaleRange").vector2Value = new Vector2(0.55f, 0.9f);
        serializedObject.FindProperty("endScaleMultiplierRange").vector2Value = new Vector2(1.2f, 1.75f);
        serializedObject.FindProperty("startAlphaRange").vector2Value = new Vector2(0.65f, 0.9f);
        serializedObject.FindProperty("rotationDeltaRange").vector2Value = new Vector2(-18f, 18f);
        serializedObject.FindProperty("sortingLayerName").stringValue = "Default";
        serializedObject.FindProperty("sortingOrder").intValue = 6;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, SmokeEffectPrefabPath);
        Object.DestroyImmediate(root);
        return prefab.GetComponent<CannonMuzzleSmokeEffect>();
    }

    public static void ConfigureProjectileCannonSpawner(SerializedObject serializedObject, CannonMuzzleSmokeEffect smokeEffectPrefab)
    {
        serializedObject.FindProperty("enableMuzzleSmoke").boolValue = smokeEffectPrefab != null;
        serializedObject.FindProperty("muzzleSmokeEffectPrefab").objectReferenceValue = smokeEffectPrefab;
        serializedObject.FindProperty("muzzleSmokeLocalOffset").vector3Value = Vector3.zero;
    }

    public static void ConfigureCommonProjectileCannonPrefab(CannonMuzzleSmokeEffect smokeEffectPrefab)
    {
        var root = PrefabUtility.LoadPrefabContents(ProjectileCannonPrefabPath);
        try
        {
            var spawner = root.GetComponent<ProjectileCannonSpawner>();
            if (spawner == null)
            {
                throw new FileNotFoundException($"Missing ProjectileCannonSpawner on prefab: {ProjectileCannonPrefabPath}");
            }

            var serializedObject = new SerializedObject(spawner);
            ConfigureProjectileCannonSpawner(serializedObject, smokeEffectPrefab);
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, ProjectileCannonPrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static Sprite[] LoadSmokeSprites()
    {
        var sprites = AssetDatabase.LoadAllAssetsAtPath(SmokeSpriteSheetPath)
            .OfType<Sprite>()
            .Where(sprite => SmokeSpriteNames.Contains(sprite.name))
            .OrderBy(sprite => System.Array.IndexOf(SmokeSpriteNames, sprite.name))
            .ToArray();

        if (sprites.Length != SmokeSpriteNames.Length)
        {
            throw new FileNotFoundException($"Missing smoke sprites in sheet: {SmokeSpriteSheetPath}");
        }

        return sprites;
    }
}
