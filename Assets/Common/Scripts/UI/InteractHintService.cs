using UnityEngine;

/// <summary>
/// Owns one instance of each interaction hint and decides when they are visible:
/// the time-rewind hint after the player dies and the timeline freezes, the door hint
/// while a living, grounded player is inside a door trigger, and the lever hint while a
/// living, grounded player is inside an interactable lever's trigger. They are mutually
/// exclusive, in the order rewind &gt; door &gt; lever.
/// </summary>
[DefaultExecutionOrder(-880)]
[DisallowMultipleComponent]
public sealed class InteractHintService : MonoBehaviour
{
    private const string CatalogResourcePath = "UI/InteractHintCatalog";

    private static InteractHintService instance;

    private InteractHintCatalog catalog;
    private InteractHint timeRewindHint;
    private InteractHint doorHint;
    private InteractHint leverHint;
    private PlayerController cachedPlayer;

    public static InteractHintService Instance => instance;

    /// <summary>Exposed for diagnostics and validation probes.</summary>
    public InteractHint TimeRewindHint => timeRewindHint;

    /// <summary>Exposed for diagnostics and validation probes.</summary>
    public InteractHint DoorHint => doorHint;

    /// <summary>Exposed for diagnostics and validation probes.</summary>
    public InteractHint LeverHint => leverHint;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void CreateGlobalInstance()
    {
        if (instance != null)
        {
            return;
        }

        var root = new GameObject("InteractHintService");
        DontDestroyOnLoad(root);
        instance = root.AddComponent<InteractHintService>();
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        catalog = Resources.Load<InteractHintCatalog>(CatalogResourcePath);
        if (catalog == null)
        {
            Debug.LogError($"[InteractHint] Missing catalog at Resources/{CatalogResourcePath}.");
        }
    }

    private void LateUpdate()
    {
        var player = ResolvePlayer();
        var manager = TimeRewindManager.Instance;

        var showTimeRewindHint = player != null && player.IsDead &&
                                 manager != null && manager.IsDeathFreezeActive;

        var showDoorHint = false;
        if (!showTimeRewindHint && LevelDoor.CanPlayerEnterDoor(player))
        {
            showDoorHint = IsPlayerInsideAnyDoor();
        }

        // A door always wins over a lever: entering a door changes the level, and two hints anchored
        // above the player's head would overlap anyway.
        var showLeverHint = false;
        if (!showTimeRewindHint && !showDoorHint && PlayerGroundInteraction.IsAllowed(player))
        {
            showLeverHint = IsPlayerInsideAnyInteractableLever();
        }

        SetHintVisible(ref timeRewindHint, catalog != null ? catalog.TimeRewindHintPrefab : null, showTimeRewindHint);
        SetHintVisible(ref doorHint, catalog != null ? catalog.DoorHintPrefab : null, showDoorHint);
        SetHintVisible(ref leverHint, catalog != null ? catalog.LeverHintPrefab : null, showLeverHint);
    }

    private PlayerController ResolvePlayer()
    {
        if (cachedPlayer == null)
        {
            cachedPlayer = FindFirstObjectByType<PlayerController>();
        }

        return cachedPlayer;
    }

    private static bool IsPlayerInsideAnyDoor()
    {
        var doors = LevelDoor.ActiveDoors;
        for (var i = 0; i < doors.Count; i++)
        {
            var door = doors[i];
            if (door != null && door.HasOverlappingPlayer)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// True while the player overlaps a lever that can actually be used right now: a one-shot lever
    /// that has already been used drops out of the hint the moment it stops being interactable.
    /// </summary>
    private static bool IsPlayerInsideAnyInteractableLever()
    {
        var levers = LeverSwitch2D.ActiveLevers;
        for (var i = 0; i < levers.Count; i++)
        {
            var lever = levers[i];
            if (lever != null && lever.HasOverlappingPlayer && lever.IsInteractable)
            {
                return true;
            }
        }

        return false;
    }

    private void SetHintVisible(ref InteractHint hint, InteractHint prefab, bool visible)
    {
        if (!visible)
        {
            if (hint != null && hint.IsVisible)
            {
                hint.SetVisible(false);
            }

            return;
        }

        if (hint == null)
        {
            if (prefab == null)
            {
                return;
            }

            // One instance per hint type, reused for every trigger.
            hint = Instantiate(prefab, transform);
            hint.name = prefab.name;
            hint.SetVisible(false);
        }

        if (!hint.IsVisible)
        {
            // Only drive the hidden → visible transition; the hint keeps its own fade cycle.
            hint.SetVisible(true);
        }
    }
}
