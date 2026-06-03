using UnityEngine;

[DisallowMultipleComponent]
public sealed class LevelSpawnPoint : MonoBehaviour
{
    [SerializeField] private string spawnPointId;
    [SerializeField] private bool isDefault;

    public string SpawnPointId => spawnPointId;
    public bool IsDefault => isDefault;
    public Vector3 SpawnPosition => transform.position;

    private void OnValidate()
    {
        spawnPointId = spawnPointId?.Trim();
    }
}
