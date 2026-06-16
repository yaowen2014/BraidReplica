using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
[RequireComponent(typeof(Collider2D))]
public sealed class LeverSwitch2D : MonoBehaviour, IRewindable
{
    public enum LeverDirection
    {
        Left = -1,
        Right = 1
    }

    private struct Snapshot
    {
        public LeverDirection CurrentDirection;
    }

    private const Key InteractionKey = Key.W;

    [SerializeField] private LeverDirection defaultDirection = LeverDirection.Left;
    [SerializeField] private SolidMovingPlatform boundPlatform;
    [SerializeField] private SpriteRenderer spriteRenderer;

    private RewindBuffer<Snapshot> buffer;
    private Collider2D triggerCollider;
    private PlayerController overlappingPlayer;
    private LeverDirection currentDirection;
    private bool missingPlatformLogged;
    private bool registeredWithManager;

    public LeverDirection CurrentDirection => currentDirection;
    public SolidMovingPlatform BoundPlatform => boundPlatform;

    private void Awake()
    {
        TryInitializeRewind();
        ResolveSpriteRenderer();
        triggerCollider = GetComponent<Collider2D>();
        if (triggerCollider != null)
        {
            triggerCollider.isTrigger = true;
        }

        currentDirection = defaultDirection;
        ApplyVisualState();
        SyncIgnoreTimeRewindBinding();
    }

    private void OnEnable()
    {
        TryInitializeRewind();
        ResolveSpriteRenderer();
        currentDirection = defaultDirection;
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
            ToggleDirection();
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
        ResolveSpriteRenderer();
        var collider2D = GetComponent<Collider2D>();
        if (collider2D != null)
        {
            collider2D.isTrigger = true;
        }

        SyncIgnoreTimeRewindBinding();
    }

    private void OnValidate()
    {
        ResolveSpriteRenderer();
        SyncIgnoreTimeRewindBinding();
    }

    private void ToggleDirection()
    {
        currentDirection = currentDirection == LeverDirection.Left ? LeverDirection.Right : LeverDirection.Left;
        ApplyVisualState();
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

    private void ApplyVisualState()
    {
        if (spriteRenderer == null)
        {
            return;
        }

        spriteRenderer.flipX = currentDirection == LeverDirection.Left;
    }

    private void ResolveSpriteRenderer()
    {
        if (spriteRenderer != null)
        {
            return;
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
            CurrentDirection = currentDirection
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
