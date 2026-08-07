using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
[RequireComponent(typeof(Collider2D))]
[SelectionBase]
public sealed class LeverSwitch2D : MonoBehaviour, IRewindable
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

    private struct Snapshot
    {
        public LeverDirection CurrentDirection;
        public bool HasBeenUsed;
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

    private RewindBuffer<Snapshot> buffer;
    private Collider2D triggerCollider;
    private PlayerController overlappingPlayer;
    private LeverDirection currentDirection;
    private bool hasBeenUsed;
    private bool missingPlatformLogged;
    private bool registeredWithManager;

    public LeverDirection CurrentDirection => currentDirection;
    public InteractionMode Mode => interactionMode;
    public bool HasBeenUsed => hasBeenUsed;
    public SolidMovingPlatform BoundPlatform => boundPlatform;

    private void Awake()
    {
        TryInitializeRewind();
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
        TryInitializeRewind();
        ResolveVisualReferences();
        ResolveAudioSource();
        currentDirection = defaultDirection;
        hasBeenUsed = false;
        ApplyVisualState();
        SyncIgnoreTimeRewindBinding();
    }

    private void OnDisable()
    {
        if (registeredWithManager && TimeRewindManager.Instance != null)
        {
            TimeRewindManager.Instance.Unregister(this);
        }

        registeredWithManager = false;
    }

    private void Update()
    {
        TryInitializeRewind();
        if (overlappingPlayer == null)
        {
            return;
        }

        var manager = TimeRewindManager.Instance;
        if (manager != null && manager.IsTimeControlActive)
        {
            return;
        }

        var keyboard = Keyboard.current;
        if (keyboard?[InteractionKey]?.wasPressedThisFrame ?? false)
        {
            TryInteract();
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

    private void TryInteract()
    {
        if (interactionMode == InteractionMode.OneShot && hasBeenUsed)
        {
            return;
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
            audioSource.PlayOneShot(clip);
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

    public void CaptureSnapshot()
    {
        TryInitializeRewind();
        if (buffer == null)
        {
            return;
        }

        buffer.Push(new Snapshot
        {
            CurrentDirection = currentDirection,
            HasBeenUsed = hasBeenUsed
        });
    }

    public void StepBackward()
    {
        if (buffer == null || !buffer.TryStepBackward(out var snapshot))
        {
            return;
        }

        ApplySnapshot(snapshot);
    }

    public void StepForward()
    {
        if (buffer == null || !buffer.TryStepForward(out var snapshot))
        {
            return;
        }

        ApplySnapshot(snapshot);
    }

    public void OnRewindStart()
    {
    }

    public void OnRewindEnd()
    {
    }

    private void ApplySnapshot(in Snapshot snapshot)
    {
        currentDirection = snapshot.CurrentDirection;
        hasBeenUsed = snapshot.HasBeenUsed;
        ApplyVisualState();
    }

    private void EnsureBuffer()
    {
        if (buffer != null)
        {
            return;
        }

        var manager = TimeRewindManager.Instance;
        if (manager != null)
        {
            buffer = new RewindBuffer<Snapshot>(manager.BufferCapacity);
        }
    }

    private void TryInitializeRewind()
    {
        var manager = TimeRewindManager.Instance;
        if (manager == null)
        {
            return;
        }

        if (!registeredWithManager)
        {
            manager.Register(this);
            registeredWithManager = true;
        }

        EnsureBuffer();
    }
}
