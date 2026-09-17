using UnityEngine;

/// <summary>
/// A framework-owned state channel attached to the same GameObject as a
/// RewindEntity. Business components provide generated implementations of this
/// contract instead of owning component-local history.
/// </summary>
public interface IRewindEntityStateChannel
{
    string ChannelId { get; }
    int Version { get; }
    void WriteFullState(RewindStateWriter writer);
    void ApplyFullState(ref RewindStateReader reader);
}

/// <summary>
/// Runs after every target-frame channel payload has been applied. Implementers
/// resolve runtime component references exclusively from stored EntityIds.
/// </summary>
public interface IRewindEntityReferenceResolver
{
    void ResolveRewindEntityReferences(RewindEntityRegistry entityRegistry);
}

/// <summary>
/// Declares entity roots whose colliders must be ignored against the provider's
/// own entity. TimeRewindManager owns clearing and rebuilding those Physics2D
/// pairs at every restore boundary.
/// </summary>
public interface IRewindPhysicsIgnoreRelationProvider
{
    void CollectIgnoredEntityIds(System.Collections.Generic.List<long> destination);
}

/// <summary>
/// Optionally narrows the Collider pairs used for a declared rewind physics
/// ignore relation. Entity IDs identify the logical relation after lifecycle
/// restoration; this filter keeps auxiliary triggers out of a physical-only
/// relation when an entity owns more than one Collider2D.
/// </summary>
public interface IRewindPhysicsIgnoreColliderFilter
{
    bool ShouldIgnoreRewindPhysicsCollision(Collider2D sourceCollider, Collider2D targetCollider);
}

/// <summary>
/// Rebuilds non-authoritative component state after a complete target frame has
/// been materialized. Implementations must be idempotent and must not create
/// gameplay objects or mutate their authoritative rewind fields.
/// </summary>
public interface IRewindPostRestore
{
    void SynchronizeRewindDerivedState();
}

/// <summary>
/// Receives rewind-boundary notifications without opting into the legacy
/// component-owned history API.
/// </summary>
public interface IRewindTimeControlListener
{
    void OnRewindTimeControlStarted();
    void OnRewindTimeControlEnded();
}

/// <summary>
/// Shared migration helper for legacy framework components. It establishes one
/// logical identity and attaches each framework channel at most once.
/// </summary>
public static class RewindFrameworkChannelBootstrap
{
    public static RewindEntity EnsureTransformChannel(GameObject gameObject)
    {
        var entity = EnsureEntity(gameObject);
        if (gameObject.GetComponent<RewindTransformStateChannel>() == null)
        {
            gameObject.AddComponent<RewindTransformStateChannel>();
        }

        // Root Animator state belongs to the same logical entity as Transform.
        // This keeps existing gameplay bootstrap calls sufficient after the
        // The root owns Animator state; nested visual Animators never acquire
        // an independent rewind identity.
        EnsureRootAnimatorChannel(gameObject);
        EnsureNestedAnimatorPlaybackControllers(gameObject, entity);

        Register(entity);
        return entity;
    }

    public static RewindEntity EnsureRigidbody2DChannel(GameObject gameObject)
    {
        var entity = EnsureTransformChannel(gameObject);
        if (gameObject.GetComponent<RewindRigidbody2DStateChannel>() == null)
        {
            gameObject.AddComponent<RewindRigidbody2DStateChannel>();
        }

        Register(entity);
        return entity;
    }

    public static RewindEntity EnsureAnimatorChannel(GameObject gameObject)
    {
        var entity = EnsureEntity(gameObject);
        if (gameObject.GetComponent<RewindAnimatorStateChannel>() == null)
        {
            gameObject.AddComponent<RewindAnimatorStateChannel>();
        }

        Register(entity);
        return entity;
    }

    private static RewindEntity EnsureEntity(GameObject gameObject)
    {
        var entity = gameObject.GetComponent<RewindEntity>();
        return entity != null ? entity : gameObject.AddComponent<RewindEntity>();
    }

    private static void EnsureRootAnimatorChannel(GameObject gameObject)
    {
        if (gameObject.GetComponent<Animator>() != null &&
            gameObject.GetComponent<RewindAnimatorStateChannel>() == null)
        {
            gameObject.AddComponent<RewindAnimatorStateChannel>();
        }
    }

    private static void EnsureNestedAnimatorPlaybackControllers(GameObject gameObject, RewindEntity ownerEntity)
    {
        var animators = gameObject.GetComponentsInChildren<Animator>(true);
        for (var i = 0; i < animators.Length; i++)
        {
            var animator = animators[i];
            if (animator == null || animator.gameObject == gameObject ||
                animator.gameObject.GetComponent<RewindEntity>() != null)
            {
                continue;
            }

            var controller = animator.GetComponent<RewindNestedAnimatorPlaybackController>();
            if (controller == null)
            {
                controller = animator.gameObject.AddComponent<RewindNestedAnimatorPlaybackController>();
            }

            controller.SetOwner(ownerEntity);
        }
    }

    private static void Register(RewindEntity entity)
    {
        if (TimeRewindManager.Instance != null)
        {
            TimeRewindManager.Instance.RegisterEntity(entity);
        }
    }
}

[DisallowMultipleComponent]
[RequireComponent(typeof(RewindEntity))]
public sealed class RewindTransformStateChannel : MonoBehaviour, IRewindEntityStateChannel
{
    public string ChannelId => "unity.transform/v1";
    public int Version => 1;

    public void WriteFullState(RewindStateWriter writer)
    {
        writer.WriteVector3(transform.localPosition);
        writer.WriteQuaternion(transform.localRotation);
        writer.WriteVector3(transform.localScale);
    }

    public void ApplyFullState(ref RewindStateReader reader)
    {
        var localPosition = reader.ReadVector3();
        var localRotation = reader.ReadQuaternion();
        var localScale = reader.ReadVector3();
        transform.SetLocalPositionAndRotation(localPosition, localRotation);
        transform.localScale = localScale;
    }
}

[DisallowMultipleComponent]
[RequireComponent(typeof(RewindEntity), typeof(Rigidbody2D))]
public sealed class RewindRigidbody2DStateChannel : MonoBehaviour, IRewindEntityStateChannel
{
    [SerializeField] private Rigidbody2D body;
    private bool isTimeControlActive;
    private bool normalTimeSimulated;

    public string ChannelId => "unity.rigidbody2d/v1";
    public int Version => 1;

    private void Reset()
    {
        body = GetComponent<Rigidbody2D>();
    }

    private void Awake()
    {
        if (body == null)
        {
            body = GetComponent<Rigidbody2D>();
        }

        normalTimeSimulated = body != null && body.simulated;
    }

    public void WriteFullState(RewindStateWriter writer)
    {
        EnsureBody();
        if (!isTimeControlActive)
        {
            normalTimeSimulated = body.simulated;
        }

        writer.WriteVector2(body.position);
        writer.WriteSingle(body.rotation);
        writer.WriteVector2(body.linearVelocity);
        writer.WriteSingle(body.angularVelocity);
        writer.WriteSingle(body.gravityScale);
        writer.WriteInt32((int)body.constraints);
    }

    public void ApplyFullState(ref RewindStateReader reader)
    {
        EnsureBody();
        body.position = reader.ReadVector2();
        body.rotation = reader.ReadSingle();
        body.linearVelocity = reader.ReadVector2();
        body.angularVelocity = reader.ReadSingle();
        body.gravityScale = reader.ReadSingle();
        body.constraints = (RigidbodyConstraints2D)reader.ReadInt32();

        // simulated is deliberately not serialized. TimeRewindManager owns the
        // rewind freeze, while normal-time participation is derived from the
        // entity's semantic gameplay state.
        var manager = TimeRewindManager.Instance;
        if (manager != null && manager.IsTimeControlActive && GetComponent<IgnoreTimeRewind>() == null)
        {
            SetTimeControlActive(true);
        }
    }

    /// <summary>
    /// Applies manager-owned physical freezing without storing the transient
    /// <see cref="Rigidbody2D.simulated"/> value in rewind history. The value
    /// present when time control began is restored when leaving rewind; normal
    /// gameplay's authoritative state then owns later simulation changes.
    /// </summary>
    public void SetTimeControlActive(bool shouldBeActive)
    {
        EnsureBody();
        if (body == null || shouldBeActive == isTimeControlActive)
        {
            return;
        }

        isTimeControlActive = shouldBeActive;
        if (shouldBeActive)
        {
            normalTimeSimulated = body.simulated;
            body.linearVelocity = Vector2.zero;
            body.angularVelocity = 0f;
            body.simulated = false;
            return;
        }

        body.simulated = normalTimeSimulated;
    }

    private void EnsureBody()
    {
        if (body == null)
        {
            body = GetComponent<Rigidbody2D>();
        }
    }
}

/// <summary>
/// Framework-owned Animator channel for stable controller states. It restores
/// the evaluated state and ordinary parameters as one atomic payload. Unity
/// does not expose enough public state to serialize an arbitrary in-progress
/// transition blend, so transition-sensitive controllers remain on the legacy
/// compatibility path until a controller-specific reconstruction policy exists.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(RewindEntity), typeof(Animator))]
public sealed class RewindAnimatorStateChannel : MonoBehaviour, IRewindEntityStateChannel
{
    [SerializeField] private Animator animator;
    [SerializeField, Min(0)] private int layerIndex;

    // Animator.speed is forced to zero while the manager is restoring frames,
    // but this keeps the target frame's normal-time speed for resuming.
    private float restoredNormalSpeed = 1f;

    public string ChannelId => "unity.animator/v1";
    public int Version => 1;

    private void Reset()
    {
        animator = GetComponent<Animator>();
    }

    private void Awake()
    {
        EnsureAnimator();
        if (animator != null)
        {
            restoredNormalSpeed = animator.speed;
        }
    }

    private void Update()
    {
        if (animator == null)
        {
            return;
        }

        var manager = TimeRewindManager.Instance;
        if (manager != null && !manager.ShouldAdvanceWorldSimulation(this))
        {
            animator.speed = 0f;
        }
        else
        {
            animator.speed = restoredNormalSpeed;
        }
    }

    public void WriteFullState(RewindStateWriter writer)
    {
        EnsureAnimator();
        if (animator == null)
        {
            writer.WriteInt32(0);
            writer.WriteSingle(0f);
            writer.WriteSingle(1f);
            writer.WriteInt32(0);
            return;
        }

        var state = animator.GetCurrentAnimatorStateInfo(layerIndex);
        writer.WriteInt32(state.fullPathHash);
        // Do not modulo this value: a loop iteration can be semantically
        // meaningful to a controller and Animator.Play accepts the raw value.
        writer.WriteSingle(state.normalizedTime);
        writer.WriteSingle(restoredNormalSpeed);

        var descriptors = animator.parameters;
        var parameterCount = 0;
        for (var i = 0; i < descriptors.Length; i++)
        {
            if (IsSerializableParameter(descriptors[i].type))
            {
                parameterCount++;
            }
        }

        writer.WriteInt32(parameterCount);
        for (var i = 0; i < descriptors.Length; i++)
        {
            var descriptor = descriptors[i];
            if (!IsSerializableParameter(descriptor.type))
            {
                continue;
            }

            writer.WriteInt32(descriptor.nameHash);
            writer.WriteInt32((int)descriptor.type);
            switch (descriptor.type)
            {
                case AnimatorControllerParameterType.Float:
                    writer.WriteSingle(animator.GetFloat(descriptor.nameHash));
                    break;
                case AnimatorControllerParameterType.Int:
                    writer.WriteInt32(animator.GetInteger(descriptor.nameHash));
                    break;
                case AnimatorControllerParameterType.Bool:
                    writer.WriteBool(animator.GetBool(descriptor.nameHash));
                    break;
            }
        }
    }

    public void ApplyFullState(ref RewindStateReader reader)
    {
        EnsureAnimator();
        var stateHash = reader.ReadInt32();
        var normalizedTime = reader.ReadSingle();
        restoredNormalSpeed = reader.ReadSingle();
        var parameterCount = reader.ReadInt32();

        for (var i = 0; i < parameterCount; i++)
        {
            var hash = reader.ReadInt32();
            var type = (AnimatorControllerParameterType)reader.ReadInt32();
            if (animator == null)
            {
                ConsumeParameterValue(ref reader, type);
                continue;
            }

            switch (type)
            {
                case AnimatorControllerParameterType.Float:
                    animator.SetFloat(hash, reader.ReadSingle());
                    break;
                case AnimatorControllerParameterType.Int:
                    animator.SetInteger(hash, reader.ReadInt32());
                    break;
                case AnimatorControllerParameterType.Bool:
                    animator.SetBool(hash, reader.ReadBool());
                    break;
                default:
                    throw new System.InvalidOperationException($"Unsupported Animator parameter type '{type}'.");
            }
        }

        if (animator != null && stateHash != 0)
        {
            animator.Play(stateHash, layerIndex, normalizedTime);
            animator.Update(0f);
        }

        var manager = TimeRewindManager.Instance;
        if (animator != null)
        {
            animator.speed = manager != null && !manager.ShouldAdvanceWorldSimulation(this)
                ? 0f
                : restoredNormalSpeed;
        }
    }

    private void EnsureAnimator()
    {
        if (animator == null)
        {
            animator = GetComponent<Animator>();
        }
    }

    private static bool IsSerializableParameter(AnimatorControllerParameterType type)
    {
        return type == AnimatorControllerParameterType.Float ||
            type == AnimatorControllerParameterType.Int ||
            type == AnimatorControllerParameterType.Bool;
    }

    private static void ConsumeParameterValue(ref RewindStateReader reader, AnimatorControllerParameterType type)
    {
        switch (type)
        {
            case AnimatorControllerParameterType.Float:
                reader.ReadSingle();
                break;
            case AnimatorControllerParameterType.Int:
                reader.ReadInt32();
                break;
            case AnimatorControllerParameterType.Bool:
                reader.ReadBool();
                break;
            default:
                throw new System.InvalidOperationException($"Unsupported Animator parameter type '{type}'.");
        }
    }
}
