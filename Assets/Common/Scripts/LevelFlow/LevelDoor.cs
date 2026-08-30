using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

public enum DoorEndpointRole
{
    // Keep Custom at zero so existing serialized LevelDoor components retain their
    // hand-authored IDs until the explicit editor migration classifies them.
    Custom = 0,
    Entry = 1,
    Exit = 2
}

[DisallowMultipleComponent]
[RequireComponent(typeof(Collider2D))]
public sealed class LevelDoor : MonoBehaviour
{
    private const Key EnterDoorKey = Key.W;

    [SerializeField] private string doorId;
    [SerializeField] private string targetMapId;
    [SerializeField] private string targetLevel;
    [SerializeField] private string targetDoorId;
    [SerializeField] private DoorEndpointRole doorRole;
    [SerializeField] private DoorEndpointRole targetDoorRole;
    [SerializeField] private bool isDefaultEntry;
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip[] doorOpenClips;

    private Collider2D triggerCollider;
    private PlayerController overlappingPlayer;
    private bool isLoadingScene;

    public string DoorId => doorId;
    public string TargetMapId => targetMapId;
    public string TargetLevel => targetLevel;
    public string TargetDoorId => targetDoorId;
    public DoorEndpointRole DoorRole => doorRole;
    public DoorEndpointRole TargetDoorRole => targetDoorRole;
    public bool IsDefaultEntry => isDefaultEntry;
    public Vector3 EntryPosition => transform.position;

    public static bool TryGetGeneratedDoorId(string mapId, DoorEndpointRole role, out string generatedDoorId)
    {
        var normalizedMapId = mapId?.Trim();
        var suffix = role switch
        {
            DoorEndpointRole.Entry => "entry",
            DoorEndpointRole.Exit => "exit",
            _ => string.Empty
        };

        if (string.IsNullOrWhiteSpace(normalizedMapId) || string.IsNullOrEmpty(suffix))
        {
            generatedDoorId = string.Empty;
            return false;
        }

        generatedDoorId = $"{normalizedMapId}_{suffix}";
        return true;
    }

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
        ResolveAudioSource();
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
        ResolveAudioSource();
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

        bool transitionStarted;
        if (!string.IsNullOrWhiteSpace(targetMapId))
        {
            transitionStarted = LevelTransitionManager.TryBeginMapTransition(new SceneFlowTransitionRequest(
                targetMapId,
                SceneFlowEntryReason.Door,
                targetDoorId,
                sourceDoorId: doorId,
                sourceDoorName: name),
                overlappingPlayer);
        }
        else
        {
            if (string.IsNullOrWhiteSpace(targetLevel))
            {
                Debug.LogError($"[LevelDoor] Door '{name}' is missing targetMapId (or legacy targetLevel) and cannot trigger a scene transition.");
                return;
            }

            transitionStarted = LevelTransitionManager.TryBeginDoorTransition(
                SceneManager.GetActiveScene().path,
                doorId,
                name,
                targetLevel,
                targetDoorId,
                overlappingPlayer);
        }

        isLoadingScene = transitionStarted;
        if (transitionStarted)
        {
            PlayRandomDoorOpenClip();
        }
    }

    private void ResolveAudioSource()
    {
        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>();
        }

        SpatialSfxAudio.Apply(audioSource);
    }

    private void PlayRandomDoorOpenClip()
    {
        if (audioSource == null || doorOpenClips == null || doorOpenClips.Length == 0)
        {
            return;
        }

        var validClipCount = 0;
        for (var i = 0; i < doorOpenClips.Length; i++)
        {
            if (doorOpenClips[i] != null)
            {
                validClipCount++;
            }
        }

        if (validClipCount == 0)
        {
            return;
        }

        var selectedClipIndex = Random.Range(0, validClipCount);
        for (var i = 0; i < doorOpenClips.Length; i++)
        {
            var clip = doorOpenClips[i];
            if (clip == null)
            {
                continue;
            }

            if (selectedClipIndex-- == 0)
            {
                audioSource.PlayOneShot(clip);
                return;
            }
        }
    }
}
