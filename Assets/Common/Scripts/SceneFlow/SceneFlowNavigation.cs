public static class SceneFlowNavigation
{
    public static bool TryValidateTransition(
        MapDefinition source,
        MapDefinition target,
        SceneFlowEntryReason entryReason,
        out string error)
    {
        if (target == null)
        {
            error = "Target map is missing.";
            return false;
        }

        if (entryReason == SceneFlowEntryReason.NewGame)
        {
            if (target.MapType == MapType.MainEntry)
            {
                error = string.Empty;
                return true;
            }

            error = $"New game can only enter the MainEntry map, but target '{target.MapId}' is invalid.";
            return false;
        }

        if (source == null)
        {
            error = "The active scene is not registered in SceneFlowCatalog.";
            return false;
        }

        if (source.MapType == MapType.MainEntry && target.MapType == MapType.World)
        {
            error = string.Empty;
            return true;
        }

        if (source.MapType == MapType.World && target.MapType == MapType.MainEntry &&
            entryReason == SceneFlowEntryReason.Door)
        {
            error = string.Empty;
            return true;
        }

        // A door inside a level may leave its world and land on the Main scene door of that
        // world (WorldExitDoor). Symmetric with the World -> MainEntry rule above: only door
        // transitions are allowed, portals and system-menu routes stay rejected.
        if (source.MapType == MapType.Level && target.MapType == MapType.MainEntry &&
            entryReason == SceneFlowEntryReason.Door)
        {
            error = string.Empty;
            return true;
        }

        if (source.MapType == MapType.World && target.MapType == MapType.Level && target.WorldId == source.WorldId)
        {
            error = string.Empty;
            return true;
        }

        if (source.MapType == MapType.Level && target.MapType == MapType.World && source.WorldId == target.WorldId)
        {
            error = string.Empty;
            return true;
        }

        if (source.MapType == MapType.Level && target.MapType == MapType.Level && entryReason == SceneFlowEntryReason.Door)
        {
            error = string.Empty;
            return true;
        }

        error = $"Illegal scene-flow route: {source.MapType} '{source.MapId}' -> {target.MapType} '{target.MapId}' ({entryReason}).";
        return false;
    }
}
