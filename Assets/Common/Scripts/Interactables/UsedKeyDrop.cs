using UnityEngine;

[RequireComponent(typeof(Rigidbody2D), typeof(Collider2D), typeof(SpriteRenderer))]
[RewindState("game.used-key-drop/v1")]
public sealed partial class UsedKeyDrop : MonoBehaviour, IRewindPostRestore
{
    private Rigidbody2D body;
    private Collider2D bodyCollider;
    private SpriteRenderer spriteRenderer;
    private RewindEntity rewindEntity;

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

    public void DropAt(Vector3 worldPosition)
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
    }

    public void HideImmediate()
    {
        ResolveReferences();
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

    private void EnsureCentralizedRewindEntity()
    {
        rewindEntity ??= RewindFrameworkChannelBootstrap.EnsureRigidbody2DChannel(gameObject);
        if (TimeRewindManager.Instance != null)
        {
            TimeRewindManager.Instance.RegisterEntity(rewindEntity);
        }
    }
}
