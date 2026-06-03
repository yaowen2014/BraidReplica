public static class LevelTransitionContext
{
    public enum EntryReason
    {
        None = 0,
        Door = 1
    }

    public readonly struct TransitionData
    {
        public TransitionData(EntryReason entryReason, string targetLevel, string targetSpawnPointId, string sourceDoorName)
        {
            EntryReason = entryReason;
            TargetLevel = targetLevel ?? string.Empty;
            TargetSpawnPointId = targetSpawnPointId ?? string.Empty;
            SourceDoorName = sourceDoorName ?? string.Empty;
        }

        public EntryReason EntryReason { get; }
        public string TargetLevel { get; }
        public string TargetSpawnPointId { get; }
        public string SourceDoorName { get; }
        public bool HasDoorEntry => EntryReason == EntryReason.Door;
        public bool HasTargetSpawnPointId => !string.IsNullOrWhiteSpace(TargetSpawnPointId);
    }

    private static bool hasPendingTransition;
    private static TransitionData pendingTransition;

    public static void SetDoorEntry(string targetLevel, string targetSpawnPointId, string sourceDoorName)
    {
        pendingTransition = new TransitionData(EntryReason.Door, targetLevel, targetSpawnPointId, sourceDoorName);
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
