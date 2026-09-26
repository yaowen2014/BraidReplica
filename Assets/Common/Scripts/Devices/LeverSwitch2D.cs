using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
[RequireComponent(typeof(Collider2D))]
[SelectionBase]
[RewindState("game.lever-switch/v1")]
public sealed partial class LeverSwitch2D : MonoBehaviour, IRewindPostRestore
{
    private const float LeftTiltAngle = 38f;
    private const float RightTiltAngle = -38f;

    public enum LeverDirection
    {
        Left = -1,
        Right = 1
    }

    public enum InteractionMode
    {
        Toggle = 0,
        OneShot = 1
    }

    private const Key InteractionKey = Key.W;

    [SerializeField] private LeverDirection defaultDirection = LeverDirection.Left;
    [SerializeField] private InteractionMode interactionMode = InteractionMode.Toggle;
    [SerializeField] private SolidMovingPlatform boundPlatform;
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip leftToRightClip;
    [SerializeField] private AudioClip rightToLeftClip;
    [SerializeField] private SpriteRenderer spriteRenderer;
    [SerializeField] private Transform handlePivot;
    [SerializeField] private Transform unusedHandlePivot;
    [SerializeField] private Transform usedHandlePivot;

    private RewindEntity rewindEntity;
    private Collider2D triggerCollider;
    private PlayerController overlappingPlayer;
    [RewindField] private LeverDirection currentDirection;
    [RewindField] private bool hasBeenUsed;
    private bool missingPlatformLogged;

    private static readonly System.Collections.Generic.List<LeverSwitch2D> activeLevers = new();

    /// <summary>Levers currently enabled in the loaded scenes; used by interaction hints.</summary>
    public static System.Collections.Generic.IReadOnlyList<LeverSwitch2D> ActiveLevers => activeLevers;

    public LeverDirection CurrentDirection => currentDirection;
    public InteractionMode Mode => interactionMode;
    public bool HasBeenUsed => hasBeenUsed;
    public SolidMovingPlatform BoundPlatform => boundPlatform;
    public bool HasOverlappingPlayer => overlappingPlayer != null;

    /// <summary>
    /// Pure form of "can this lever be used right now": a toggle lever always can, a one-shot lever
    /// only until it has been used. The interaction hint and the interaction itself share this rule.
    /// </summary>
    public static bool IsInteractableFor(InteractionMode mode, bool hasBeenUsed)
    {
        return mode != InteractionMode.OneShot || !hasBeenUsed;
    }

    /// <summary>Lever-local availability, ignoring the player's own state (see PlayerGroundInteraction).</summary>
    public bool IsInteractable => IsInteractableFor(interactionMode, hasBeenUsed);

    private void Awake()
    {
        EnsureCentralizedRewindEntity();
        ResolveVisualReferences();
        ResolveAudioSource();
        triggerCollider = GetComponent<Collider2D>();
        if (triggerCollider != null)
        {
            triggerCollider.isTrigger = true;
        }

        currentDirection = defaultDirection;
        hasBeenUsed = false;
        ApplyVisualState();
        SyncIgnoreTimeRewindBinding();
    }

    private void OnEnable()
    {
        if (!activeLevers.Contains(this))
        {
            activeLevers.Add(this);
        }

        EnsureCentralizedRewindEntity();
        ResolveVisualReferences();
        ResolveAudioSource();
        currentDirection = defaultDirection;
        hasBeenUsed = false;
        ApplyVisualState();
        SyncIgnoreTimeRewindBinding();
    }

    private void OnDisable()
    {
        overlappingPlayer = null;
        activeLevers.Remove(this);
    }

    private void Update()
    {
        // Visual state is derived from the two authoritative fields and must
        // remain valid on a restore frame even while normal interaction is
        // paused by the time controller.
        ApplyVisualState();
        if (overlappingPlayer == null)
        {
            return;
        }

        if (!PlayerGroundInteraction.IsAllowed(overlappingPlayer))
        {
            return;
        }

        var keyboard = Keyboard.current;
        // #251：交互提示画的是方向键，所以主键 W 与 ↑ 等价（映射见 KeyBindings）。
        if (KeyBindings.WasPressedThisFrame(keyboard, InteractionKey))
        {
            TryInteract(overlappingPlayer);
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

    private void Reset()
    {
        ResolveVisualReferences();
        ResolveAudioSource();
        var collider2D = GetComponent<Collider2D>();
        if (collider2D != null)
        {
            collider2D.isTrigger = true;
        }

        currentDirection = defaultDirection;
        hasBeenUsed = false;
        ApplyVisualState();
        SyncIgnoreTimeRewindBinding();
    }

    private void OnValidate()
    {
        ResolveVisualReferences();
        ResolveAudioSource();
        currentDirection = defaultDirection;
        hasBeenUsed = false;
        ApplyVisualState();
        SyncIgnoreTimeRewindBinding();
    }

    /// <summary>
    /// Attempts the same interaction performed by the player input path.
    /// The caller must be the player currently inside this lever's trigger.
    /// </summary>
    public bool TryInteract(PlayerController player)
    {
        if (player == null || player != overlappingPlayer)
        {
            return false;
        }

        // Same rule as the input path: a caller that bypasses Update must not flip the lever while
        // the player is airborne, dead, or under time control.
        if (!PlayerGroundInteraction.IsAllowed(player))
        {
            return false;
        }

        if (interactionMode == InteractionMode.OneShot && hasBeenUsed)
        {
            return false;
        }

        var previousDirection = currentDirection;
        currentDirection = currentDirection == LeverDirection.Left ? LeverDirection.Right : LeverDirection.Left;
        if (interactionMode == InteractionMode.OneShot)
        {
            hasBeenUsed = true;
        }

        ApplyVisualState();
        PlayDirectionClip(previousDirection, currentDirection);
        DispatchDirectionToPlatform();
        return true;
    }

    private void DispatchDirectionToPlatform()
    {
        if (boundPlatform == null)
        {
            if (!missingPlatformLogged)
            {
                Debug.LogError($"[LeverSwitch2D] Lever '{name}' is missing a bound platform.");
                missingPlatformLogged = true;
            }

            return;
        }

        missingPlatformLogged = false;
        boundPlatform.ReverseDirection();
    }

    private void PlayDirectionClip(LeverDirection previousDirection, LeverDirection nextDirection)
    {
        if (audioSource == null)
        {
            return;
        }

        var clip = previousDirection == LeverDirection.Left && nextDirection == LeverDirection.Right
            ? leftToRightClip
            : previousDirection == LeverDirection.Right && nextDirection == LeverDirection.Left
                ? rightToLeftClip
                : null;
        if (clip != null)
        {
            PcmSfx.Play(clip, transform.position, audioSource);
        }
    }

    private void ApplyVisualState()
    {
        if (interactionMode == InteractionMode.OneShot && ApplyOneShotVisualState())
        {
            return;
        }

        if (handlePivot != null)
        {
            var zRotation = currentDirection == LeverDirection.Left ? LeftTiltAngle : RightTiltAngle;
            handlePivot.localRotation = Quaternion.Euler(0f, 0f, zRotation);

            if (spriteRenderer != null)
            {
                spriteRenderer.flipX = false;
            }

            return;
        }

        if (spriteRenderer != null)
        {
            spriteRenderer.flipX = currentDirection == LeverDirection.Left;
        }
    }

    public void SynchronizeRewindDerivedState()
    {
        ApplyVisualState();
    }

    private void ResolveVisualReferences()
    {
        ResolveHandlePivot();
        ResolveOneShotVisualReferences();
        ResolveSpriteRenderer();
    }

    private void ResolveAudioSource()
    {
        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>();
        }

        if (audioSource == null)
        {
            return;
        }

        audioSource.playOnAwake = false;
        audioSource.loop = false;
        SpatialSfxAudio.Apply(audioSource);
    }

    private void ResolveHandlePivot()
    {
        if (handlePivot != null)
        {
            return;
        }

        var handlePivotTransform = transform.Find("Visual/UnusedHandlePivot");
        if (handlePivotTransform == null)
        {
            handlePivotTransform = transform.Find("Visual/HandlePivot");
        }

        if (handlePivotTransform != null)
        {
            handlePivot = handlePivotTransform;
        }
    }

    private void ResolveOneShotVisualReferences()
    {
        if (interactionMode != InteractionMode.OneShot)
        {
            return;
        }

        if (unusedHandlePivot == null)
        {
            unusedHandlePivot = transform.Find("Visual/UnusedHandlePivot");
        }

        if (usedHandlePivot == null)
        {
            usedHandlePivot = transform.Find("Visual/UsedHandlePivot");
        }
    }

    private bool ApplyOneShotVisualState()
    {
        ResolveOneShotVisualReferences();
        if (unusedHandlePivot == null || usedHandlePivot == null)
        {
            return false;
        }

        unusedHandlePivot.gameObject.SetActive(!hasBeenUsed);
        usedHandlePivot.gameObject.SetActive(hasBeenUsed);
        return true;
    }

    private void ResolveSpriteRenderer()
    {
        if (spriteRenderer != null)
        {
            return;
        }

        if (handlePivot != null)
        {
            spriteRenderer = handlePivot.GetComponentInChildren<SpriteRenderer>(true);
            if (spriteRenderer != null)
            {
                return;
            }
        }

        spriteRenderer = GetComponentInChildren<SpriteRenderer>(true);
    }

    private void SyncIgnoreTimeRewindBinding()
    {
        IgnoreTimeRewindInheritanceUtility.ApplyForLeverSwitch(this);
    }

    private void EnsureCentralizedRewindEntity()
    {
        rewindEntity = rewindEntity != null ? rewindEntity : GetComponent<RewindEntity>();
        if (rewindEntity == null)
        {
            rewindEntity = gameObject.AddComponent<RewindEntity>();
        }

        var manager = TimeRewindManager.Instance;
        if (manager != null)
        {
            manager.RegisterEntity(rewindEntity);
        }
    }
}
