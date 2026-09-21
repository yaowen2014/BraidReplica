using System;
using System.IO;
using UnityEditor;

public enum DoorIdGenerationKind
{
    Custom,
    LevelEntryDoor,
    WorldLevelDoor,
    WorldDoor,
    WorldExitDoor
}

public static class DoorIdGenerationPolicy
{
    private const string LevelEntryDoorPrefabName = "LevelEntryDoor";
    private const string WorldDoorPrefabName = "WorldDoor";
    private const string WorldExitDoorPrefabName = "WorldExitDoor";

    public static DoorIdGenerationKind GetKind(LevelDoor door)
    {
        if (door == null)
        {
            return DoorIdGenerationKind.Custom;
        }

        var prefabPath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(door.gameObject);
        if (string.IsNullOrWhiteSpace(prefabPath))
        {
            var source = PrefabUtility.GetCorrespondingObjectFromSource(door.gameObject);
            prefabPath = source == null ? string.Empty : AssetDatabase.GetAssetPath(source);
        }

        var prefabName = Path.GetFileNameWithoutExtension(prefabPath);
        if (string.Equals(prefabName, LevelEntryDoorPrefabName, StringComparison.Ordinal))
        {
            return DoorIdGenerationKind.LevelEntryDoor;
        }

        if (string.Equals(prefabName, WorldDoorPrefabName, StringComparison.Ordinal))
        {
            return DoorIdGenerationKind.WorldDoor;
        }

        // WorldExitDoor shares the world door appearance but its destination is resolved
        // at runtime from the current scene, so it gets its own kind.
        if (string.Equals(prefabName, WorldExitDoorPrefabName, StringComparison.Ordinal))
        {
            return DoorIdGenerationKind.WorldExitDoor;
        }

        if (prefabName.StartsWith("World", StringComparison.Ordinal) &&
            prefabName.EndsWith("-Level-Door", StringComparison.Ordinal))
        {
            return DoorIdGenerationKind.WorldLevelDoor;
        }

        return DoorIdGenerationKind.Custom;
    }

    public static DoorEndpointRole GetEffectiveRole(LevelDoor door)
    {
        return GetKind(door) == DoorIdGenerationKind.LevelEntryDoor
            ? DoorEndpointRole.Entry
            : door != null ? door.DoorRole : DoorEndpointRole.Custom;
    }

    public static bool TryGetGeneratedDoorId(
        LevelDoor door,
        SceneFlowCatalog catalog,
        MapDefinition sourceMap,
        out string generatedDoorId,
        out string error)
    {
        return TryGetGeneratedDoorId(door, catalog, sourceMap, GetEffectiveRole(door), out generatedDoorId, out error);
    }

    public static bool TryGetGeneratedDoorId(
        LevelDoor door,
        SceneFlowCatalog catalog,
        MapDefinition sourceMap,
        DoorEndpointRole role,
        out string generatedDoorId,
        out string error)
    {
        generatedDoorId = string.Empty;
        error = string.Empty;
        if (door == null)
        {
            error = "LevelDoor is missing.";
            return false;
        }

        var kind = GetKind(door);
        switch (kind)
        {
            case DoorIdGenerationKind.Custom:
                return false;

            case DoorIdGenerationKind.LevelEntryDoor:
                if (catalog == null || !catalog.TryGetMap(door.TargetMapId, out var targetLevelMap))
                {
                    error = "LevelEntryDoor requires a valid Target Map to generate its Door ID.";
                    return false;
                }

                return LevelDoor.TryGetGeneratedDoorId(targetLevelMap.MapId, DoorEndpointRole.Entry, out generatedDoorId);

            case DoorIdGenerationKind.WorldLevelDoor:
                if (role == DoorEndpointRole.Custom)
                {
                    return false;
                }

                if (sourceMap == null)
                {
                    error = "World*-Level-Door requires its scene to be registered in SceneFlowCatalog.";
                    return false;
                }

                return LevelDoor.TryGetGeneratedDoorId(sourceMap.MapId, role, out generatedDoorId);

            case DoorIdGenerationKind.WorldExitDoor:
                if (role == DoorEndpointRole.Custom)
                {
                    return false;
                }

                if (sourceMap == null)
                {
                    error = "WorldExitDoor requires its scene to be registered in SceneFlowCatalog.";
                    return false;
                }

                // The door id describes this endpoint (the current map); the destination is
                // inferred at runtime from the current world, never from this id.
                return LevelDoor.TryGetGeneratedDoorId(sourceMap.MapId, role, out generatedDoorId);

            case DoorIdGenerationKind.WorldDoor:
                if (role == DoorEndpointRole.Custom)
                {
                    return false;
                }

                if (catalog == null || !catalog.TryGetMap(door.TargetMapId, out var targetWorldMap))
                {
                    error = "WorldDoor requires a valid Target Map to generate its Door ID.";
                    return false;
                }

                if (targetWorldMap.MapType != MapType.World || targetWorldMap.WorldId <= 0)
                {
                    error = $"WorldDoor Target Map '{targetWorldMap.MapId}' must be a World map with a positive WorldId.";
                    return false;
                }

                return LevelDoor.TryGetGeneratedDoorId($"world{targetWorldMap.WorldId}", role, out generatedDoorId);

            default:
                return false;
        }
    }

    public static DoorEndpointRole InferRole(LevelDoor door, SceneFlowCatalog catalog, MapDefinition sourceMap)
    {
        var kind = GetKind(door);
        if (kind == DoorIdGenerationKind.LevelEntryDoor)
        {
            return string.IsNullOrWhiteSpace(door.TargetMapId) ? DoorEndpointRole.Custom : DoorEndpointRole.Entry;
        }

        if (kind == DoorIdGenerationKind.WorldLevelDoor)
        {
            return InferRoleFromMapId(sourceMap?.MapId, door.DoorId);
        }

        if (kind == DoorIdGenerationKind.WorldExitDoor)
        {
            return InferRoleFromMapId(sourceMap?.MapId, door.DoorId);
        }

        if (kind == DoorIdGenerationKind.WorldDoor && catalog != null && catalog.TryGetMap(door.TargetMapId, out var targetMap) &&
            targetMap.MapType == MapType.World && targetMap.WorldId > 0)
        {
            var targetWorldId = $"world{targetMap.WorldId}";
            var role = InferRoleFromMapId(targetWorldId, door.DoorId);
            return role != DoorEndpointRole.Custom
                ? role
                : InferRoleFromMapId(targetWorldId, door.TargetDoorId);
        }

        return DoorEndpointRole.Custom;
    }

    public static string GetDisplayName(DoorIdGenerationKind kind)
    {
        return kind switch
        {
            DoorIdGenerationKind.LevelEntryDoor => "LevelEntryDoor: {TargetMapId}_entry",
            DoorIdGenerationKind.WorldLevelDoor => "World*-Level-Door: {CurrentMapId}_{DoorPurpose}",
            DoorIdGenerationKind.WorldDoor => "WorldDoor: world{TargetWorldId}_{DoorPurpose}",
            DoorIdGenerationKind.WorldExitDoor => "WorldExitDoor: {CurrentMapId}_{DoorPurpose}（目标由当前 World 运行时推断）",
            _ => "Custom Door ID"
        };
    }

    private static DoorEndpointRole InferRoleFromMapId(string mapId, string doorId)
    {
        if (LevelDoor.TryGetGeneratedDoorId(mapId, DoorEndpointRole.Entry, out var entryId) &&
            string.Equals(entryId, doorId?.Trim(), StringComparison.Ordinal))
        {
            return DoorEndpointRole.Entry;
        }

        if (LevelDoor.TryGetGeneratedDoorId(mapId, DoorEndpointRole.Exit, out var exitId) &&
            string.Equals(exitId, doorId?.Trim(), StringComparison.Ordinal))
        {
            return DoorEndpointRole.Exit;
        }

        return DoorEndpointRole.Custom;
    }
}
