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

    private readonly System.Collections.Generic.List<EnemyPatrol> spawnedEnemies = new();
    private bool isPreparingToFire;
    private float spawnTimer;
    private int spawnedEnemyTotalCount;
    private RewindEntity rewindEntity;

    private string RuntimeFactoryKey => $"cannon-spawner-enemy:{(rewindEntity != null ? rewindEntity.EntityId : 0)}";

    public string ChannelId => "game.cannon-spawner/v1";
    public int Version => 1;

    public void WriteFullState(RewindStateWriter writer)
    {
        writer.WriteSingle(spawnTimer);
        writer.WriteBool(isPreparingToFire);
        writer.WriteInt32(spawnedEnemyTotalCount);
    }

    public void ApplyFullState(ref RewindStateReader reader)
    {
        spawnTimer = reader.ReadSingle();
        isPreparingToFire = reader.ReadBool();
        spawnedEnemyTotalCount = Mathf.Max(0, reader.ReadInt32());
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
        CleanupSpawnedEnemies();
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
        RefreshPreparingState();
        SyncFuseVisualState();
    }

    public void OnRewindTimeControlStarted() { }

    public void OnRewindTimeControlEnded()
    {
        DiscardHiddenFutureEnemies();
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

        CleanupSpawnedEnemies();
        DiscardHiddenFutureEnemies();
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
        spawnedEnemies.Add(instance);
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

    private void SyncSpawnedEnemyPresence(int targetCount)
    {
        CleanupSpawnedEnemies();
        for (var i = 0; i < spawnedEnemies.Count; i++)
        {
            var enemy = spawnedEnemies[i];
            if (enemy != null)
            {
                enemy.SetSpawnedInTimeline(i < targetCount);
            }
        }
    }

    private void DiscardHiddenFutureEnemies()
    {
        CleanupSpawnedEnemies();
        for (var i = spawnedEnemies.Count - 1; i >= 0; i--)
        {
            var enemy = spawnedEnemies[i];
            if (enemy == null)
            {
                spawnedEnemies.RemoveAt(i);
                continue;
            }

            if (enemy.IsSpawnedInTimeline)
            {
                break;
            }

            spawnedEnemies.RemoveAt(i);
            if (Application.isPlaying)
            {
                Destroy(enemy.gameObject);
            }
            else
            {
                DestroyImmediate(enemy.gameObject);
            }
        }
    }

    private void CleanupSpawnedEnemies()
    {
        for (var i = spawnedEnemies.Count - 1; i >= 0; i--)
        {
            if (spawnedEnemies[i] == null)
            {
                spawnedEnemies.RemoveAt(i);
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
                fireAudioSource.PlayOneShot(clip);
                return;
            }
        }
    }

    private int CountActiveSpawnedEnemies()
    {
        CleanupSpawnedEnemies();
        var activeEnemyCount = 0;
        for (var i = 0; i < spawnedEnemies.Count; i++)
        {
            var enemy = spawnedEnemies[i];
            if (enemy == null || enemy.IsDead || !enemy.IsPresentInTimeline)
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
