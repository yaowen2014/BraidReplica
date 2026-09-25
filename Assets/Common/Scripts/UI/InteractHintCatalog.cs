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
    [SerializeField] private InteractHint leverHintPrefab;

    public InteractHint TimeRewindHintPrefab => timeRewindHintPrefab;
    public InteractHint DoorHintPrefab => doorHintPrefab;
    /// <summary>
    /// Lever hints use their own prefab (initially built to look like the door hint) so the lever
    /// styling can diverge later without touching the door hint.
    /// </summary>
    public InteractHint LeverHintPrefab => leverHintPrefab;
}
