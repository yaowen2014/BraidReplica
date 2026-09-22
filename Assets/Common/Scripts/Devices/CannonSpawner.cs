using UnityEngine;

public sealed class CannonSpawner : MonoBehaviour, IRewindEntityFactory, IRewindEntityStateChannel, IRewindPostRestore, IRewindTimeControlListener
{
    [SerializeField] private EnemyPatrol enemyPrefab;
    [SerializeField, Min(0.1f)] private float spawnInterval = 2f;
    [SerializeField, Min(0f)] private float windupDuration = 0.75f;
    [SerializeField] private float initialSpeed = 5f;
    [SerializeField] private CannonEjectionSettings ejectionSettings = new()
    {
        distance = 0.46f,
        duration = 0.18f,
        visualClearanceDistance = 0.14f
    };
    [SerializeField, Min(0)] private int maxSpawnedEnemyCount;
    [SerializeField] private Transform muzzleTransform;
    [SerializeField] private CannonFuseController fuseController;
    [SerializeField] private AudioSource fireAudioSource;
    [SerializeField] private AudioClip[] fireClips;

    // Authoritative, rewindable ownership state. Unity object references are
    // resolved through the entity registry only when gameplay needs them.
    private readonly System.Collections.Generic.List<long> spawnedEnemyEntityIds = new();
    private readonly System.Collections.Generic.List<RewindEntity> ownedEntityScratch = new();
    private bool isPreparingToFire;
    private float spawnTimer;
    private int spawnedEnemyTotalCount;
    private RewindEntity rewindEntity;

    private string RuntimeFactoryKey => $"cannon-spawner-enemy:{(rewindEntity != null ? rewindEntity.EntityId : 0)}";

    public string ChannelId => "game.cannon-spawner/v1";
    public int Version => 2;

    public void WriteFullState(RewindStateWriter writer)
    {
        writer.WriteSingle(spawnTimer);
        writer.WriteBool(isPreparingToFire);
        writer.WriteInt32(spawnedEnemyTotalCount);
        writer.WriteInt32(spawnedEnemyEntityIds.Count);
        for (var i = 0; i < spawnedEnemyEntityIds.Count; i++)
        {
            writer.WriteInt64(spawnedEnemyEntityIds[i]);
        }
    }

    public void ApplyFullState(ref RewindStateReader reader)
    {
        spawnTimer = reader.ReadSingle();
        isPreparingToFire = reader.ReadBool();
        spawnedEnemyTotalCount = Mathf.Max(0, reader.ReadInt32());
        spawnedEnemyEntityIds.Clear();
        var spawnedEnemyCount = Mathf.Max(0, reader.ReadInt32());
        for (var i = 0; i < spawnedEnemyCount; i++)
        {
            var entityId = reader.ReadInt64();
            if (entityId > 0 && !spawnedEnemyEntityIds.Contains(entityId))
            {
                spawnedEnemyEntityIds.Add(entityId);
            }
        }
        SynchronizeRewindDerivedState();
    }

    private void Awake()
    {
        EnsureRewindEntity();
        ResolveReferences();
        SynchronizeRewindDerivedState();
    }

    private void OnEnable()
    {
        EnsureRewindEntity();
        ResolveReferences();
        SynchronizeRewindDerivedState();
    }

    private void OnDisable()
    {
        if (fuseController != null)
        {
            fuseController.HideFuseImmediate();
        }

    }

    private void FixedUpdate()
    {
        ResolveReferences();
        PruneDestroyedOrDeadEnemyIds();
        var manager = TimeRewindManager.Instance;
        if (manager != null && !manager.ShouldAdvanceWorldSimulation(this))
        {
            return;
        }

        if (enemyPrefab == null || muzzleTransform == null)
        {
            return;
        }

        AdvanceShotCycle(Time.fixedDeltaTime);
    }

    public void SynchronizeRewindDerivedState()
    {
        PruneDestroyedOrDeadEnemyIds();
        RefreshPreparingState();
        SyncFuseVisualState();
    }

    public void OnRewindTimeControlStarted() { }

    public void OnRewindTimeControlEnded()
    {
        DestroyDiscardedFutureEnemies();
        SynchronizeRewindDerivedState();
    }

    private void OnValidate()
    {
        spawnInterval = Mathf.Max(0.1f, spawnInterval);
        windupDuration = Mathf.Clamp(windupDuration, 0f, spawnInterval);
        initialSpeed = Mathf.Max(0f, initialSpeed);
        ejectionSettings.Validate();
        maxSpawnedEnemyCount = Mathf.Max(0, maxSpawnedEnemyCount);
        ResolveReferences();
    }

    private void SpawnEnemy()
    {
        if (!CanSpawnMoreEnemies())
        {
            return;
        }

        PruneDestroyedOrDeadEnemyIds();
        var launchDirection = CannonFacingUtility.GetWorldRight(muzzleTransform);
        var spawnPosition = CannonEjectionUtility.GetStartPosition(muzzleTransform.position, launchDirection, ejectionSettings);
        var instance = Instantiate(enemyPrefab, spawnPosition, Quaternion.identity);
        instance.name = enemyPrefab.name;
        IgnoreTimeRewindInheritanceUtility.ApplyFromSpawner(this, instance.gameObject);
        var entity = instance.GetComponent<RewindEntity>();
        if (entity == null)
        {
            entity = instance.gameObject.AddComponent<RewindEntity>();
        }

        entity.ConfigureRuntimeRebuildRecipe(new RebuildRecipe(
            RuntimeFactoryKey,
            enemyPrefab.name,
            rewindEntity != null ? rewindEntity.EntityId : 0,
            0,
            spawnedEnemyTotalCount + 1));
        TimeRewindManager.Instance?.RegisterEntity(entity);
        instance.BeginCannonLaunch(muzzleTransform, launchDirection, initialSpeed, ejectionSettings);
        if (entity.EntityId > 0 && !spawnedEnemyEntityIds.Contains(entity.EntityId))
        {
            spawnedEnemyEntityIds.Add(entity.EntityId);
        }
        spawnedEnemyTotalCount++;
        PlayFireSound();
    }

    public RewindEntity Create(in RebuildRecipe recipe)
    {
        if (enemyPrefab == null)
        {
            return null;
        }

        var instance = Instantiate(enemyPrefab, Vector3.zero, Quaternion.identity);
        var entity = instance.GetComponent<RewindEntity>();
        if (entity == null)
        {
            entity = instance.gameObject.AddComponent<RewindEntity>();
        }

        RewindFrameworkChannelBootstrap.EnsureRigidbody2DChannel(instance.gameObject);
        entity.ConfigureRuntimeRebuildRecipe(recipe);
        instance.gameObject.SetActive(false);
        return entity;
    }

    public void Release(RewindEntity entity)
    {
        if (entity != null)
        {
            entity.gameObject.SetActive(false);
        }
    }

    private void EnsureRewindEntity()
    {
        rewindEntity ??= GetComponent<RewindEntity>();
        if (rewindEntity == null)
        {
            rewindEntity = gameObject.AddComponent<RewindEntity>();
        }

        var manager = TimeRewindManager.Instance;
        if (manager != null)
        {
            manager.RegisterEntity(rewindEntity);
            manager.RegisterEntityFactory(RuntimeFactoryKey, this);
        }
    }

    private void DestroyDiscardedFutureEnemies()
    {
        var manager = TimeRewindManager.Instance;
        if (manager == null)
        {
            return;
        }

        manager.EntityRegistry.CopyLiveEntities(ownedEntityScratch);
        for (var i = 0; i < ownedEntityScratch.Count; i++)
        {
            var entity = ownedEntityScratch[i];
            if (entity == null ||
                entity.RebuildRecipe.FactoryKey != RuntimeFactoryKey ||
                entity.gameObject.activeSelf ||
                spawnedEnemyEntityIds.Contains(entity.EntityId))
            {
                continue;
            }

            if (Application.isPlaying)
            {
                Destroy(entity.gameObject);
            }
            else
            {
                DestroyImmediate(entity.gameObject);
            }
        }

        ownedEntityScratch.Clear();
    }

    private void PruneDestroyedOrDeadEnemyIds()
    {
        var manager = TimeRewindManager.Instance;
        if (manager == null)
        {
            return;
        }

        for (var i = spawnedEnemyEntityIds.Count - 1; i >= 0; i--)
        {
            var entityId = spawnedEnemyEntityIds[i];
            if (!manager.EntityRegistry.TryGetComponent<EnemyPatrol>(entityId, out var enemy) ||
                enemy == null ||
                enemy.IsDead)
            {
                spawnedEnemyEntityIds.RemoveAt(i);
            }
        }
    }

    private void ResolveReferences()
    {
        muzzleTransform = muzzleTransform != null ? muzzleTransform : CannonFacingUtility.FindMuzzleTransform(transform);
        fuseController = fuseController != null ? fuseController : GetComponent<CannonFuseController>();
        fireAudioSource = fireAudioSource != null ? fireAudioSource : GetComponent<AudioSource>();
        SpatialSfxAudio.Apply(fireAudioSource);
    }

    private void PlayFireSound()
    {
        if (fireAudioSource == null || fireClips == null || fireClips.Length == 0)
        {
            return;
        }

        var validClipCount = 0;
        for (var i = 0; i < fireClips.Length; i++)
        {
            if (fireClips[i] != null)
            {
                validClipCount++;
            }
        }

        if (validClipCount == 0)
        {
            return;
        }

        var selectedClipIndex = Random.Range(0, validClipCount);
        for (var i = 0; i < fireClips.Length; i++)
        {
            var clip = fireClips[i];
            if (clip == null)
            {
                continue;
            }

            if (selectedClipIndex-- == 0)
            {
                PcmSfx.Play(clip, transform.position, fireAudioSource);
                return;
            }
        }
    }

    private int CountActiveSpawnedEnemies()
    {
        PruneDestroyedOrDeadEnemyIds();
        var manager = TimeRewindManager.Instance;
        if (manager == null)
        {
            return 0;
        }

        var activeEnemyCount = 0;
        for (var i = 0; i < spawnedEnemyEntityIds.Count; i++)
        {
            if (!manager.EntityRegistry.TryGetComponent<EnemyPatrol>(spawnedEnemyEntityIds[i], out var enemy) ||
                enemy == null ||
                !enemy.gameObject.activeSelf ||
                enemy.IsDead ||
                !enemy.IsPresentInTimeline)
            {
                continue;
            }

            activeEnemyCount++;
        }

        return activeEnemyCount;
    }

    private void AdvanceShotCycle(float deltaTime)
    {
        if (HasReachedSpawnLimit())
        {
            isPreparingToFire = false;
            SyncFuseVisualState();
            return;
        }

        spawnTimer += deltaTime;

        while (spawnTimer >= spawnInterval)
        {
            spawnTimer -= spawnInterval;
            SpawnEnemy();
            if (HasReachedSpawnLimit())
            {
                break;
            }
        }

        RefreshPreparingState();
        SyncFuseVisualState();
    }

    private void RefreshPreparingState()
    {
        if (HasReachedSpawnLimit())
        {
            isPreparingToFire = false;
            return;
        }

        isPreparingToFire = windupDuration > 0f && spawnTimer >= GetPrepareStartTime() && spawnTimer < spawnInterval;
    }

    private float GetPrepareStartTime()
    {
        return Mathf.Max(0f, spawnInterval - windupDuration);
    }

    private float GetFuseCycleProgress()
    {
        if (spawnInterval <= Mathf.Epsilon)
        {
            return 0f;
        }

        return Mathf.Clamp01(spawnTimer / spawnInterval);
    }

    private void SyncFuseVisualState()
    {
        if (fuseController == null)
        {
            return;
        }

        if (enemyPrefab == null || muzzleTransform == null)
        {
            fuseController.HideFuseImmediate();
            return;
        }

        if (HasReachedSpawnLimit())
        {
            fuseController.SetFuseProgress(1f);
            return;
        }

        fuseController.SetFuseProgress(GetFuseCycleProgress());
    }

    private bool CanSpawnMoreEnemies()
    {
        return !HasReachedSpawnLimit();
    }

    private bool HasReachedSpawnLimit()
    {
        return maxSpawnedEnemyCount > 0 && CountActiveSpawnedEnemies() >= maxSpawnedEnemyCount;
    }
}
