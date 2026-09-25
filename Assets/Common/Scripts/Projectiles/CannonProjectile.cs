using UnityEngine;
using UnityEngine.Rendering;

[RequireComponent(typeof(Collider2D), typeof(Rigidbody2D))]
public sealed class CannonProjectile : MonoBehaviour, IRewindEntityStateChannel, IRewindEntityReferenceResolver, IRewindPhysicsIgnoreRelationProvider, IRewindPostRestore, IRewindTimeControlListener, IRewindToImmuneCollisionSource
{
    [SerializeField] private Vector2 initialDirection = Vector2.right;
    [SerializeField, Min(0f)] private float moveSpeed = 8f;
    [SerializeField] private SpriteRenderer spriteRenderer;
    [SerializeField] private Collider2D bodyCollider;
    [SerializeField] private Rigidbody2D body;
    [SerializeField] private AudioClip[] hitProjectileClips;
    [SerializeField] private AudioClip[] hitPlayerClips;
    [SerializeField] private AudioClip[] hitWallClips;
    [SerializeField] private AudioClip[] hitOtherClips;
    private RewindEntity rewindEntity;

    private SpriteRenderer[] visualRenderers;
    private Transform ownerRoot;
    private long ownerEntityId;
    private Vector2 moveDirection = Vector2.right;
    private bool isLifecyclePresent = true;
    private bool referencesInitialized;
    private bool isCannonEjecting;
    private bool isBehindBarrelVisual;
    private long lifecycleEndedFrameId = -1;
    private Vector2 trajectoryAnchorPosition;
    private long trajectoryAnchorFrameId = -1;
    private Vector2 lifecycleOriginPosition;
    private float maxTravelDistance;
    private float ejectionElapsedTime;
    private Vector2 ejectionStartPosition;
    private long ejectionStartFrameId = -1;
    private Vector2 ejectionDirection = Vector2.right;
    private float ejectionDistance;
    private float ejectionDuration;
    private float ejectionVisualClearanceDistance;
    private SpriteRenderer ejectionBarrelRenderer;
    private SortingGroup ejectionCannonSortingGroup;
    private readonly CannonEjectionVisualState ejectionVisualState = new();

    public bool IsActiveInTimeline => isLifecyclePresent;
    public long LifecycleEndedFrameId => lifecycleEndedFrameId;
    public Vector2 CurrentVelocity => IsActiveInTimeline ? moveDirection * moveSpeed : Vector2.zero;
    public string ChannelId => "game.cannon-projectile/v1";
    public int Version => 2;

    /// <summary>Which kind of target this projectile just hit; used to pick the hit sound.</summary>
    private enum HitKind
    {
        Projectile,
        Player,
        Wall,
        Other
    }

    private void Awake()
    {
        EnsureReferences();
        EnsureCentralizedRewindComponents();
        NormalizeDirection();
        ApplyRuntimeState();
    }

    private void OnEnable()
    {
        EnsureReferences();
        EnsureCentralizedRewindComponents();
        isLifecyclePresent = true;
        lifecycleEndedFrameId = -1;
        ApplyRuntimeState();
    }

    private void OnValidate()
    {
        moveSpeed = Mathf.Max(0f, moveSpeed);
        EnsureReferences();
        NormalizeDirection();
    }

    private void FixedUpdate()
    {
        EnsureReferences();
        EnsureCentralizedRewindComponents();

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

        if (isCannonEjecting)
        {
            AdvanceCannonEjection(Time.fixedDeltaTime);
            return;
        }

        if (HasExceededConfiguredTravelDistance())
        {
            DeactivateLifecycle();
            return;
        }

        if (!body.simulated)
        {
            ApplyRuntimeState();
        }

        body.linearVelocity = CurrentVelocity;
        body.angularVelocity = 0f;
        UpdateCannonEjectionVisualClearance();
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (isCannonEjecting || !IsActiveInTimeline || other == null || other == bodyCollider || ShouldIgnoreCollider(other))
        {
            return;
        }

        var manager = TimeRewindManager.Instance;
        var shouldAdvanceProjectileSimulation = manager == null || manager.ShouldAdvanceWorldSimulation(this);

        if (TryGetProjectile(other, out var otherProjectile))
        {
            if (!shouldAdvanceProjectileSimulation)
            {
                return;
            }

            if (otherProjectile == this)
            {
                return;
            }

            if (!otherProjectile.IsActiveInTimeline)
            {
                return;
            }

            // Only the projectile that reaches this point plays the clip: the first handler flips
            // isLifecyclePresent on both projectiles, so the second one returns right above.
            PlayHitSound(HitKind.Projectile, other.ClosestPoint(transform.position));
            DeactivateLifecycle();
            otherProjectile.DeactivateLifecycle();
            return;
        }

        if (IsSolidObstacle(other))
        {
            if (!shouldAdvanceProjectileSimulation)
            {
                return;
            }

            PlayHitSound(HitKind.Wall, other.ClosestPoint(transform.position));
            DeactivateLifecycle();
            return;
        }

        TryApplyImpactToTarget(other, requireImmuneTarget: false);
    }

    public void Initialize(Transform ownerTransform, Vector2 direction, float speed)
    {
        EnsureReferences();
        ClearCannonEjectionState();
        ownerRoot = ownerTransform;
        ownerEntityId = ResolveEntityId(ownerTransform);
        moveDirection = NormalizeDirection(direction);
        moveSpeed = Mathf.Max(0f, speed);
        isLifecyclePresent = true;
        lifecycleEndedFrameId = -1;
        body.linearVelocity = CurrentVelocity;
        body.angularVelocity = 0f;
        transform.rotation = GetRotationForDirection(moveDirection);
        SetTrajectoryAnchor(transform.position, GetCurrentTimelineFrameId());
        lifecycleOriginPosition = transform.position;
        maxTravelDistance = 0f;
        IgnoreOwnerCollisions();
        ApplyRuntimeState();
    }

    public void WriteFullState(RewindStateWriter writer)
    {
        writer.WriteVector2(trajectoryAnchorPosition);
        writer.WriteInt64(trajectoryAnchorFrameId);
        writer.WriteVector2(moveDirection);
        writer.WriteSingle(moveSpeed);
        writer.WriteVector2(lifecycleOriginPosition);
        writer.WriteSingle(maxTravelDistance);
        writer.WriteBool(isCannonEjecting);
        writer.WriteBool(isBehindBarrelVisual);
        writer.WriteVector2(ejectionStartPosition);
        writer.WriteInt64(ejectionStartFrameId);
        writer.WriteVector2(ejectionDirection);
        writer.WriteSingle(ejectionDistance);
        writer.WriteSingle(ejectionDuration);
        writer.WriteSingle(ejectionVisualClearanceDistance);
        writer.WriteInt64(ownerEntityId);
    }

    public void ApplyFullState(ref RewindStateReader reader)
    {
        trajectoryAnchorPosition = reader.ReadVector2();
        trajectoryAnchorFrameId = reader.ReadInt64();
        moveDirection = NormalizeDirection(reader.ReadVector2());
        moveSpeed = Mathf.Max(0f, reader.ReadSingle());
        lifecycleOriginPosition = reader.ReadVector2();
        maxTravelDistance = Mathf.Max(0f, reader.ReadSingle());
        isCannonEjecting = reader.ReadBool();
        isBehindBarrelVisual = reader.ReadBool();
        ejectionStartPosition = reader.ReadVector2();
        ejectionStartFrameId = reader.ReadInt64();
        ejectionDirection = NormalizeDirection(reader.ReadVector2());
        ejectionDistance = reader.ReadSingle();
        ejectionDuration = reader.ReadSingle();
        ejectionVisualClearanceDistance = reader.ReadSingle();
        ownerEntityId = reader.ReadInt64();
    }

    public void ResolveRewindEntityReferences(RewindEntityRegistry entityRegistry)
    {
        if (ownerEntityId <= 0 && rewindEntity != null)
        {
            ownerEntityId = rewindEntity.RebuildRecipe.GeneratorEntityId;
        }

        ownerRoot = entityRegistry.TryGetEntity(ownerEntityId, out var ownerEntity)
            ? ownerEntity.transform
            : null;
    }

    public void CollectIgnoredEntityIds(System.Collections.Generic.List<long> destination)
    {
        if (ownerEntityId > 0)
        {
            destination.Add(ownerEntityId);
        }
    }

    public void BeginCannonLaunch(
        Transform ownerTransform,
        Transform muzzleTransform,
        Vector2 direction,
        float speed,
        CannonEjectionSettings settings,
        float configuredMaxTravelDistance)
    {
        EnsureReferences();
        settings.Validate();
        ClearCannonEjectionState();

        ownerRoot = ownerTransform;
        ownerEntityId = ResolveEntityId(ownerTransform);
        moveDirection = NormalizeDirection(direction);
        moveSpeed = Mathf.Max(0f, speed);
        isLifecyclePresent = true;
        lifecycleEndedFrameId = -1;
        lifecycleOriginPosition = muzzleTransform != null ? muzzleTransform.position : transform.position;
        maxTravelDistance = Mathf.Max(0f, configuredMaxTravelDistance);
        transform.rotation = GetRotationForDirection(moveDirection);
        IgnoreOwnerCollisions();

        if (!settings.IsEnabled || muzzleTransform == null)
        {
            if (muzzleTransform != null)
            {
                transform.position = muzzleTransform.position;
            }

            ApplyRuntimeState();
            body.linearVelocity = CurrentVelocity;
            body.angularVelocity = 0f;
            SetTrajectoryAnchor(transform.position, GetCurrentTimelineFrameId());
            return;
        }

        ejectionDirection = moveDirection;
        ejectionDistance = settings.distance;
        ejectionDuration = settings.duration;
        ejectionVisualClearanceDistance = settings.visualClearanceDistance;
        ejectionStartPosition = CannonEjectionUtility.GetStartPosition(muzzleTransform.position, ejectionDirection, settings);
        ejectionStartFrameId = GetCurrentTimelineFrameId();
        trajectoryAnchorPosition = ejectionStartPosition;
        trajectoryAnchorFrameId = ejectionStartFrameId;
        ejectionElapsedTime = 0f;
        ejectionBarrelRenderer = CannonEjectionUtility.FindBarrelRenderer(muzzleTransform);
        ejectionCannonSortingGroup = CannonEjectionUtility.FindCannonSortingGroup(muzzleTransform);
        isCannonEjecting = true;
        isBehindBarrelVisual = true;
        transform.position = ejectionStartPosition;
        body.position = ejectionStartPosition;
        body.linearVelocity = Vector2.zero;
        body.angularVelocity = 0f;
        body.simulated = false;
        bodyCollider.enabled = false;
        ejectionVisualState.PlaceBehindBarrel(transform, ejectionCannonSortingGroup, ejectionBarrelRenderer);
    }

    public void SynchronizeRewindDerivedState()
    {
        EnsureReferences();
        ApplyRuntimeState();
        ApplyCannonEjectionVisualState();
    }

    public void CollectRewindToImmuneCollisionColliders(System.Collections.Generic.List<Collider2D> destination)
    {
        EnsureReferences();
        if (destination == null || bodyCollider == null || !bodyCollider.enabled ||
            !IsActiveInTimeline || isCannonEjecting)
        {
            return;
        }

        destination.Add(bodyCollider);
    }

    public void ApplyRewindToImmuneCollision(Collider2D immuneTarget)
    {
        // This is deliberately target-only. A rewind frame remains the
        // projectile's authority, so this path must never deactivate or move
        // the projectile even when its normal-time collision would do so.
        TryApplyImpactToTarget(immuneTarget, requireImmuneTarget: true);
    }

    public void OnRewindTimeControlStarted()
    {
        ApplyRuntimeState();
    }

    public void OnRewindTimeControlEnded()
    {
        SynchronizeRewindDerivedState();
    }

    private void DeactivateLifecycle()
    {
        if (!isLifecyclePresent)
        {
            return;
        }

        isLifecyclePresent = false;
        var manager = TimeRewindManager.Instance;
        lifecycleEndedFrameId = manager != null ? manager.NextTimelineFrameId : -1;
        ApplyRuntimeState();

        // Factory-owned cannon projectiles can be materialized again from the
        // global timeline, so they do not need to remain inactive for the
        // rewind window. Preserve the legacy inactive fallback for an authored
        // projectile that has no rebuild recipe.
        if (rewindEntity != null && !string.IsNullOrWhiteSpace(rewindEntity.RebuildRecipe.FactoryKey))
        {
            DestroyLifecycleObject();
        }
        else
        {
            gameObject.SetActive(false);
        }
    }

    private void DestroyLifecycleObject()
    {
        if (Application.isPlaying)
        {
            Destroy(gameObject);
            return;
        }

        DestroyImmediate(gameObject);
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
        var shouldFreezeInRewind = ShouldFreezeInRewind();
        if (!shouldBeActive || shouldFreezeInRewind || isCannonEjecting)
        {
            body.linearVelocity = Vector2.zero;
            body.angularVelocity = 0f;
        }

        bodyCollider.enabled = shouldBeActive && !isCannonEjecting;
        if (visualRenderers != null)
        {
            for (var i = 0; i < visualRenderers.Length; i++)
            {
                var renderer = visualRenderers[i];
                if (renderer != null)
                {
                    renderer.enabled = shouldBeActive;
                }
            }
        }

        var manager = TimeRewindManager.Instance;
        body.simulated = shouldBeActive &&
            !isCannonEjecting &&
            (manager == null || !manager.IsDeathFreezeActive) &&
            (manager == null || manager.ShouldAdvanceWorldSimulation(this));

        if (body.simulated && !isCannonEjecting)
        {
            body.linearVelocity = CurrentVelocity;
            body.angularVelocity = 0f;
        }
    }

    private void EnsureCentralizedRewindComponents()
    {
        // Use the shared root bootstrap so this factory-created entity receives
        // Transform, Rigidbody2D and (when present) Animator state channels.
        rewindEntity = RewindFrameworkChannelBootstrap.EnsureRigidbody2DChannel(gameObject);

        var manager = TimeRewindManager.Instance;
        if (manager != null)
        {
            manager.RegisterEntity(rewindEntity);
        }
    }

    private static long ResolveEntityId(Transform ownerTransform)
    {
        if (ownerTransform == null)
        {
            return 0;
        }

        var entity = ownerTransform.GetComponentInParent<RewindEntity>();
        return entity != null ? entity.EntityId : 0;
    }

    private void SetTrajectoryAnchor(Vector2 position, long frameId)
    {
        trajectoryAnchorPosition = position;
        trajectoryAnchorFrameId = frameId;
    }

    private long GetCurrentTimelineFrameId()
    {
        var captureFrameId = RewindTimelineFrameContext.CaptureFrameId;
        if (captureFrameId >= 0)
        {
            return captureFrameId;
        }

        var manager = TimeRewindManager.Instance;
        return manager != null ? manager.NextTimelineFrameId : -1;
    }


    private void EnsureReferences()
    {
        if (referencesInitialized)
        {
            return;
        }

        body = body != null ? body : GetComponent<Rigidbody2D>();
        bodyCollider = bodyCollider != null ? bodyCollider : GetComponent<Collider2D>();
        spriteRenderer = spriteRenderer != null ? spriteRenderer : GetComponentInChildren<SpriteRenderer>();
        visualRenderers = GetComponentsInChildren<SpriteRenderer>(true);

        if (body != null)
        {
        }

        referencesInitialized = body != null && bodyCollider != null;
    }

    private void NormalizeDirection()
    {
        moveDirection = NormalizeDirection(initialDirection);
    }

    private static Vector2 NormalizeDirection(Vector2 direction)
    {
        return direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector2.right;
    }

    private void IgnoreOwnerCollisions()
    {
        if (bodyCollider == null || ownerRoot == null)
        {
            return;
        }

        var ownerColliders = ownerRoot.GetComponentsInChildren<Collider2D>(true);
        for (var i = 0; i < ownerColliders.Length; i++)
        {
            var ownerCollider = ownerColliders[i];
            if (ownerCollider != null)
            {
                Physics2D.IgnoreCollision(bodyCollider, ownerCollider, true);
            }
        }
    }

    private void AdvanceCannonEjection(float deltaTime)
    {
        ejectionElapsedTime = Mathf.Min(ejectionDuration, ejectionElapsedTime + Mathf.Max(0f, deltaTime));
        var ejectionPosition = CannonEjectionUtility.EvaluatePosition(
            ejectionStartPosition,
            ejectionDirection,
            ejectionDistance,
            ejectionDuration,
            ejectionElapsedTime,
            moveSpeed);
        transform.position = ejectionPosition;
        body.position = ejectionPosition;

        if (ejectionElapsedTime + 0.0001f < ejectionDuration)
        {
            return;
        }

        var muzzlePosition = ejectionStartPosition + ejectionDirection * ejectionDistance;
        transform.position = muzzlePosition;
        body.position = muzzlePosition;
        isCannonEjecting = false;
        SetTrajectoryAnchor(muzzlePosition, GetCurrentTimelineFrameId());
        ApplyRuntimeState();
        body.linearVelocity = CurrentVelocity;
        body.angularVelocity = 0f;
    }

    private void UpdateCannonEjectionVisualClearance()
    {
        if (!isBehindBarrelVisual || isCannonEjecting)
        {
            return;
        }

        var muzzlePosition = ejectionStartPosition + ejectionDirection * ejectionDistance;
        var distanceBeyondMuzzle = Vector2.Dot((Vector2)transform.position - muzzlePosition, ejectionDirection);
        if (distanceBeyondMuzzle + 0.0001f < ejectionVisualClearanceDistance)
        {
            return;
        }

        isBehindBarrelVisual = false;
        ejectionVisualState.RestoreOriginalSorting();
    }

    private bool HasExceededConfiguredTravelDistance()
    {
        return maxTravelDistance > 0f &&
               ((Vector2)transform.position - lifecycleOriginPosition).sqrMagnitude >=
               maxTravelDistance * maxTravelDistance;
    }

    private void ApplyCannonEjectionVisualState()
    {
        if (isBehindBarrelVisual)
        {
            ejectionVisualState.PlaceBehindBarrel(transform, ejectionCannonSortingGroup, ejectionBarrelRenderer);
        }
        else
        {
            ejectionVisualState.RestoreOriginalSorting();
        }
    }

    private void ClearCannonEjectionState()
    {
        isCannonEjecting = false;
        isBehindBarrelVisual = false;
        ejectionElapsedTime = 0f;
        ejectionStartFrameId = -1;
        trajectoryAnchorPosition = transform.position;
        trajectoryAnchorFrameId = GetCurrentTimelineFrameId();
        ejectionDistance = 0f;
        ejectionDuration = 0f;
        ejectionVisualClearanceDistance = 0f;
        ejectionVisualState.RestoreOriginalSorting();
    }

    private bool ShouldIgnoreCollider(Collider2D other)
    {
        return ownerRoot != null && other.transform.IsChildOf(ownerRoot);
    }

    private bool ShouldFreezeInRewind()
    {
        var manager = TimeRewindManager.Instance;
        return manager != null && manager.IsRewindingFor(this);
    }

    private static bool ShouldDamageTarget(Component target)
    {
        var manager = TimeRewindManager.Instance;
        return manager == null || manager.ShouldAdvanceWorldSimulation(target);
    }

    private bool TryApplyImpactToTarget(Collider2D other, bool requireImmuneTarget)
    {
        if (isCannonEjecting || !IsActiveInTimeline || other == null || other == bodyCollider || ShouldIgnoreCollider(other) ||
            (requireImmuneTarget && other.GetComponentInParent<IgnoreTimeRewind>() == null))
        {
            return false;
        }

        if (TryGetEnemy(other, out var enemy) && !enemy.IsDead)
        {
            if (!ShouldDamageTarget(enemy))
            {
                return false;
            }

            PlayHitSound(HitKind.Other, other.ClosestPoint(transform.position));
            enemy.Die();
            return true;
        }

        if (TryGetPlayer(other, out var player) && !player.IsDead)
        {
            if (!ShouldDamageTarget(player))
            {
                return false;
            }

            PlayHitSound(HitKind.Player, other.ClosestPoint(transform.position));
            player.Die();
            return true;
        }

        return false;
    }

    private static bool TryGetEnemy(Collider2D other, out CommonEnemyBehaviour enemy)
    {
        return CommonEnemyResolver.TryResolve(other, out enemy);
    }

    private static bool TryGetPlayer(Collider2D other, out PlayerController player)
    {
        player = other.GetComponent<PlayerController>() ?? other.GetComponentInParent<PlayerController>();
        return player != null && player.IsBodyCollider(other);
    }

    private static bool TryGetProjectile(Collider2D other, out CannonProjectile projectile)
    {
        projectile = other.GetComponent<CannonProjectile>() ?? other.GetComponentInParent<CannonProjectile>();
        return projectile != null;
    }

    private static bool IsSolidObstacle(Collider2D other)
    {
        return other.GetComponentInParent<SolidObstacleMarker>() != null;
    }

    /// <summary>
    /// Plays the hit clip bound to this projectile. The clip goes through <see cref="PcmSfx.Play"/>:
    /// with the PCM path enabled the sound becomes a timeline <c>SoundEntity</c> (independent of this
    /// GameObject, which is destroyed on impact), otherwise it falls back to the owning cannon's
    /// persistent AudioSource.
    /// </summary>
    private void PlayHitSound(HitKind kind, Vector2 hitPosition)
    {
        AudioClip[] clips;
        switch (kind)
        {
            case HitKind.Projectile:
                clips = hitProjectileClips;
                break;
            case HitKind.Player:
                clips = hitPlayerClips;
                break;
            case HitKind.Wall:
                clips = hitWallClips;
                break;
            default:
                clips = hitOtherClips;
                break;
        }

        if (clips == null || clips.Length == 0)
        {
            return;
        }

        var availableClipCount = 0;
        for (var i = 0; i < clips.Length; i++)
        {
            if (clips[i] != null)
            {
                availableClipCount++;
            }
        }

        if (availableClipCount == 0)
        {
            return;
        }

        var selectedClipIndex = Random.Range(0, availableClipCount);
        for (var i = 0; i < clips.Length; i++)
        {
            var clip = clips[i];
            if (clip == null)
            {
                continue;
            }

            if (selectedClipIndex-- == 0)
            {
                PcmSfx.Play(clip, hitPosition, ResolveSfxFallbackSource());
                return;
            }
        }
    }

    /// <summary>
    /// Resolves the persistent source used by the legacy (non-PCM) fallback: the owning cannon's
    /// AudioSource. The PCM path ignores it.
    /// </summary>
    private AudioSource ResolveSfxFallbackSource()
    {
        return ownerRoot != null &&
               ownerRoot.TryGetComponent<ProjectileCannonSpawner>(out var spawner)
            ? spawner.SfxFallbackSource
            : null;
    }

    private static Quaternion GetRotationForDirection(Vector2 direction)
    {
        var angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
        return Quaternion.Euler(0f, 0f, angle);
    }
}
