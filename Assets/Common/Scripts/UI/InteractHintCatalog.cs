using UnityEngine;

/// <summary>
/// Holds the hint prefabs the runtime service spawns. The prefabs themselves live under
/// Assets/Common/Prefabs/UI; this catalog is the Resources-backed reference holder so the
/// service can load them without keeping a scene reference.
/// </summary>
[CreateAssetMenu(menuName = "BraidReplica/UI/Interact Hint Catalog", fileName = "InteractHintCatalog")]
public sealed class InteractHintCatalog : ScriptableObject
{
    [SerializeField] private InteractHint timeRewindHintPrefab;
    [SerializeField] private InteractHint doorHintPrefab;

    public InteractHint TimeRewindHintPrefab => timeRewindHintPrefab;
    public InteractHint DoorHintPrefab => doorHintPrefab;
}
