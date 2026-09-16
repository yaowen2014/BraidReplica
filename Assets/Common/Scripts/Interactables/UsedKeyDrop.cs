using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(Rigidbody2D), typeof(Collider2D), typeof(SpriteRenderer))]
[RewindState("game.used-key-drop/v1")]
public sealed partial class UsedKeyDrop : MonoBehaviour, IRewindPhysicsIgnoreRelationProvider, IRewindPostRestore
{
    private Rigidbody2D body;
    private Collider2D bodyCollider;
    private SpriteRenderer spriteRenderer;
    private RewindEntity rewindEntity;
    private readonly HashSet<Collider2D> ignoredCharacterColliders = new();

    [RewindField] private bool isDropped;

    public bool IsDropped => isDropped;
    public RewindEntity RewindEntity => rewindEntity;

    private void Awake()
    {
        ResolveReferences();
        EnsureCentralizedRewindEntity();
        HideImmediate();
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
        SynchronizePhysicsState();
    }

    private void Update()
    {
        SynchronizeVisualState();
        SynchronizeNormalTimeCollisionIgnores();
    }

    private void OnDisable()
    {
        RestoreIgnoredCharacterCollisions();
    }

    private void Reset()
    {
        ResolveReferences();
        ApplyEditorDefaults();
        HideImmediate();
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

    public void ConfigureRuntimeRebuildRecipe(in RebuildRecipe recipe)
    {
        EnsureCentralizedRewindEntity();
        rewindEntity.ConfigureRuntimeRebuildRecipe(recipe);
    }

    public void DropAt(Vector3 worldPosition, Collider2D sourceCharacterCollider)
    {
        ResolveReferences();
        isDropped = true;
        transform.SetPositionAndRotation(worldPosition, Quaternion.identity);
        if (body != null)
        {
            body.linearVelocity = Vector2.zero;
            body.angularVelocity = 0f;
        }

        SynchronizePhysicsState();
        SynchronizeVisualState();
        RefreshIgnoredCharacterColliders(sourceCharacterCollider);
    }

    public void HideImmediate()
    {
        ResolveReferences();
        RestoreIgnoredCharacterCollisions();
        isDropped = false;
        transform.rotation = Quaternion.identity;
        if (body != null)
        {
            body.linearVelocity = Vector2.zero;
            body.angularVelocity = 0f;
        }

        SynchronizePhysicsState();
        SynchronizeVisualState();
    }

    public void CollectIgnoredEntityIds(List<long> destination)
    {
        if (!isDropped || rewindEntity == null || bodyCollider == null || !bodyCollider.enabled)
        {
            return;
        }

        AddEntityIds<PlayerController>(destination);
        AddEntityIds<EnemyPatrol>(destination);
    }

    private void SynchronizePhysicsState()
    {
        if (bodyCollider != null)
        {
            bodyCollider.enabled = isDropped;
        }

        if (body != null)
        {
            var manager = TimeRewindManager.Instance;
            body.simulated = isDropped && (manager == null || !manager.IsTimeControlActive);
        }

        if (!isDropped)
        {
            RestoreIgnoredCharacterCollisions();
        }
    }

    private void SynchronizeVisualState()
    {
        if (spriteRenderer != null)
        {
            spriteRenderer.enabled = isDropped;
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

        if (isDropped && bodyCollider != null && bodyCollider.enabled)
        {
            RefreshIgnoredCharacterColliders(null);
        }
        else
        {
            RestoreIgnoredCharacterCollisions();
        }
    }

    private void ResolveReferences()
    {
        body ??= GetComponent<Rigidbody2D>();
        bodyCollider ??= GetComponent<Collider2D>();
        spriteRenderer ??= GetComponent<SpriteRenderer>();
    }

    private void ApplyEditorDefaults()
    {
        if (bodyCollider != null)
        {
            bodyCollider.isTrigger = false;
        }
    }

    private void RefreshIgnoredCharacterColliders(Collider2D prioritizedCollider)
    {
        if (bodyCollider == null)
        {
            return;
        }

        var activeColliders = new HashSet<Collider2D>();
        AddCharacterCollider(prioritizedCollider, activeColliders);
        AddColliders<PlayerController>(activeColliders);
        AddColliders<EnemyPatrol>(activeColliders);

        foreach (var collider in ignoredCharacterColliders)
        {
            if (collider != null && !activeColliders.Contains(collider))
            {
                Physics2D.IgnoreCollision(bodyCollider, collider, false);
            }
        }

        ignoredCharacterColliders.RemoveWhere(collider => collider == null || !activeColliders.Contains(collider));
        foreach (var collider in activeColliders)
        {
            if (ignoredCharacterColliders.Add(collider))
            {
                Physics2D.IgnoreCollision(bodyCollider, collider, true);
            }
        }
    }

    private void RestoreIgnoredCharacterCollisions()
    {
        if (bodyCollider != null)
        {
            foreach (var collider in ignoredCharacterColliders)
            {
                if (collider != null)
                {
                    Physics2D.IgnoreCollision(bodyCollider, collider, false);
                }
            }
        }

        ignoredCharacterColliders.Clear();
    }

    private void AddColliders<T>(HashSet<Collider2D> destination) where T : Component
    {
        foreach (var component in FindObjectsByType<T>(FindObjectsSortMode.None))
        {
            var collider = component.GetComponent<Collider2D>();
            if (collider != null && collider.enabled && collider != bodyCollider)
            {
                destination.Add(collider);
            }
        }
    }

    private void AddCharacterCollider(Collider2D collider, HashSet<Collider2D> destination)
    {
        if (collider != null && collider.enabled && collider != bodyCollider)
        {
            destination.Add(collider);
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

    private void EnsureCentralizedRewindEntity()
    {
        rewindEntity ??= RewindFrameworkChannelBootstrap.EnsureRigidbody2DChannel(gameObject);
        if (TimeRewindManager.Instance != null)
        {
            TimeRewindManager.Instance.RegisterEntity(rewindEntity);
        }
    }
}
