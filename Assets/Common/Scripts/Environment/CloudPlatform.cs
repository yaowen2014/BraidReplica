using UnityEngine;

[RequireComponent(typeof(Collider2D), typeof(Rigidbody2D))]
public sealed class CloudPlatform : MonoBehaviour, IRewindable, IMovingSupportSurface2D
{
    private const float MinRuntimeVisibleLength = 0.01f;

    private struct Snapshot
    {
        public Vector3 Position;
        public Quaternion Rotation;
        public Vector2 LinearVelocity;
        public float AngularVelocity;
        public float GenerationElapsedSeconds;
        public bool IsLifecyclePresent;
        public bool Simulated;
    }

    [SerializeField] private Vector2 initialMoveDirection = Vector2.right;
    [SerializeField, Min(0f)] private float initialVisibleLength;
    [SerializeField, Min(0.01f)] private float fullVisibleLength = 1f;
    [SerializeField, Min(0.01f)] private float generationDurationSeconds = 0.4f;
    [SerializeField, Min(0f)] private float moveSpeed = 3f;
    [SerializeField] private bool destroyOnSolidObstacle = true;
    [SerializeField, Min(0.01f)] private float obstacleCheckDistance = 0.05f;
    [SerializeField] private Sprite fullSprite;
    [SerializeField] private SpriteRenderer spriteRenderer;
    [SerializeField] private EdgeCollider2D edgeCollider;

    private readonly RaycastHit2D[] obstacleHits = new RaycastHit2D[8];

    private Rigidbody2D body;
    private Collider2D bodyCollider;
    private RewindBuffer<Snapshot> buffer;
    private bool isSpawnedInTimeline = true;
    private bool isLifecyclePresent = true;
    private bool rewindEndSimulatedState;
    private bool referencesInitialized;
    private float generationElapsedSeconds;
    private Vector2 moveDirection = Vector2.right;
    private Sprite generatedVisibleSprite;
    private int generatedVisibleWidthPixels = -1;
    private int generatedVisibleDirectionSign;

    public bool IsSpawnedInTimeline => isSpawnedInTimeline;
    public bool IsActiveInTimeline => isSpawnedInTimeline && isLifecyclePresent;
    public bool IsActiveSupportSurface => IsActiveInTimeline;
    public bool IsGenerating => IsActiveInTimeline && generationElapsedSeconds < generationDurationSeconds;
    public bool IsFullyGenerated => IsActiveInTimeline && !IsGenerating;
    public float CurrentVisibleLength => !IsActiveInTimeline
        ? 0f
        : Mathf.Lerp(initialVisibleLength, GetTargetFullVisibleLength(), GetGenerationProgress());
    public Vector2 CurrentVelocity => IsActiveInTimeline
        ? new Vector2(GetHorizontalSign() * moveSpeed, 0f)
        : Vector2.zero;

    private void Awake()
    {
        EnsureReferences();
        SyncSourceSpriteConfiguration();
        NormalizeDirection();
        EnsureBuffer();
        ApplyRuntimeState();
    }

    private void OnEnable()
    {
        EnsureReferences();
        SyncSourceSpriteConfiguration();
        var manager = TimeRewindManager.Instance;
        if (manager != null)
        {
            manager.Register(this);
            EnsureBuffer();
        }
    }

    private void OnDisable()
    {
        DestroyGeneratedVisibleSprite();

        if (TimeRewindManager.Instance != null)
        {
            TimeRewindManager.Instance.Unregister(this);
        }
    }

    private void FixedUpdate()
    {
        EnsureReferences();
        var manager = TimeRewindManager.Instance;
        if (manager != null && manager.IsRewindingFor(this))
        {
            return;
        }

        if (manager != null && !manager.ShouldAdvanceWorldSimulation(this))
        {
            ApplyTimeControlPauseState();
            return;
        }

        if (!IsActiveInTimeline)
        {
            ApplyTimeControlPauseState();
            return;
        }

        if (!body.simulated)
        {
            ApplyRuntimeState();
        }

        AdvanceGeneration();
        ApplyVisualState();

        if (destroyOnSolidObstacle && WillHitSolidObstacle())
        {
            DeactivateLifecycle();
            return;
        }

        body.linearVelocity = CurrentVelocity;
        body.angularVelocity = 0f;

        if (!IsFullyGenerated)
        {
            return;
        }

        body.linearVelocity = CurrentVelocity;
        body.angularVelocity = 0f;
    }

    public void Initialize(Vector2 direction, float speed)
    {
        EnsureReferences();
        SyncSourceSpriteConfiguration();
        moveDirection = direction.x < 0f ? Vector2.left : Vector2.right;
        moveSpeed = Mathf.Max(0f, speed);
        generationElapsedSeconds = 0f;
        isSpawnedInTimeline = true;
        isLifecyclePresent = true;
        body.linearVelocity = Vector2.zero;
        body.angularVelocity = 0f;
        ApplyRuntimeState();
    }

    public void SetTimelinePresence(bool shouldBePresent)
    {
        EnsureReferences();
        isSpawnedInTimeline = shouldBePresent;
        ApplyRuntimeState();
    }

    public void CaptureSnapshot()
    {
        EnsureReferences();
        EnsureBuffer();
        if (buffer == null)
        {
            return;
        }

        buffer.Push(new Snapshot
        {
            Position = transform.position,
            Rotation = transform.rotation,
            LinearVelocity = body.linearVelocity,
            AngularVelocity = body.angularVelocity,
            GenerationElapsedSeconds = generationElapsedSeconds,
            IsLifecyclePresent = isLifecyclePresent,
            Simulated = body.simulated
        });
    }

    public void StepBackward()
    {
        EnsureReferences();
        if (buffer == null || !buffer.TryStepBackward(out var snapshot))
        {
            return;
        }

        ApplySnapshot(snapshot);
    }

    public void StepForward()
    {
        EnsureReferences();
        if (buffer == null || !buffer.TryStepForward(out var snapshot))
        {
            return;
        }

        ApplySnapshot(snapshot);
    }

    public void OnRewindStart()
    {
        EnsureReferences();
        ApplyTimeControlPauseState();
    }

    public void OnRewindEnd()
    {
        EnsureReferences();
        ApplyRuntimeState();
    }

    private void ApplySnapshot(in Snapshot snapshot)
    {
        transform.SetPositionAndRotation(snapshot.Position, snapshot.Rotation);
        body.linearVelocity = snapshot.LinearVelocity;
        body.angularVelocity = snapshot.AngularVelocity;
        generationElapsedSeconds = snapshot.GenerationElapsedSeconds;
        isLifecyclePresent = snapshot.IsLifecyclePresent;
        rewindEndSimulatedState = snapshot.Simulated;
        ApplyRuntimeState();
    }

    private void DeactivateLifecycle()
    {
        if (!isLifecyclePresent)
        {
            return;
        }

        isLifecyclePresent = false;
        ApplyRuntimeState();
    }

    private void ApplyTimeControlPauseState()
    {
        if (body == null)
        {
            return;
        }

        body.linearVelocity = Vector2.zero;
        body.angularVelocity = 0f;
        body.simulated = false;
    }

    private void ApplyRuntimeState()
    {
        if (body == null || bodyCollider == null)
        {
            return;
        }

        var shouldBeActive = IsActiveInTimeline;
        if (!shouldBeActive)
        {
            body.linearVelocity = Vector2.zero;
            body.angularVelocity = 0f;
        }

        bodyCollider.enabled = shouldBeActive;
        if (spriteRenderer != null)
        {
            spriteRenderer.enabled = shouldBeActive;
        }

        ApplyVisualState();

        var manager = TimeRewindManager.Instance;
        body.simulated = shouldBeActive &&
            rewindEndSimulatedState &&
            (manager == null || manager.ShouldAdvanceWorldSimulation(this));
    }

    private bool WillHitSolidObstacle()
    {
        if (bodyCollider == null || CurrentVisibleLength <= 0f)
        {
            return false;
        }

        var filter = new ContactFilter2D
        {
            useTriggers = false
        };

        var hitCount = bodyCollider.Cast(new Vector2(GetHorizontalSign(), 0f), filter, obstacleHits, obstacleCheckDistance);
        for (var i = 0; i < hitCount; i++)
        {
            var hitCollider = obstacleHits[i].collider;
            if (!IsSolidObstacle(hitCollider))
            {
                continue;
            }

            return true;
        }

        return false;
    }

    private void AdvanceGeneration()
    {
        if (IsFullyGenerated)
        {
            generationElapsedSeconds = generationDurationSeconds;
            return;
        }

        generationElapsedSeconds = Mathf.Min(
            generationDurationSeconds,
            generationElapsedSeconds + Time.fixedDeltaTime);
    }

    private void ApplyVisualState()
    {
        SyncSourceSpriteConfiguration();
        var visibleLength = Application.isPlaying ? CurrentVisibleLength : GetTargetFullVisibleLength();
        var clampedVisibleLength = Mathf.Clamp(visibleLength, 0f, GetTargetFullVisibleLength());
        if (spriteRenderer != null)
        {
            ApplyVisibleSprite(clampedVisibleLength);
            var visualPosition = spriteRenderer.transform.localPosition;
            visualPosition.x = GetVisualCenterX(clampedVisibleLength);
            spriteRenderer.transform.localPosition = visualPosition;
        }

        if (edgeCollider != null)
        {
            edgeCollider.points = new[]
            {
                new Vector2(GetVisibleStartX(clampedVisibleLength), 0.5f),
                new Vector2(GetVisibleEndX(clampedVisibleLength), 0.5f)
            };
        }
    }

    private void ApplyVisibleSprite(float visibleLength)
    {
        if (spriteRenderer == null || fullSprite == null)
        {
            return;
        }

        spriteRenderer.drawMode = SpriteDrawMode.Simple;
        var fullWidth = GetTargetFullVisibleLength();
        if (visibleLength <= 0f || fullWidth <= 0f)
        {
            spriteRenderer.enabled = false;
            spriteRenderer.sprite = fullSprite;
            DestroyGeneratedVisibleSprite();
            return;
        }

        spriteRenderer.enabled = IsActiveInTimeline || !Application.isPlaying;
        var fullRect = fullSprite.rect;
        var fullWidthPixels = Mathf.Max(1, Mathf.RoundToInt(fullRect.width));
        var visibleWidthPixels = Mathf.Clamp(
            Mathf.RoundToInt(fullWidthPixels * (visibleLength / fullWidth)),
            1,
            fullWidthPixels);
        var directionSign = GetHorizontalSign();

        if (visibleWidthPixels >= fullWidthPixels)
        {
            spriteRenderer.sprite = fullSprite;
            DestroyGeneratedVisibleSprite();
            return;
        }

        if (generatedVisibleSprite != null &&
            generatedVisibleWidthPixels == visibleWidthPixels &&
            generatedVisibleDirectionSign == directionSign)
        {
            spriteRenderer.sprite = generatedVisibleSprite;
            return;
        }

        DestroyGeneratedVisibleSprite();

        var cropX = directionSign > 0
            ? fullRect.xMax - visibleWidthPixels
            : fullRect.xMin;
        var croppedRect = new Rect(cropX, fullRect.yMin, visibleWidthPixels, fullRect.height);
        generatedVisibleSprite = Sprite.Create(
            fullSprite.texture,
            croppedRect,
            new Vector2(0.5f, 0.5f),
            fullSprite.pixelsPerUnit,
            0,
            SpriteMeshType.FullRect);
        generatedVisibleSprite.name = $"{fullSprite.name}_Runtime_{directionSign}_{visibleWidthPixels}";
        generatedVisibleSprite.hideFlags = HideFlags.HideAndDontSave;
        generatedVisibleWidthPixels = visibleWidthPixels;
        generatedVisibleDirectionSign = directionSign;
        spriteRenderer.sprite = generatedVisibleSprite;
    }

    private static bool IsSolidObstacle(Collider2D hitCollider)
    {
        if (hitCollider == null)
        {
            return false;
        }

        return hitCollider.GetComponentInParent<SolidObstacleMarker>() != null;
    }

    private int GetHorizontalSign()
    {
        return moveDirection.x < 0f ? -1 : 1;
    }

    private float GetGenerationProgress()
    {
        if (generationDurationSeconds <= 0f)
        {
            return 1f;
        }

        return Mathf.Clamp01(generationElapsedSeconds / generationDurationSeconds);
    }

    private float GetVisibleStartX(float visibleLength)
    {
        return GetHorizontalSign() > 0 ? -visibleLength : 0f;
    }

    private float GetVisibleEndX(float visibleLength)
    {
        return GetHorizontalSign() > 0 ? 0f : visibleLength;
    }

    private float GetVisualCenterX(float visibleLength)
    {
        return (GetVisibleStartX(visibleLength) + GetVisibleEndX(visibleLength)) * 0.5f;
    }

    private void NormalizeDirection()
    {
        moveDirection = initialMoveDirection.x < 0f ? Vector2.left : Vector2.right;
    }

    private float GetTargetFullVisibleLength()
    {
        return Mathf.Max(MinRuntimeVisibleLength, fullVisibleLength);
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

    private void EnsureReferences()
    {
        if (referencesInitialized)
        {
            return;
        }

        if (body == null)
        {
            body = GetComponent<Rigidbody2D>();
        }

        if (bodyCollider == null)
        {
            bodyCollider = GetComponent<Collider2D>();
        }

        if (edgeCollider == null)
        {
            edgeCollider = GetComponent<EdgeCollider2D>();
        }

        if (spriteRenderer == null)
        {
            spriteRenderer = GetComponentInChildren<SpriteRenderer>(true);
        }

        if (fullSprite == null && spriteRenderer != null)
        {
            fullSprite = spriteRenderer.sprite;
        }

        if (body != null)
        {
            rewindEndSimulatedState = body.simulated;
        }

        referencesInitialized = true;
    }

    private void SyncSourceSpriteConfiguration()
    {
        if (spriteRenderer != null && fullSprite == null)
        {
            fullSprite = spriteRenderer.sprite;
        }

        if (fullSprite == null)
        {
            return;
        }

        fullVisibleLength = Mathf.Max(MinRuntimeVisibleLength, fullSprite.rect.width / fullSprite.pixelsPerUnit);
        initialVisibleLength = Mathf.Clamp(initialVisibleLength, 0f, fullVisibleLength);
    }

    private void DestroyGeneratedVisibleSprite()
    {
        if (generatedVisibleSprite == null)
        {
            generatedVisibleWidthPixels = -1;
            generatedVisibleDirectionSign = 0;
            return;
        }

        if (Application.isPlaying)
        {
            Destroy(generatedVisibleSprite);
        }
        else
        {
            DestroyImmediate(generatedVisibleSprite);
        }

        generatedVisibleSprite = null;
        generatedVisibleWidthPixels = -1;
        generatedVisibleDirectionSign = 0;
    }

    private void OnValidate()
    {
        initialVisibleLength = Mathf.Max(0f, initialVisibleLength);
        generationDurationSeconds = Mathf.Max(0.01f, generationDurationSeconds);
        moveSpeed = Mathf.Max(0f, moveSpeed);
        obstacleCheckDistance = Mathf.Max(0.01f, obstacleCheckDistance);
        EnsureReferences();
        SyncSourceSpriteConfiguration();
        NormalizeDirection();
        ApplyVisualState();
    }
}
