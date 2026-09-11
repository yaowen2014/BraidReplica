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
        public float SolidObstacleFadeElapsedSeconds;
        public bool IsLifecyclePresent;
        public bool IsFadingOutOnSolidObstacle;
        public bool Simulated;
    }
    private sealed class SnapshotCodec : IRewindStateCodec<Snapshot>
    { public string CodecId=>"cloud-platform/v1"; public int Version=>1; public int KeyframeInterval=>300; public bool StatesEqual(in Snapshot a,in Snapshot b)=>a.Position==b.Position&&a.Rotation==b.Rotation&&a.LinearVelocity==b.LinearVelocity&&a.AngularVelocity==b.AngularVelocity&&a.GenerationElapsedSeconds==b.GenerationElapsedSeconds&&a.SolidObstacleFadeElapsedSeconds==b.SolidObstacleFadeElapsedSeconds&&a.IsLifecyclePresent==b.IsLifecyclePresent&&a.IsFadingOutOnSolidObstacle==b.IsFadingOutOnSolidObstacle&&a.Simulated==b.Simulated; public void WriteKeyframe(in Snapshot a,in Snapshot b,RewindStateWriter w){W(in a,w);W(in b,w);} public void WriteDifference(in Snapshot a,in Snapshot b,RewindStateWriter w)=>WriteKeyframe(in a,in b,w); public void ApplyKeyframe(ref Snapshot s,ref RewindStateReader r,bool f){var a=R(ref r);var b=R(ref r);s=f?b:a;} public void ApplyDifference(ref Snapshot s,ref RewindStateReader r,bool f)=>ApplyKeyframe(ref s,ref r,f); private static void W(in Snapshot s,RewindStateWriter w){w.WriteVector3(s.Position);w.WriteQuaternion(s.Rotation);w.WriteVector2(s.LinearVelocity);w.WriteSingle(s.AngularVelocity);w.WriteSingle(s.GenerationElapsedSeconds);w.WriteSingle(s.SolidObstacleFadeElapsedSeconds);w.WriteBool(s.IsLifecyclePresent);w.WriteBool(s.IsFadingOutOnSolidObstacle);w.WriteBool(s.Simulated);} private static Snapshot R(ref RewindStateReader r)=>new(){Position=r.ReadVector3(),Rotation=r.ReadQuaternion(),LinearVelocity=r.ReadVector2(),AngularVelocity=r.ReadSingle(),GenerationElapsedSeconds=r.ReadSingle(),SolidObstacleFadeElapsedSeconds=r.ReadSingle(),IsLifecyclePresent=r.ReadBool(),IsFadingOutOnSolidObstacle=r.ReadBool(),Simulated=r.ReadBool()}; }

    [SerializeField] private Vector2 initialMoveDirection = Vector2.right;
    [SerializeField, Min(0f)] private float initialVisibleLength;
    [SerializeField, Min(0.01f)] private float fullVisibleLength = 1f;
    [SerializeField, Min(0.01f)] private float generationDurationSeconds = 0.4f;
    [SerializeField, Min(0f)] private float moveSpeed = 3f;
    [SerializeField] private bool destroyOnSolidObstacle = true;
    [SerializeField, Min(0f)] private float solidObstacleFadeOutDurationSeconds = 0.2f;
    [SerializeField, Min(0.01f)] private float obstacleCheckDistance = 0.05f;
    [SerializeField] private bool useExternalVisual;
    [SerializeField] private Vector2 externalVisualBoundsOffset = new Vector2(0f, -0.2f);
    [SerializeField, Min(0.01f)] private Vector2 externalVisualBoundsSize = new Vector2(1.75f, 0.65f);
    [SerializeField] private Sprite fullSprite;
    [SerializeField] private SpriteRenderer spriteRenderer;
    [SerializeField] private EdgeCollider2D edgeCollider;
    [Header("碰撞体")]
    [Tooltip("EdgeCollider2D 碰撞面相对平台根节点的本地 Y 坐标。")]
    [SerializeField] private float edgeColliderSurfaceLocalY = 0.5f;

    private readonly RaycastHit2D[] obstacleHits = new RaycastHit2D[8];
    private readonly Collider2D[] obstacleOverlapHits = new Collider2D[8];

    private Rigidbody2D body;
    private Collider2D bodyCollider;
    private RewindStateTimeline<Snapshot> history;
    private bool isSpawnedInTimeline = true;
    private bool isLifecyclePresent = true;
    private bool isFadingOutOnSolidObstacle;
    private bool rewindEndSimulatedState;
    private bool referencesInitialized;
    private float generationElapsedSeconds;
    private float solidObstacleFadeElapsedSeconds;
    private Vector2 moveDirection = Vector2.right;
    private Color baseSpriteColor = Color.white;
    private bool baseSpriteColorInitialized;
    private Sprite generatedVisibleSprite;
    private int generatedVisibleWidthPixels = -1;
    private int generatedVisibleDirectionSign;

    public bool IsSpawnedInTimeline => isSpawnedInTimeline;
    public bool IsActiveInTimeline => isSpawnedInTimeline && isLifecyclePresent;
    public bool IsActiveSupportSurface => IsActiveInTimeline && !isFadingOutOnSolidObstacle;
    public bool IsGenerating => IsActiveInTimeline && generationElapsedSeconds < generationDurationSeconds;
    public bool IsFullyGenerated => IsActiveInTimeline && !IsGenerating;
    public float CurrentVisibleLength => !IsActiveInTimeline
        ? 0f
        : Mathf.Lerp(initialVisibleLength, GetTargetFullVisibleLength(), GetGenerationProgress());
    public float FullVisibleLength => GetTargetFullVisibleLength();
    public float CurrentVisualAlpha => GetFadeOutAlphaMultiplier();
    public int CurrentDirectionSign => GetHorizontalSign();
    public Vector2 CurrentVelocity => IsActiveSupportSurface
        ? new Vector2(GetHorizontalSign() * moveSpeed, 0f)
        : Vector2.zero;

    private void Awake()
    {
        EnsureReferences();
        SyncSourceSpriteConfiguration();
        NormalizeDirection();
        EnsureHistory();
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
            EnsureHistory();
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

        if (isFadingOutOnSolidObstacle)
        {
            AdvanceSolidObstacleFadeOut();
            ApplyVisualState();
            return;
        }

        ApplyVisualState();

        if (destroyOnSolidObstacle && WillHitSolidObstacle())
        {
            BeginSolidObstacleFadeOut();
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
        isFadingOutOnSolidObstacle = false;
        solidObstacleFadeElapsedSeconds = 0f;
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
        EnsureHistory(); if (history == null)
        {
            return;
        }

        history.Capture(CreateSnapshot());
    }

    public void StepBackward()
    {
        EnsureReferences();
        var snapshot=CreateSnapshot(); if (history == null || !history.Restore(true,ref snapshot))
        {
            return;
        }

        ApplySnapshot(snapshot);
    }

    public void StepForward()
    {
        EnsureReferences();
        var snapshot=CreateSnapshot(); if (history == null || !history.Restore(false,ref snapshot))
        {
            return;
        }

        ApplySnapshot(snapshot);
    }

    public void OnRewindStart()
    {
        history?.BeginRestore(TimeRewindManager.Instance != null ? TimeRewindManager.Instance.CurrentTimelineFrameId : -1);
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
        solidObstacleFadeElapsedSeconds = snapshot.SolidObstacleFadeElapsedSeconds;
        isLifecyclePresent = snapshot.IsLifecyclePresent;
        isFadingOutOnSolidObstacle = snapshot.IsFadingOutOnSolidObstacle;
        rewindEndSimulatedState = snapshot.Simulated;
        ApplyRuntimeState();
    }

    private void DeactivateLifecycle()
    {
        if (!isLifecyclePresent)
        {
            return;
        }

        isFadingOutOnSolidObstacle = false;
        solidObstacleFadeElapsedSeconds = 0f;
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

        var shouldBePresent = IsActiveInTimeline;
        var shouldSupport = IsActiveSupportSurface;
        if (!shouldSupport)
        {
            body.linearVelocity = Vector2.zero;
            body.angularVelocity = 0f;
        }

        bodyCollider.enabled = shouldSupport;
        if (!useExternalVisual && spriteRenderer != null)
        {
            spriteRenderer.enabled = shouldBePresent;
        }

        ApplyVisualState();

        var manager = TimeRewindManager.Instance;
        body.simulated = shouldSupport &&
            rewindEndSimulatedState &&
            (manager == null || manager.ShouldAdvanceWorldSimulation(this));
    }

    private void BeginSolidObstacleFadeOut()
    {
        if (!isLifecyclePresent || isFadingOutOnSolidObstacle)
        {
            return;
        }

        if (solidObstacleFadeOutDurationSeconds <= 0.0001f)
        {
            DeactivateLifecycle();
            return;
        }

        isFadingOutOnSolidObstacle = true;
        solidObstacleFadeElapsedSeconds = 0f;
        ApplyRuntimeState();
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

        if (IsVisuallyOverlappingSolidObstacle(filter))
        {
            return true;
        }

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

    private bool IsVisuallyOverlappingSolidObstacle(ContactFilter2D filter)
    {
        if (useExternalVisual)
        {
            var visibleLength = CurrentVisibleLength;
            if (visibleLength <= Mathf.Epsilon)
            {
                return false;
            }

            var localCenter = externalVisualBoundsOffset;
            localCenter.x += GetVisualCenterX(visibleLength);
            var worldCenter = transform.TransformPoint(localCenter);
            var worldSize = Vector2.Scale(
                new Vector2(visibleLength, externalVisualBoundsSize.y),
                new Vector2(Mathf.Abs(transform.lossyScale.x), Mathf.Abs(transform.lossyScale.y)));
            var visualOverlapCount = Physics2D.OverlapBox(
                worldCenter,
                worldSize,
                transform.eulerAngles.z,
                filter,
                obstacleOverlapHits);
            for (var i = 0; i < visualOverlapCount; i++)
            {
                if (IsSolidObstacle(obstacleOverlapHits[i]))
                {
                    return true;
                }
            }

            return false;
        }

        if (spriteRenderer == null || !spriteRenderer.enabled || spriteRenderer.sprite == null)
        {
            return false;
        }

        var visibleBounds = spriteRenderer.bounds;
        if (visibleBounds.size.x <= Mathf.Epsilon || visibleBounds.size.y <= Mathf.Epsilon)
        {
            return false;
        }

        var hitCount = Physics2D.OverlapBox(
            visibleBounds.center,
            visibleBounds.size,
            0f,
            filter,
            obstacleOverlapHits);
        for (var i = 0; i < hitCount; i++)
        {
            if (IsSolidObstacle(obstacleOverlapHits[i]))
            {
                return true;
            }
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

    private void AdvanceSolidObstacleFadeOut()
    {
        if (!isFadingOutOnSolidObstacle)
        {
            return;
        }

        if (solidObstacleFadeOutDurationSeconds <= 0.0001f)
        {
            DeactivateLifecycle();
            return;
        }

        solidObstacleFadeElapsedSeconds = Mathf.Min(
            solidObstacleFadeOutDurationSeconds,
            solidObstacleFadeElapsedSeconds + Time.fixedDeltaTime);

        if (solidObstacleFadeElapsedSeconds >= solidObstacleFadeOutDurationSeconds)
        {
            DeactivateLifecycle();
        }
    }

    private void ApplyVisualState()
    {
        SyncSourceSpriteConfiguration();
        var visibleLength = Application.isPlaying ? CurrentVisibleLength : GetTargetFullVisibleLength();
        var clampedVisibleLength = Mathf.Clamp(visibleLength, 0f, GetTargetFullVisibleLength());
        if (!useExternalVisual && spriteRenderer != null)
        {
            ApplyVisibleSprite(clampedVisibleLength);
            var visualPosition = spriteRenderer.transform.localPosition;
            visualPosition.x = GetVisualCenterX(clampedVisibleLength);
            spriteRenderer.transform.localPosition = visualPosition;
            ApplySpriteRendererColor();
        }

        if (edgeCollider != null)
        {
            edgeCollider.points = new[]
            {
                new Vector2(GetVisibleStartX(clampedVisibleLength), edgeColliderSurfaceLocalY),
                new Vector2(GetVisibleEndX(clampedVisibleLength), edgeColliderSurfaceLocalY)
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

    private void ApplySpriteRendererColor()
    {
        if (spriteRenderer == null)
        {
            return;
        }

        var color = baseSpriteColor;
        color.a *= GetFadeOutAlphaMultiplier();
        spriteRenderer.color = color;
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

    private float GetFadeOutAlphaMultiplier()
    {
        if (!isFadingOutOnSolidObstacle || solidObstacleFadeOutDurationSeconds <= 0.0001f)
        {
            return 1f;
        }

        return 1f - Mathf.Clamp01(solidObstacleFadeElapsedSeconds / solidObstacleFadeOutDurationSeconds);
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

    private Snapshot CreateSnapshot()=>new(){Position=transform.position,Rotation=transform.rotation,LinearVelocity=body.linearVelocity,AngularVelocity=body.angularVelocity,GenerationElapsedSeconds=generationElapsedSeconds,SolidObstacleFadeElapsedSeconds=solidObstacleFadeElapsedSeconds,IsLifecyclePresent=isLifecyclePresent,IsFadingOutOnSolidObstacle=isFadingOutOnSolidObstacle,Simulated=body.simulated};
    private void EnsureHistory()
    {
        if (history != null)
        {
            return;
        }

        var manager = TimeRewindManager.Instance;
        if (manager != null)
        {
            history = new RewindStateTimeline<Snapshot>(this, manager.HistoryStore, new SnapshotCodec());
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

        if (!useExternalVisual && spriteRenderer == null)
        {
            spriteRenderer = GetComponentInChildren<SpriteRenderer>(true);
        }

        if (spriteRenderer != null && !baseSpriteColorInitialized)
        {
            baseSpriteColor = spriteRenderer.color;
            baseSpriteColorInitialized = true;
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
        if (useExternalVisual)
        {
            initialVisibleLength = Mathf.Clamp(initialVisibleLength, 0f, GetTargetFullVisibleLength());
            return;
        }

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
        solidObstacleFadeOutDurationSeconds = Mathf.Max(0f, solidObstacleFadeOutDurationSeconds);
        obstacleCheckDistance = Mathf.Max(0.01f, obstacleCheckDistance);
        EnsureReferences();
        SyncSourceSpriteConfiguration();
        NormalizeDirection();
        ApplyVisualState();
    }
}
