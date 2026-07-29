public static class LevelTransitionContext
{
    public enum EntryReason
    {
        None = 0,
        Door = 1,
        Portal = 2,
        SystemMenu = 3,
        NewGame = 4
    }

    public readonly struct TransitionData
    {
        public TransitionData(
            EntryReason entryReason,
            string sourceLevel,
            string sourceDoorId,
            string sourceDoorName,
            string targetLevel,
            string targetDoorId,
            string sourceMapId = "",
            string targetMapId = "",
            string targetSpawnPointId = "")
        {
            EntryReason = entryReason;
            SourceLevel = sourceLevel ?? string.Empty;
            SourceDoorId = sourceDoorId ?? string.Empty;
            SourceDoorName = sourceDoorName ?? string.Empty;
            TargetLevel = targetLevel ?? string.Empty;
            TargetDoorId = targetDoorId ?? string.Empty;
            SourceMapId = sourceMapId ?? string.Empty;
            TargetMapId = targetMapId ?? string.Empty;
            TargetSpawnPointId = targetSpawnPointId ?? string.Empty;
        }

        public EntryReason EntryReason { get; }
        public string SourceLevel { get; }
        public string SourceDoorId { get; }
        public string SourceDoorName { get; }
        public string TargetLevel { get; }
        public string TargetDoorId { get; }
        public string SourceMapId { get; }
        public string TargetMapId { get; }
        public string TargetSpawnPointId { get; }
        public bool HasDoorEntry => EntryReason == EntryReason.Door;
        public bool HasTargetDoorId => !string.IsNullOrWhiteSpace(TargetDoorId);
        public bool HasTargetSpawnPointId => !string.IsNullOrWhiteSpace(TargetSpawnPointId);
    }

    private static bool hasPendingTransition;
    private static TransitionData pendingTransition;

    public static void SetDoorEntry(
        string sourceLevel,
        string sourceDoorId,
        string sourceDoorName,
        string targetLevel,
        string targetDoorId)
    {
        pendingTransition = new TransitionData(
            EntryReason.Door,
            sourceLevel,
            sourceDoorId,
            sourceDoorName,
            targetLevel,
            targetDoorId);
        hasPendingTransition = true;
    }

    public static void SetMapEntry(
        EntryReason entryReason,
        string sourceScenePath,
        string sourceMapId,
        string sourceDoorId,
        string sourceDoorName,
        string targetScenePath,
        string targetMapId,
        string targetDoorId,
        string targetSpawnPointId)
    {
        pendingTransition = new TransitionData(
            entryReason,
            sourceScenePath,
            sourceDoorId,
            sourceDoorName,
            targetScenePath,
            targetDoorId,
            sourceMapId,
            targetMapId,
            targetSpawnPointId);
        hasPendingTransition = true;
    }

    public static bool TryConsume(out TransitionData transitionData)
    {
        if (!hasPendingTransition)
        {
            transitionData = default;
            return false;
        }

        transitionData = pendingTransition;
        Clear();
        return true;
    }

    public static void Clear()
    {
        hasPendingTransition = false;
        pendingTransition = default;
    }
}
