using System;
using UnityEngine;

/// <summary>
/// Marks one logical GameObject as the unit of rewind identity and lifecycle.
/// Components on this GameObject contribute state channels but never receive
/// independent historical identities.
/// </summary>
[DisallowMultipleComponent]
public sealed class RewindEntity : MonoBehaviour
{
    [SerializeField] private bool sceneBound = true;
    [SerializeField, Tooltip("Unique stable key for a scene-bound entity. This key determines its EntityId independently of registration order.")]
    private string sceneBindingKey;
    [SerializeField] private RebuildRecipe rebuildRecipe;

    private long entityId;

    public long EntityId => entityId;
    public bool IsBound => entityId > 0;
    public bool IsSceneBound => sceneBound;
    public string SceneBindingKey => sceneBindingKey;
    public RebuildRecipe RebuildRecipe => rebuildRecipe;

    internal void Bind(long value)
    {
        if (value <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(value));
        }

        if (entityId != 0 && entityId != value)
        {
            throw new InvalidOperationException($"{name} is already bound to EntityId {entityId}.");
        }

        entityId = value;
    }

    internal void ClearBinding()
    {
        entityId = 0;
    }

    /// <summary>Assigns the recipe for a runtime-created logical entity.</summary>
    internal void ConfigureRuntimeRebuildRecipe(RebuildRecipe recipe)
    {
        sceneBound = false;
        rebuildRecipe = recipe;
    }

    private void OnValidate()
    {
        sceneBindingKey = sceneBindingKey?.Trim();
    }

    private void OnEnable()
    {
        if (Application.isPlaying && TimeRewindManager.Instance != null)
        {
            TimeRewindManager.Instance.RegisterEntity(this);
        }
    }

    private void OnDestroy()
    {
        if (TimeRewindManager.Instance != null)
        {
            TimeRewindManager.Instance.UnregisterEntity(this);
        }
    }
}

/// <summary>Marks a component as a generated rewind state channel.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class RewindStateAttribute : Attribute
{
    public RewindStateAttribute(string channelId = null, int version = 1)
    {
        ChannelId = channelId;
        Version = version;
    }

    public string ChannelId { get; }
    public int Version { get; }
}

/// <summary>Marks an authoritative business field to be encoded by generated rewind code.</summary>
[AttributeUsage(AttributeTargets.Field, Inherited = false)]
public sealed class RewindFieldAttribute : Attribute
{
}

/// <summary>Marks a long EntityId field as a relation resolved after structure restore.</summary>
[AttributeUsage(AttributeTargets.Field, Inherited = false)]
public sealed class RewindEntityRefAttribute : Attribute
{
}
