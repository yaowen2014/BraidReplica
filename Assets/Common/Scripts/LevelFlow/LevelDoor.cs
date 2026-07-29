using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
[RequireComponent(typeof(Collider2D))]
public sealed class LevelDoor : MonoBehaviour
{
    private const Key EnterDoorKey = Key.W;

    [SerializeField] private string doorId;
    [SerializeField] private string targetMapId;
    [SerializeField] private string targetLevel;
    [SerializeField] private string targetDoorId;
    [SerializeField] private bool isDefaultEntry;

    private Collider2D triggerCollider;
    private PlayerController overlappingPlayer;
    private bool isLoadingScene;

    public string DoorId => doorId;
    public string TargetMapId => targetMapId;
    public string TargetLevel => targetLevel;
    public string TargetDoorId => targetDoorId;
    public bool IsDefaultEntry => isDefaultEntry;
    public Vector3 EntryPosition => transform.position;

    public bool TryGetEntryBottomY(out float bottomY)
    {
        var collider2D = triggerCollider != null ? triggerCollider : GetComponent<Collider2D>();
        if (collider2D == null || !collider2D.enabled || !collider2D.gameObject.activeInHierarchy)
        {
            bottomY = transform.position.y;
            return false;
        }

        bottomY = collider2D.bounds.min.y;
        return true;
    }

    private void Awake()
    {
        triggerCollider = GetComponent<Collider2D>();
        if (triggerCollider != null)
        {
            triggerCollider.isTrigger = true;
        }
    }

    private void Update()
    {
        if (isLoadingScene || LevelTransitionManager.IsTransitioning || overlappingPlayer == null)
        {
            return;
        }

        var manager = TimeRewindManager.Instance;
        if (manager != null && manager.IsTimeControlActive)
        {
            return;
        }

        var keyboard = Keyboard.current;
        if (keyboard?[EnterDoorKey]?.wasPressedThisFrame ?? false)
        {
            TryEnterDoor();
        }
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        var player = other.GetComponent<PlayerController>();
        if (player != null)
        {
            overlappingPlayer = player;
        }
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        if (overlappingPlayer == null)
        {
            return;
        }

        var player = other.GetComponent<PlayerController>();
        if (player == overlappingPlayer)
        {
            overlappingPlayer = null;
        }
    }

    private void OnDisable()
    {
        overlappingPlayer = null;
        isLoadingScene = false;
    }

    private void Reset()
    {
        var collider2D = GetComponent<Collider2D>();
        if (collider2D != null)
        {
            collider2D.isTrigger = true;
        }
    }

    private void OnValidate()
    {
        doorId = doorId?.Trim();
        targetMapId = targetMapId?.Trim();
        targetLevel = targetLevel?.Trim();
        targetDoorId = targetDoorId?.Trim();
    }

    private void TryEnterDoor()
    {
        if (overlappingPlayer == null)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(doorId))
        {
            Debug.LogError($"[LevelDoor] Door '{name}' is missing doorId and cannot trigger a scene transition.");
            return;
        }

        if (!string.IsNullOrWhiteSpace(targetMapId))
        {
            isLoadingScene = LevelTransitionManager.TryBeginMapTransition(new SceneFlowTransitionRequest(
                targetMapId,
                SceneFlowEntryReason.Door,
                targetDoorId,
                sourceDoorId: doorId,
                sourceDoorName: name),
                overlappingPlayer);
            return;
        }

        if (string.IsNullOrWhiteSpace(targetLevel))
        {
            Debug.LogError($"[LevelDoor] Door '{name}' is missing targetMapId (or legacy targetLevel) and cannot trigger a scene transition.");
            return;
        }

        isLoadingScene = LevelTransitionManager.TryBeginDoorTransition(
            SceneManager.GetActiveScene().path,
            doorId,
            name,
            targetLevel,
            targetDoorId,
            overlappingPlayer);
    }
}
