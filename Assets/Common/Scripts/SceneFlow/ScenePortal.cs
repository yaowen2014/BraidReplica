using UnityEngine;

[DisallowMultipleComponent]
public sealed class ScenePortal : MonoBehaviour
{
    [SerializeField] private string targetMapId;
    [SerializeField] private string targetSpawnPointId;

    public string TargetMapId => targetMapId;
    public string TargetSpawnPointId => targetSpawnPointId;

    public bool TryEnter()
    {
        return LevelTransitionManager.TryBeginMapTransition(new SceneFlowTransitionRequest(
            targetMapId,
            SceneFlowEntryReason.Portal,
            targetSpawnPointId: targetSpawnPointId));
    }

    private void OnValidate()
    {
        targetMapId = targetMapId?.Trim();
        targetSpawnPointId = targetSpawnPointId?.Trim();
    }
}
