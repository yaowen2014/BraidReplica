using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Builds the WorldExitDoor prefab: a variant of WorldDoor, so it keeps the world door
/// appearance, with the LevelDoor switched to runtime world-exit targeting (leave the
/// current world and land on the Main scene door of that world).
///
/// Non-destructive: when the prefab already exists it is loaded, only the explicitly
/// managed LevelDoor fields are rewritten, and every other override is preserved.
/// </summary>
public static class WorldExitDoorPrefabBuilder
{
    private const string SourcePrefabPath = "Assets/Common/Prefabs/LevelFlow/WorldDoor.prefab";
    private const string TargetPrefabPath = "Assets/Common/Prefabs/LevelFlow/WorldExitDoor.prefab";
    private const string PrefabRootName = "WorldExitDoor";
    private const string MenuPath = "Tools/Doors/Build WorldExitDoor Prefab";

    [MenuItem(MenuPath)]
    public static void BuildOrUpdate()
    {
        var sourcePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SourcePrefabPath);
        if (sourcePrefab == null)
        {
            throw new FileNotFoundException($"WorldExitDoor 需要 '{SourcePrefabPath}' 作为外观来源。");
        }

        var existingPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(TargetPrefabPath);
        if (existingPrefab != null)
        {
            UpdateExistingPrefab();
        }
        else
        {
            CreatePrefabFromSource(sourcePrefab);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Verify();
    }

    private static void CreatePrefabFromSource(GameObject sourcePrefab)
    {
        var instance = PrefabUtility.InstantiatePrefab(sourcePrefab) as GameObject;
        if (instance == null)
        {
            throw new InvalidDataException($"无法实例化 '{SourcePrefabPath}'。");
        }

        try
        {
            instance.name = PrefabRootName;
            var door = instance.GetComponentInChildren<LevelDoor>(true);
            if (door == null)
            {
                throw new InvalidDataException($"'{SourcePrefabPath}' 上没有 LevelDoor 组件。");
            }

            ApplyManagedFields(door);
            // Saving an instance of WorldDoor.prefab to a new path produces a variant,
            // so the world door appearance stays linked to the source prefab.
            PrefabUtility.SaveAsPrefabAsset(instance, TargetPrefabPath);
        }
        finally
        {
            Object.DestroyImmediate(instance);
        }
    }

    private static void UpdateExistingPrefab()
    {
        var contents = PrefabUtility.LoadPrefabContents(TargetPrefabPath);
        try
        {
            var door = contents.GetComponentInChildren<LevelDoor>(true);
            if (door == null)
            {
                throw new InvalidDataException($"'{TargetPrefabPath}' 上没有 LevelDoor 组件。");
            }

            ApplyManagedFields(door);
            PrefabUtility.SaveAsPrefabAsset(contents, TargetPrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(contents);
        }
    }

    private static void ApplyManagedFields(LevelDoor door)
    {
        var serializedDoor = new SerializedObject(door);
        serializedDoor.FindProperty("targetMode").enumValueIndex = (int)LevelDoorTargetMode.WorldExit;
        serializedDoor.FindProperty("doorRole").enumValueIndex = (int)DoorEndpointRole.Exit;
        serializedDoor.FindProperty("targetDoorRole").enumValueIndex = (int)DoorEndpointRole.Entry;
        // The destination is inferred at runtime; explicit targets must stay empty so the
        // prefab cannot point somewhere else by accident.
        serializedDoor.FindProperty("targetMapId").stringValue = string.Empty;
        serializedDoor.FindProperty("targetDoorId").stringValue = string.Empty;
        serializedDoor.FindProperty("targetLevel").stringValue = string.Empty;
        serializedDoor.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void Verify()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(TargetPrefabPath);
        if (prefab == null)
        {
            throw new InvalidDataException($"'{TargetPrefabPath}' 生成失败。");
        }

        var door = prefab.GetComponentInChildren<LevelDoor>(true);
        var kind = DoorIdGenerationPolicy.GetKind(door);
        if (door == null || kind != DoorIdGenerationKind.WorldExitDoor ||
            door.TargetMode != LevelDoorTargetMode.WorldExit)
        {
            throw new InvalidDataException(
                $"'{TargetPrefabPath}' 校验失败：kind={kind} targetMode={door?.TargetMode.ToString() ?? "missing"}。");
        }

        Debug.Log($"[WorldExitDoor] 预制体已生成/更新：{TargetPrefabPath}（kind={kind}, targetMode={door.TargetMode}）");
    }
}
