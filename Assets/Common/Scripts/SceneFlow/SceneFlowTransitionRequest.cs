public enum SceneFlowEntryReason
{
    Portal = 0,
    Door = 1,
    SystemMenu = 2,
    NewGame = 3
}

public readonly struct SceneFlowTransitionRequest
{
    public SceneFlowTransitionRequest(
        string targetMapId,
        SceneFlowEntryReason entryReason,
        string targetDoorId = "",
        string targetSpawnPointId = "",
        string sourceDoorId = "",
        string sourceDoorName = "")
    {
        TargetMapId = targetMapId?.Trim() ?? string.Empty;
        EntryReason = entryReason;
        TargetDoorId = targetDoorId?.Trim() ?? string.Empty;
        TargetSpawnPointId = targetSpawnPointId?.Trim() ?? string.Empty;
        SourceDoorId = sourceDoorId?.Trim() ?? string.Empty;
        SourceDoorName = sourceDoorName?.Trim() ?? string.Empty;
    }

    public string TargetMapId { get; }
    public SceneFlowEntryReason EntryReason { get; }
    public string TargetDoorId { get; }
    public string TargetSpawnPointId { get; }
    public string SourceDoorId { get; }
    public string SourceDoorName { get; }
}
