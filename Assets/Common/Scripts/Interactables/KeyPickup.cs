using UnityEngine;

[RequireComponent(typeof(Rigidbody2D), typeof(SpriteRenderer))]
[RewindState("game.key-pickup/v1")]
public sealed partial class KeyPickup : MonoBehaviour, IRewindEntityReferenceResolver, IRewindPostRestore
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
    }

    public void ResolveRewindEntityReferences(RewindEntityRegistry entityRegistry)
    {
        enemyHolder = entityRegistry.TryGetComponent<EnemyKeyState>(enemyHolderEntityId, out var holder)
            ? holder
            : null;
        SynchronizePhysicsState();
        SynchronizeVisualState();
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
            PcmSfx.Play(clip, transform.position, audioSource);
        }
    }
}
