using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(Rigidbody2D), typeof(SpriteRenderer))]
[RewindState("game.key-pickup/v1")]
public sealed partial class KeyPickup : MonoBehaviour, IRewindEntityReferenceResolver, IRewindPhysicsIgnoreRelationProvider, IRewindPhysicsIgnoreColliderFilter, IRewindPostRestore, IRewindTimeControlListener
{
    [SerializeField, Min(0f)] private float dropGroundSearchDistance = 8f;
    [SerializeField, Min(0f)] private float dropGroundProbeHeight = 0.5f;
    [SerializeField, Min(0f)] private float dropGroundSurfacePadding = 0.02f;
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip playerPickupClip;
    [SerializeField] private AudioClip playerExemptPickupClip;
    [SerializeField] private AudioClip enemyPickupClip;

    private Rigidbody2D body;
    private Collider2D physicsCollider;
    private Collider2D pickupTrigger;
    private SpriteRenderer spriteRenderer;
    private RewindEntity rewindEntity;
    private EnemyKeyState enemyHolder;
    private readonly HashSet<Collider2D> ignoredDynamicColliders = new();

    [RewindField] private bool isCollected;
    [RewindEntityRef] private long enemyHolderEntityId;

    public bool IsCollected => isCollected;
    public EnemyKeyState EnemyHolder => enemyHolder;

    private void Awake()
    {
        ResolveReferences();
        EnsureCentralizedRewindEntity();
        SynchronizePhysicsState();
        SynchronizeVisualState();
    }

    private void OnEnable()
    {
        ResolveReferences();
        EnsureCentralizedRewindEntity();
        SynchronizePhysicsState();
        SynchronizeVisualState();
    }

    private void FixedUpdate()
    {
        // Collider state must be ready before the next physics simulation.
        SynchronizePhysicsState();
    }

    private void Update()
    {
        SynchronizeVisualState();
        SynchronizeNormalTimeCollisionIgnores();
    }

    private void OnDisable()
    {
        RestoreIgnoredDynamicCollisions();
    }

    private void Reset()
    {
        ResolveReferences();
        ApplyEditorDefaults();
        SynchronizePhysicsState();
        SynchronizeVisualState();
    }

    private void OnValidate()
    {
        ResolveReferences();
        ApplyEditorDefaults();
        if (!Application.isPlaying)
        {
            SynchronizePhysicsState();
            SynchronizeVisualState();
        }
    }

    private void OnTriggerEnter2D(Collider2D other) => TryCollect(other);
    private void OnTriggerStay2D(Collider2D other) => TryCollect(other);

    public void ReleaseToScene(Vector3 preferredWorldPosition)
    {
        ResolveReferences();
        enemyHolder = null;
        enemyHolderEntityId = 0;
        isCollected = false;
        transform.SetPositionAndRotation(ResolveDropPosition(preferredWorldPosition), Quaternion.identity);
        if (body != null)
        {
            body.linearVelocity = Vector2.zero;
            body.angularVelocity = 0f;
        }

        SynchronizePhysicsState();
        SynchronizeVisualState();
        SynchronizeNormalTimeCollisionIgnores();
    }

    public void ResolveRewindEntityReferences(RewindEntityRegistry entityRegistry)
    {
        enemyHolder = entityRegistry.TryGetComponent<EnemyKeyState>(enemyHolderEntityId, out var holder)
            ? holder
            : null;
        SynchronizePhysicsState();
        SynchronizeVisualState();
    }

    public void CollectIgnoredEntityIds(List<long> destination)
    {
        if (isCollected || rewindEntity == null || physicsCollider == null || !physicsCollider.enabled)
        {
            return;
        }

        AddEntityIds<PlayerController>(destination);
        AddEntityIds<EnemyPatrol>(destination);
        AddEntityIds<AmbushRabbitEnemy>(destination);
        AddEntityIds<CannonProjectile>(destination);
    }

    /// <summary>
    /// The pickup trigger must stay contactable after a restore. Only the
    /// solid key body participates in dynamic collision suppression.
    /// </summary>
    public bool ShouldIgnoreRewindPhysicsCollision(Collider2D sourceCollider, Collider2D targetCollider)
    {
        return sourceCollider != null && sourceCollider == physicsCollider &&
               targetCollider != null && !targetCollider.isTrigger;
    }

    public void OnRewindTimeControlStarted()
    {
    }

    public void OnRewindTimeControlEnded()
    {
        // The manager clears restore-only pairs before this notification. Put
        // back the normal-time body-only ignores immediately, without waiting
        // for this component's next Update.
        SynchronizeNormalTimeCollisionIgnores();
    }

    private void TryCollect(Collider2D other)
    {
        var manager = TimeRewindManager.Instance;
        if ((manager != null && !manager.ShouldAdvanceWorldSimulation(this)) || isCollected)
        {
            return;
        }

        var ignoreTimeRewind = GetComponent<IgnoreTimeRewind>() != null;
        var playerKeyState = ResolvePlayerKeyState(other);
        if (playerKeyState != null && playerKeyState.TryAcquireKey(ignoreTimeRewind))
        {
            CollectForPlayer(ignoreTimeRewind);
            return;
        }

        var enemyKeyState = ResolveEnemyKeyState(other);
        if (enemyKeyState != null && enemyKeyState.TryAcquireKey(this, ignoreTimeRewind))
        {
            CollectForEnemy(enemyKeyState);
        }
    }

    private void CollectForPlayer(bool ignoreTimeRewind)
    {
        PlayPickupClip(ignoreTimeRewind ? playerExemptPickupClip : playerPickupClip);
        isCollected = true;
        enemyHolder = null;
        enemyHolderEntityId = 0;
        SynchronizePhysicsState();
        SynchronizeVisualState();
    }

    private void CollectForEnemy(EnemyKeyState keyState)
    {
        PlayPickupClip(enemyPickupClip);
        isCollected = true;
        enemyHolder = keyState;
        enemyHolderEntityId = keyState.GetComponent<RewindEntity>()?.EntityId ?? 0;
        SynchronizePhysicsState();
        SynchronizeVisualState();
    }

    private void SynchronizePhysicsState()
    {
        var shouldExistInWorld = !isCollected;
        SetColliderStates(shouldExistInWorld, shouldExistInWorld);
        if (body != null)
        {
            var manager = TimeRewindManager.Instance;
            body.simulated = shouldExistInWorld && (manager == null || !manager.IsTimeControlActive);
        }

        if (!shouldExistInWorld)
        {
            RestoreIgnoredDynamicCollisions();
        }
    }

    private void SynchronizeVisualState()
    {
        if (spriteRenderer != null)
        {
            spriteRenderer.enabled = !isCollected;
        }
    }

    public void SynchronizeRewindDerivedState()
    {
        SynchronizePhysicsState();
        SynchronizeVisualState();
    }

    private void SynchronizeNormalTimeCollisionIgnores()
    {
        var manager = TimeRewindManager.Instance;
        if (manager != null && manager.IsTimeControlActive)
        {
            return;
        }

        if (!isCollected && physicsCollider != null && physicsCollider.enabled)
        {
            RefreshIgnoredDynamicColliders();
        }
        else
        {
            RestoreIgnoredDynamicCollisions();
        }
    }

    private Vector3 ResolveDropPosition(Vector3 preferredWorldPosition)
    {
        var resolvedPosition = preferredWorldPosition;
        resolvedPosition.z = transform.position.z;
        var origin = preferredWorldPosition + Vector3.up * dropGroundProbeHeight;
        var hit = Physics2D.Raycast(origin, Vector2.down, dropGroundSearchDistance + dropGroundProbeHeight);
        if (hit.collider == null || hit.collider == pickupTrigger || hit.collider == physicsCollider || hit.collider.isTrigger)
        {
            return resolvedPosition;
        }

        var halfHeight = physicsCollider != null ? physicsCollider.bounds.extents.y : 0f;
        if (spriteRenderer != null)
        {
            halfHeight = Mathf.Max(halfHeight, spriteRenderer.bounds.extents.y);
        }

        resolvedPosition.y = hit.point.y + halfHeight + dropGroundSurfacePadding;
        return resolvedPosition;
    }

    private void ResolveReferences()
    {
        body ??= GetComponent<Rigidbody2D>();
        if (physicsCollider == null || pickupTrigger == null)
        {
            foreach (var candidate in GetComponents<Collider2D>())
            {
                if (candidate.isTrigger)
                {
                    pickupTrigger ??= candidate;
                }
                else
                {
                    physicsCollider ??= candidate;
                }
            }
        }

        spriteRenderer ??= GetComponent<SpriteRenderer>();
        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>();
            if (audioSource == null && Application.isPlaying)
            {
                audioSource = gameObject.AddComponent<AudioSource>();
            }
        }

        if (audioSource != null)
        {
            audioSource.playOnAwake = false;
            audioSource.loop = false;
            SpatialSfxAudio.Apply(audioSource);
        }

        ApplyEditorDefaults();
    }

    private void ApplyEditorDefaults()
    {
        if (physicsCollider != null)
        {
            physicsCollider.isTrigger = false;
        }

        if (pickupTrigger != null)
        {
            pickupTrigger.isTrigger = true;
        }
    }

    private void SetColliderStates(bool physicsEnabled, bool pickupEnabled)
    {
        if (physicsCollider != null)
        {
            physicsCollider.enabled = physicsEnabled;
        }

        if (pickupTrigger != null)
        {
            pickupTrigger.enabled = pickupEnabled;
        }
    }

    private void RefreshIgnoredDynamicColliders()
    {
        var activeColliders = new HashSet<Collider2D>();
        AddColliders<PlayerController>(activeColliders);
        AddColliders<EnemyPatrol>(activeColliders);
        AddColliders<AmbushRabbitEnemy>(activeColliders);
        AddColliders<CannonProjectile>(activeColliders);

        foreach (var collider in ignoredDynamicColliders)
        {
            if (collider != null && !activeColliders.Contains(collider))
            {
                Physics2D.IgnoreCollision(physicsCollider, collider, false);
            }
        }

        ignoredDynamicColliders.RemoveWhere(collider => collider == null || !activeColliders.Contains(collider));
        foreach (var collider in activeColliders)
        {
            if (ignoredDynamicColliders.Add(collider))
            {
                Physics2D.IgnoreCollision(physicsCollider, collider, true);
            }
        }
    }

    private void RestoreIgnoredDynamicCollisions()
    {
        if (physicsCollider != null)
        {
            foreach (var collider in ignoredDynamicColliders)
            {
                if (collider != null)
                {
                    Physics2D.IgnoreCollision(physicsCollider, collider, false);
                }
            }
        }

        ignoredDynamicColliders.Clear();
    }

    private void AddColliders<T>(HashSet<Collider2D> destination) where T : Component
    {
        foreach (var component in FindObjectsByType<T>(FindObjectsSortMode.None))
        {
            var collider = component.GetComponent<Collider2D>();
            if (collider != null && collider.enabled && collider != physicsCollider)
            {
                destination.Add(collider);
            }
        }
    }

    private void AddEntityIds<T>(List<long> destination) where T : Component
    {
        foreach (var component in FindObjectsByType<T>(FindObjectsSortMode.None))
        {
            var entity = component.GetComponent<RewindEntity>();
            if (entity != null && entity.EntityId > 0 && entity.EntityId != rewindEntity.EntityId)
            {
                destination.Add(entity.EntityId);
            }
        }
    }

    private static PlayerKeyState ResolvePlayerKeyState(Collider2D other)
    {
        if (other == null)
        {
            return null;
        }

        return other.GetComponent<PlayerKeyState>() ?? other.attachedRigidbody?.GetComponent<PlayerKeyState>() ?? other.GetComponentInParent<PlayerKeyState>();
    }

    private static EnemyKeyState ResolveEnemyKeyState(Collider2D other)
    {
        if (other == null)
        {
            return null;
        }

        var keyState = other.GetComponent<EnemyKeyState>() ?? other.attachedRigidbody?.GetComponent<EnemyKeyState>() ?? other.GetComponentInParent<EnemyKeyState>();
        if (keyState != null)
        {
            return keyState;
        }

        var enemy = other.GetComponent<EnemyPatrol>() ?? other.attachedRigidbody?.GetComponent<EnemyPatrol>() ?? other.GetComponentInParent<EnemyPatrol>();
        return enemy != null && Application.isPlaying ? enemy.gameObject.AddComponent<EnemyKeyState>() : null;
    }

    private void EnsureCentralizedRewindEntity()
    {
        rewindEntity ??= RewindFrameworkChannelBootstrap.EnsureRigidbody2DChannel(gameObject);
        if (TimeRewindManager.Instance != null)
        {
            TimeRewindManager.Instance.RegisterEntity(rewindEntity);
        }
    }

    private void PlayPickupClip(AudioClip clip)
    {
        if (audioSource != null && clip != null)
        {
            audioSource.PlayOneShot(clip);
        }
    }
}
