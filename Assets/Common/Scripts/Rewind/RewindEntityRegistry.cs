using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Runtime-only EntityId to GameObject index. Historical entity descriptions
/// belong to keyframe segments in RewindHistoryStore; this registry only tracks
/// currently materialized Unity instances and shared factories.
/// </summary>
public sealed class RewindEntityRegistry
{
    // Runtime-created IDs occupy the low range. Scene IDs are deterministically
    // derived from an explicit binding key and tagged into a disjoint range so
    // registration order can never change a fixed scene object's identity.
    private const long SceneEntityIdTag = 1L << 62;
    private const long SceneEntityIdPayloadMask = SceneEntityIdTag - 1;
    private readonly Dictionary<long, RewindEntity> entitiesById = new();
    private readonly Dictionary<RewindEntity, long> idsByEntity = new();
    private readonly Dictionary<string, RewindEntity> sceneEntitiesByBindingKey = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IRewindEntityFactory> factoriesByKey = new(StringComparer.Ordinal);
    private long nextEntityId = 1;

    public long NextEntityId => nextEntityId;
    public int LiveEntityCount => entitiesById.Count;

    public long Register(RewindEntity entity)
    {
        if (entity == null)
        {
            throw new ArgumentNullException(nameof(entity));
        }

        if (idsByEntity.TryGetValue(entity, out var existingId))
        {
            return existingId;
        }

        var entityId = entity.IsBound
            ? entity.EntityId
            : entity.IsSceneBound && !string.IsNullOrWhiteSpace(entity.SceneBindingKey)
                ? GetStableSceneEntityId(entity.SceneBindingKey)
                : AllocateRuntimeEntityId();
        if (entityId <= 0 || entitiesById.ContainsKey(entityId))
        {
            throw new InvalidOperationException($"EntityId {entityId} is already registered.");
        }

        entity.Bind(entityId);
        entitiesById.Add(entityId, entity);
        idsByEntity.Add(entity, entityId);
        IndexSceneBoundEntity(entity);
        AdvanceRuntimeIdPast(entityId);
        return entityId;
    }

    /// <summary>
    /// Binds a materialized replacement to the historical identity it is
    /// restoring. Only TimeRewindManager should use this for factory output.
    /// </summary>
    public long RegisterAtId(RewindEntity entity, long entityId)
    {
        if (entity == null)
        {
            throw new ArgumentNullException(nameof(entity));
        }

        if (entityId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(entityId));
        }

        if (idsByEntity.TryGetValue(entity, out var existingId))
        {
            if (existingId != entityId)
            {
                // A factory that accidentally returns an active object can run
                // RewindEntity.OnEnable before the manager gets here, giving
                // it a temporary runtime ID. Replace that transient binding
                // with the historical identity being materialized.
                idsByEntity.Remove(entity);
                entitiesById.Remove(existingId);
                entity.ClearBinding();
            }
            else
            {
                return existingId;
            }
        }

        if (entitiesById.TryGetValue(entityId, out var existingEntity) && existingEntity != entity)
        {
            throw new InvalidOperationException($"EntityId {entityId} is already materialized by {existingEntity.name}.");
        }

        entity.Bind(entityId);
        entitiesById[entityId] = entity;
        idsByEntity[entity] = entityId;
        IndexSceneBoundEntity(entity);
        AdvanceRuntimeIdPast(entityId);
        return entityId;
    }

    public bool Unregister(RewindEntity entity)
    {
        if (entity == null || !idsByEntity.TryGetValue(entity, out var entityId))
        {
            return false;
        }

        idsByEntity.Remove(entity);
        entitiesById.Remove(entityId);
        RemoveSceneBoundEntity(entity);
        return true;
    }

    public bool TryGetEntity(long entityId, out RewindEntity entity)
    {
        if (entitiesById.TryGetValue(entityId, out entity) && entity != null)
        {
            return true;
        }

        entitiesById.Remove(entityId);
        RemoveSceneBoundEntity(entity);
        entity = null;
        return false;
    }

    public bool TryGetGameObject(long entityId, out GameObject gameObject)
    {
        if (TryGetEntity(entityId, out var entity))
        {
            gameObject = entity.gameObject;
            return true;
        }

        gameObject = null;
        return false;
    }

    /// <summary>
    /// Locates a still-materialized scene entity by its explicit binding key.
    /// Historical GameObjectRef values are deliberately excluded: they are
    /// diagnostic-only managed references and must never select a rebuild
    /// source.
    /// </summary>
    public bool TryGetSceneBoundEntity(string sceneBindingKey, out RewindEntity entity)
    {
        if (!string.IsNullOrWhiteSpace(sceneBindingKey) &&
            sceneEntitiesByBindingKey.TryGetValue(sceneBindingKey, out entity) && entity != null)
        {
            return true;
        }

        entity = null;
        return false;
    }

    public bool TryGetComponent<T>(long entityId, out T component) where T : Component
    {
        if (TryGetEntity(entityId, out var entity) && entity.TryGetComponent(out component))
        {
            return true;
        }

        component = null;
        return false;
    }

    /// <summary>Copies the currently materialized entities without exposing the mutable index.</summary>
    public void CopyLiveEntities(List<RewindEntity> destination)
    {
        if (destination == null)
        {
            throw new ArgumentNullException(nameof(destination));
        }

        destination.Clear();
        foreach (var pair in entitiesById)
        {
            if (pair.Value != null)
            {
                destination.Add(pair.Value);
            }
        }
    }

    public void RegisterFactory(string factoryKey, IRewindEntityFactory factory)
    {
        if (string.IsNullOrWhiteSpace(factoryKey))
        {
            throw new ArgumentException("A factory key is required.", nameof(factoryKey));
        }

        factoriesByKey[factoryKey] = factory ?? throw new ArgumentNullException(nameof(factory));
    }

    public bool TryGetFactory(string factoryKey, out IRewindEntityFactory factory)
    {
        if (!string.IsNullOrWhiteSpace(factoryKey) && factoriesByKey.TryGetValue(factoryKey, out factory))
        {
            return true;
        }

        factory = null;
        return false;
    }

    public void Clear()
    {
        entitiesById.Clear();
        idsByEntity.Clear();
        sceneEntitiesByBindingKey.Clear();
        factoriesByKey.Clear();
        nextEntityId = 1;
    }

    private void IndexSceneBoundEntity(RewindEntity entity)
    {
        if (entity == null || !entity.IsSceneBound || string.IsNullOrWhiteSpace(entity.SceneBindingKey))
        {
            return;
        }

        if (sceneEntitiesByBindingKey.TryGetValue(entity.SceneBindingKey, out var existing) && existing != entity)
        {
            throw new InvalidOperationException($"Scene binding key '{entity.SceneBindingKey}' is already registered by {existing.name}.");
        }

        sceneEntitiesByBindingKey[entity.SceneBindingKey] = entity;
    }

    private void RemoveSceneBoundEntity(RewindEntity entity)
    {
        if (entity != null && entity.IsSceneBound && !string.IsNullOrWhiteSpace(entity.SceneBindingKey) &&
            sceneEntitiesByBindingKey.TryGetValue(entity.SceneBindingKey, out var indexed) && indexed == entity)
        {
            sceneEntitiesByBindingKey.Remove(entity.SceneBindingKey);
        }
    }

    private long AllocateRuntimeEntityId()
    {
        while (nextEntityId < SceneEntityIdTag && entitiesById.ContainsKey(nextEntityId))
        {
            nextEntityId++;
        }

        if (nextEntityId <= 0 || nextEntityId >= SceneEntityIdTag)
        {
            throw new InvalidOperationException("Runtime rewind EntityId space is exhausted.");
        }

        return nextEntityId++;
    }

    private void AdvanceRuntimeIdPast(long entityId)
    {
        if (entityId > 0 && entityId < SceneEntityIdTag)
        {
            nextEntityId = Math.Max(nextEntityId, entityId + 1);
        }
    }

    private static long GetStableSceneEntityId(string sceneBindingKey)
    {
        // FNV-1a is deterministic on every supported runtime. The binding key
        // is explicit authoring data, so a collision is surfaced by Register
        // rather than silently remapping a historical entity.
        const ulong offsetBasis = 14695981039346656037UL;
        const ulong prime = 1099511628211UL;
        var hash = offsetBasis;
        for (var index = 0; index < sceneBindingKey.Length; index++)
        {
            hash ^= sceneBindingKey[index];
            hash *= prime;
        }

        return SceneEntityIdTag | (long)(hash & (ulong)SceneEntityIdPayloadMask);
    }
}

/// <summary>Factory contract used when a target rewind frame needs a missing runtime entity.</summary>
public interface IRewindEntityFactory
{
    RewindEntity Create(in RebuildRecipe recipe);
    void Release(RewindEntity entity);
}

/// <summary>
/// Self-contained reconstruction data retained with a keyframe entity entry.
/// No Unity object reference in this structure is authoritative for rebuild.
/// </summary>
[Serializable]
public struct RebuildRecipe
{
    [SerializeField] private string factoryKey;
    [SerializeField] private string assetOrSceneBindingKey;
    [SerializeField] private long generatorEntityId;
    [SerializeField] private long parentEntityId;
    [SerializeField] private int spawnSequence;
    [SerializeField] private string initializationKey;

    public string FactoryKey => factoryKey;
    public string AssetOrSceneBindingKey => assetOrSceneBindingKey;
    public long GeneratorEntityId => generatorEntityId;
    public long ParentEntityId => parentEntityId;
    public int SpawnSequence => spawnSequence;
    public string InitializationKey => initializationKey;

    public RebuildRecipe(
        string factoryKey,
        string assetOrSceneBindingKey,
        long generatorEntityId = 0,
        long parentEntityId = 0,
        int spawnSequence = 0,
        string initializationKey = null)
    {
        this.factoryKey = factoryKey ?? string.Empty;
        this.assetOrSceneBindingKey = assetOrSceneBindingKey ?? string.Empty;
        this.generatorEntityId = generatorEntityId;
        this.parentEntityId = parentEntityId;
        this.spawnSequence = spawnSequence;
        this.initializationKey = initializationKey ?? string.Empty;
    }
}
