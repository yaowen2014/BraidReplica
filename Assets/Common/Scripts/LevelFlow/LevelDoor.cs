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

public enum LevelDoorTargetMode
{
    // Existing behaviour: the destination comes from the targetMapId / targetDoorId
    // values configured in the Inspector.
    Explicit = 0,
    // Runtime inference: leave the current World and land on the Main scene door of
    // the world the player is currently in (world{N}_entry).
    WorldExit = 1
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
    [SerializeField] private LevelDoorTargetMode targetMode = LevelDoorTargetMode.Explicit;
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip[] doorOpenClips;

    private Collider2D triggerCollider;
    private PlayerController overlappingPlayer;
    private bool isLoadingScene;

    private static readonly System.Collections.Generic.List<LevelDoor> activeDoors = new();

    /// <summary>Doors currently enabled in the loaded scenes; used by interaction hints.</summary>
    public static System.Collections.Generic.IReadOnlyList<LevelDoor> ActiveDoors => activeDoors;

    public string DoorId => doorId;
    public string TargetMapId => targetMapId;
    public string TargetLevel => targetLevel;
    public string TargetDoorId => targetDoorId;
    public DoorEndpointRole DoorRole => doorRole;
    public DoorEndpointRole TargetDoorRole => targetDoorRole;
    public bool IsDefaultEntry => isDefaultEntry;
    public bool HasOverlappingPlayer => overlappingPlayer != null;
    public LevelDoorTargetMode TargetMode => targetMode;
    public Vector3 EntryPosition => transform.position;

    /// <summary>
    /// Shared eligibility rule for entering a door: the W trigger in <see cref="Update"/> and the
    /// interaction hint in <c>InteractHintService</c> must not drift apart. A pure function so the
    /// truth table can be unit tested.
    /// </summary>
    public static bool CanPlayerEnterDoor(
        bool isDead,
        bool isGrounded,
        bool isTransitioning,
        bool isTimeControlActive)
    {
        // The ground-interaction rule is shared with every other interactable; "a transition is
        // already running" is door specific.
        return PlayerGroundInteraction.IsAllowed(isDead, isGrounded, isTimeControlActive) && !isTransitioning;
    }

    /// <summary>Convenience overload that gathers the current state from the player and the managers.</summary>
    public static bool CanPlayerEnterDoor(PlayerController player)
    {
        if (player == null || LevelTransitionManager.IsTransitioning)
        {
            return false;
        }

        return PlayerGroundInteraction.IsAllowed(player);
    }

    /// <summary>
    /// Resolves the destination of a WorldExit door: leave the current world and land
    /// on the Main scene door of that world (world{N}_entry). Pure function so the
    /// runtime path and edit-mode tests share one implementation.
    /// </summary>
    public static bool TryResolveWorldExitTarget(
        SceneFlowCatalog catalog,
        MapDefinition currentMap,
        out string targetMapId,
        out string targetDoorId,
        out string error)
    {
        targetMapId = string.Empty;
        targetDoorId = string.Empty;
        error = string.Empty;

        if (catalog == null)
        {
            error = "[LevelDoor] SceneFlowCatalog is missing; a WorldExit door cannot resolve its destination.";
            return false;
        }

        if (currentMap == null)
        {
            error = "[LevelDoor] This scene is not registered in SceneFlowCatalog; a WorldExit door cannot resolve its destination.";
            return false;
        }

        if (currentMap.WorldId <= 0)
        {
            error = $"[LevelDoor] Scene '{currentMap.ScenePath}' does not belong to a world (WorldId={currentMap.WorldId}); a WorldExit door cannot resolve its destination.";
            return false;
        }

        if (!catalog.TryGetMainEntry(out var mainEntry) || string.IsNullOrWhiteSpace(mainEntry.MapId))
        {
            error = "[LevelDoor] SceneFlowCatalog has no main entry; a WorldExit door cannot resolve its destination.";
            return false;
        }

        if (!TryGetGeneratedDoorId($"world{currentMap.WorldId}", DoorEndpointRole.Entry, out var worldEntryDoorId))
        {
            error = $"[LevelDoor] Could not generate the entry door id for WorldId {currentMap.WorldId}.";
            return false;
        }

        targetMapId = mainEntry.MapId;
        targetDoorId = worldEntryDoorId;
        return true;
    }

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
        if (isLoadingScene || overlappingPlayer == null)
        {
            return;
        }

        if (!CanPlayerEnterDoor(overlappingPlayer))
        {
            return;
        }

        var keyboard = Keyboard.current;
        // #251：交互提示画的是方向键，所以主键 W 与 ↑ 等价（映射见 KeyBindings）。
        if (KeyBindings.WasPressedThisFrame(keyboard, EnterDoorKey))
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
        activeDoors.Remove(this);
    }

    private void OnEnable()
    {
        if (!activeDoors.Contains(this))
        {
            activeDoors.Add(this);
        }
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

    private bool TryResolveTransitionTarget(
        out string resolvedTargetMapId,
        out string resolvedTargetDoorId,
        out string error)
    {
        if (targetMode != LevelDoorTargetMode.WorldExit)
        {
            resolvedTargetMapId = targetMapId;
            resolvedTargetDoorId = targetDoorId;
            error = string.Empty;
            return true;
        }

        var catalog = SceneFlowCatalog.LoadDefault();
        MapDefinition currentMap = null;
        if (catalog != null)
        {
            catalog.TryGetMapForScene(gameObject.scene, out currentMap);
        }

        return TryResolveWorldExitTarget(
            catalog,
            currentMap,
            out resolvedTargetMapId,
            out resolvedTargetDoorId,
            out error);
    }

    private void TryEnterDoor()
    {
        if (overlappingPlayer == null)
        {
            return;
        }

        // Guard the entry point too: a caller that bypasses Update must not be able to walk through
        // a door while airborne, dead, or with time control active.
        if (!CanPlayerEnterDoor(overlappingPlayer))
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(doorId))
        {
            Debug.LogError($"[LevelDoor] Door '{name}' is missing doorId and cannot trigger a scene transition.");
            return;
        }

        if (!TryResolveTransitionTarget(
                out var resolvedTargetMapId,
                out var resolvedTargetDoorId,
                out var resolutionError))
        {
            Debug.LogError(resolutionError, this);
            return;
        }

        bool transitionStarted;
        if (!string.IsNullOrWhiteSpace(resolvedTargetMapId))
        {
            transitionStarted = LevelTransitionManager.TryBeginMapTransition(new SceneFlowTransitionRequest(
                resolvedTargetMapId,
                SceneFlowEntryReason.Door,
                resolvedTargetDoorId,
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
                resolvedTargetDoorId,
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
                PcmSfx.Play(clip, transform.position, audioSource);
                return;
            }
        }
    }
}
