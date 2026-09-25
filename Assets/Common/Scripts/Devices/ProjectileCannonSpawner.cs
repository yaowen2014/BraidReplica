using System.Collections.Generic;
using UnityEngine;

public sealed class ProjectileCannonSpawner : MonoBehaviour, IRewindEntityStateChannel, IRewindEntityFactory, IRewindPostRestore, IRewindTimeControlListener
{
    private sealed class ProjectileLedgerEntry
    {
        public long LogicalEntityId;
        public long SpawnFrameId;
        public long SpawnSequence;
        public CannonProjectile Instance;
    }

    [SerializeField] private CannonProjectile projectilePrefab;
    [SerializeField, Min(0.1f)] private float spawnInterval = 2f;
    [SerializeField, Min(0f)] private float windupDuration = 0.75f;
    [SerializeField, Min(0f)] private float projectileSpeed = 8f;
    [SerializeField, Min(0f)] private float projectileMaxTravelDistance;
    [SerializeField] private CannonEjectionSettings ejectionSettings = new()
    {
        distance = 0.42f,
        duration = 0.14f,
        visualClearanceDistance = 0.12f
    };
    [SerializeField, Min(0f)] private float initialDelay;
    [SerializeField] private bool loopFire = true;
    [SerializeField] private Transform muzzleTransform;
    [SerializeField] private CannonFuseController fuseController;
    [SerializeField] private bool enableMuzzleSmoke = true;
    [SerializeField] private CannonMuzzleSmokeEffect muzzleSmokeEffectPrefab;
    [SerializeField] private Vector3 muzzleSmokeLocalOffset;
    [SerializeField] private AudioSource fireAudioSource;
    [SerializeField] private AudioClip[] fireClips;

    // The global timeline owns historical lifecycle records. This list only
    // tracks materialized instances belonging to the current runtime branch.
    private readonly List<ProjectileLedgerEntry> projectileLedger = new();
    private readonly List<CannonMuzzleSmokeEffect> activeSmokeEffects = new();

    private RewindEntity rewindEntity;
    private bool hasFiredAtLeastOnce;
    private bool isPreparingToFire;
    private float cycleElapsedTime;
    private long spawnedProjectileSequence;
    private long activeTimelineProjectileSequence;

    public string ChannelId => "game.projectile-cannon-spawner/v1";
    public int Version => 1;
    private string RuntimeFactoryKey => $"projectile-cannon:{GetInstanceID()}";

    /// <summary>
    /// Persistent AudioSource handed to spawned projectiles as the legacy (non-PCM) fallback for
    /// their hit sounds. Projectiles are destroyed on impact, so they must not own the source.
    /// </summary>
    public AudioSource SfxFallbackSource => fireAudioSource;

    public int LogicalProjectileCount => projectileLedger.Count;
    public int LiveProjectileInstanceCount
    {
        get
        {
            var count = 0;
            for (var i = 0; i < projectileLedger.Count; i++)
            {
                if (projectileLedger[i].Instance != null)
                {
                    count++;
                }
            }

            return count;
        }
    }

    private void Awake()
    {
        EnsureCentralizedRewindComponents();
        ResolveReferences();
        RefreshPreparingState();
        SyncFuseVisualState();
    }

    private void OnEnable()
    {
        EnsureCentralizedRewindComponents();
        ResolveReferences();
        RefreshPreparingState();
        SyncFuseVisualState();
    }

    private void OnDisable()
    {
        DestroyActiveSmokeEffects();

        if (fuseController != null)
        {
            fuseController.HideFuseImmediate();
        }

    }

    private void FixedUpdate()
    {
        EnsureCentralizedRewindComponents();
        ResolveReferences();
        CleanupSpawnedProjectiles();
        CleanupSpawnedSmokeEffects();

        var manager = TimeRewindManager.Instance;
        if (manager != null && !manager.ShouldAdvanceWorldSimulation(this))
        {
            // Smoke is a one-shot derived visual, not authoritative rewind
            // state. Clear it while time is controlled so an effect emitted
            // in a discarded future cannot remain visible.
            if (manager.IsRewinding)
            {
                DestroyActiveSmokeEffects();
            }

            return;
        }

        if (projectilePrefab == null || muzzleTransform == null)
        {
            return;
        }

        AdvanceShotCycle(Time.fixedDeltaTime);
    }

    public void WriteFullState(RewindStateWriter writer)
    {
        writer.WriteSingle(cycleElapsedTime);
        writer.WriteBool(hasFiredAtLeastOnce);
        writer.WriteInt64(spawnedProjectileSequence);
        writer.WriteInt64(activeTimelineProjectileSequence);
    }

    public void ApplyFullState(ref RewindStateReader reader)
    {
        cycleElapsedTime = reader.ReadSingle();
        hasFiredAtLeastOnce = reader.ReadBool();
        spawnedProjectileSequence = reader.ReadInt64();
        activeTimelineProjectileSequence = reader.ReadInt64();
    }

    public void SynchronizeRewindDerivedState()
    {
        RefreshPreparingState();
        SyncFuseVisualState();
    }

    public void OnRewindTimeControlStarted()
    {
        DestroyActiveSmokeEffects();
    }

    public void OnRewindTimeControlEnded()
    {
        DiscardHiddenFutureProjectiles();
        SynchronizeRewindDerivedState();
    }

    private void OnValidate()
    {
        spawnInterval = Mathf.Max(0.1f, spawnInterval);
        windupDuration = Mathf.Max(0f, windupDuration);
        projectileSpeed = Mathf.Max(0f, projectileSpeed);
        ejectionSettings.Validate();
        initialDelay = Mathf.Max(0f, initialDelay);
        ResolveReferences();
    }

    private void SpawnProjectile()
    {
        CleanupSpawnedProjectiles();
        DiscardHiddenFutureProjectiles();

        var direction = GetLaunchDirection();
        var rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg);
        var spawnPosition = CannonEjectionUtility.GetStartPosition(muzzleTransform.position, direction, ejectionSettings);
        var instance = Instantiate(projectilePrefab, spawnPosition, rotation);
        instance.name = projectilePrefab.name;
        IgnoreTimeRewindInheritanceUtility.ApplyFromSpawner(this, instance.gameObject);

        spawnedProjectileSequence++;
        activeTimelineProjectileSequence = spawnedProjectileSequence;
        var manager = TimeRewindManager.Instance;
        var projectileEntity = instance.GetComponent<RewindEntity>();
        if (projectileEntity != null)
        {
            projectileEntity.ConfigureRuntimeRebuildRecipe(new RebuildRecipe(
                RuntimeFactoryKey,
                projectilePrefab.name,
                rewindEntity != null ? rewindEntity.EntityId : 0,
                0,
                (int)spawnedProjectileSequence));
            manager?.RegisterEntity(projectileEntity);
        }

        instance.BeginCannonLaunch(
            transform,
            muzzleTransform,
            direction,
            projectileSpeed,
            ejectionSettings,
            projectileMaxTravelDistance);
        var logicalEntityId = projectileEntity != null ? projectileEntity.EntityId : 0L;
        var spawnFrameId = manager != null ? manager.NextTimelineFrameId : -1;
        projectileLedger.Add(new ProjectileLedgerEntry
        {
            LogicalEntityId = logicalEntityId,
            SpawnFrameId = spawnFrameId,
            SpawnSequence = spawnedProjectileSequence,
            Instance = instance
        });
        SpawnMuzzleSmoke();
        PlayFireSound();
    }

    private void AdvanceShotCycle(float deltaTime)
    {
        var remainingDelta = Mathf.Max(0f, deltaTime);
        var safetyCounter = 0;

        while (remainingDelta > 0f || (!hasFiredAtLeastOnce && GetCurrentCycleDuration() <= Mathf.Epsilon))
        {
            if (!CanContinueFiring())
            {
                break;
            }

            var currentCycleDuration = GetCurrentCycleDuration();
            if (currentCycleDuration <= Mathf.Epsilon)
            {
                SpawnProjectile();
                hasFiredAtLeastOnce = true;
                cycleElapsedTime = 0f;
                safetyCounter++;
                if (safetyCounter >= 32)
                {
                    break;
                }

                continue;
            }

            var remainingCycleTime = currentCycleDuration - cycleElapsedTime;
            if (remainingCycleTime > remainingDelta)
            {
                cycleElapsedTime += remainingDelta;
                remainingDelta = 0f;
                break;
            }

            cycleElapsedTime = currentCycleDuration;
            remainingDelta -= remainingCycleTime;

            SpawnProjectile();
            hasFiredAtLeastOnce = true;
            cycleElapsedTime = 0f;

            safetyCounter++;
            if (safetyCounter >= 32)
            {
                break;
            }
        }

        RefreshPreparingState();
        SyncFuseVisualState();
    }

    private void RefreshPreparingState()
    {
        if (!CanContinueFiring())
        {
            isPreparingToFire = false;
            return;
        }

        var currentCycleDuration = GetCurrentCycleDuration();
        if (windupDuration <= 0f || currentCycleDuration <= Mathf.Epsilon)
        {
            isPreparingToFire = false;
            return;
        }

        var prepareStartTime = Mathf.Max(0f, currentCycleDuration - Mathf.Min(windupDuration, currentCycleDuration));
        isPreparingToFire = cycleElapsedTime >= prepareStartTime && cycleElapsedTime < currentCycleDuration;
    }

    private float GetCurrentCycleDuration()
    {
        return hasFiredAtLeastOnce ? spawnInterval : initialDelay;
    }

    private bool CanContinueFiring()
    {
        return loopFire || !hasFiredAtLeastOnce;
    }

    private float GetFuseCycleProgress()
    {
        var currentCycleDuration = GetCurrentCycleDuration();
        if (currentCycleDuration <= Mathf.Epsilon)
        {
            return 0f;
        }

        return Mathf.Clamp01(cycleElapsedTime / currentCycleDuration);
    }

    private void DiscardHiddenFutureProjectiles()
    {
        CleanupSpawnedProjectiles();
        for (var i = projectileLedger.Count - 1; i >= 0; i--)
        {
            var entry = projectileLedger[i];
            var projectile = entry.Instance;
            if (projectile == null)
            {
                projectileLedger.RemoveAt(i);
                continue;
            }

            if (entry.SpawnSequence <= activeTimelineProjectileSequence)
            {
                continue;
            }

            projectileLedger.RemoveAt(i);
            DestroyProjectileInstance(projectile);
        }

        spawnedProjectileSequence = activeTimelineProjectileSequence;
    }

    private void CleanupSpawnedProjectiles()
    {
        for (var i = projectileLedger.Count - 1; i >= 0; i--)
        {
            var entry = projectileLedger[i];
            if (entry.Instance == null)
            {
                projectileLedger.RemoveAt(i);
            }
        }
    }

    private static void DestroyProjectileInstance(CannonProjectile projectile)
    {
        if (projectile == null)
        {
            return;
        }

        if (Application.isPlaying)
        {
            Destroy(projectile.gameObject);
        }
        else
        {
            DestroyImmediate(projectile.gameObject);
        }
    }

    private void SpawnMuzzleSmoke()
    {
        if (!enableMuzzleSmoke || muzzleSmokeEffectPrefab == null || muzzleTransform == null)
        {
            return;
        }

        var instance = Instantiate(muzzleSmokeEffectPrefab, muzzleTransform.position, Quaternion.identity);
        instance.name = muzzleSmokeEffectPrefab.name;
        IgnoreTimeRewindInheritanceUtility.ApplyFromSpawner(this, instance.gameObject);
        instance.PlayFrom(muzzleTransform, muzzleSmokeLocalOffset);
        activeSmokeEffects.Add(instance);
    }

    private void CleanupSpawnedSmokeEffects()
    {
        for (var i = activeSmokeEffects.Count - 1; i >= 0; i--)
        {
            if (activeSmokeEffects[i] == null)
            {
                activeSmokeEffects.RemoveAt(i);
            }
        }
    }

    private void DestroyActiveSmokeEffects()
    {
        CleanupSpawnedSmokeEffects();
        for (var i = activeSmokeEffects.Count - 1; i >= 0; i--)
        {
            var smokeEffect = activeSmokeEffects[i];
            if (smokeEffect == null)
            {
                activeSmokeEffects.RemoveAt(i);
                continue;
            }

            activeSmokeEffects.RemoveAt(i);
            if (Application.isPlaying)
            {
                Destroy(smokeEffect.gameObject);
            }
            else
            {
                DestroyImmediate(smokeEffect.gameObject);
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

    private Vector2 GetLaunchDirection()
    {
        return CannonFacingUtility.GetWorldRight(muzzleTransform);
    }

    public RewindEntity Create(in RebuildRecipe recipe)
    {
        if (projectilePrefab == null)
        {
            return null;
        }

        var instance = Instantiate(projectilePrefab, Vector3.zero, Quaternion.identity);
        instance.name = projectilePrefab.name;
        var entity = instance.GetComponent<RewindEntity>();
        if (entity == null)
        {
            entity = instance.gameObject.AddComponent<RewindEntity>();
        }

        if (instance.GetComponent<RewindTransformStateChannel>() == null)
        {
            instance.gameObject.AddComponent<RewindTransformStateChannel>();
        }

        if (instance.GetComponent<RewindRigidbody2DStateChannel>() == null)
        {
            instance.gameObject.AddComponent<RewindRigidbody2DStateChannel>();
        }

        entity.ConfigureRuntimeRebuildRecipe(recipe);
        projectileLedger.Add(new ProjectileLedgerEntry
        {
            LogicalEntityId = 0,
            SpawnFrameId = -1,
            SpawnSequence = recipe.SpawnSequence,
            Instance = instance
        });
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

    private void EnsureCentralizedRewindComponents()
    {
        rewindEntity = rewindEntity != null ? rewindEntity : GetComponent<RewindEntity>();
        if (rewindEntity == null)
        {
            rewindEntity = gameObject.AddComponent<RewindEntity>();
        }

        if (GetComponent<RewindTransformStateChannel>() == null)
        {
            gameObject.AddComponent<RewindTransformStateChannel>();
        }

        var manager = TimeRewindManager.Instance;
        if (manager != null)
        {
            manager.RegisterEntity(rewindEntity);
            manager.RegisterEntityFactory(RuntimeFactoryKey, this);
        }
    }

    private void SyncFuseVisualState()
    {
        if (fuseController == null)
        {
            return;
        }

        if (projectilePrefab == null || muzzleTransform == null || !CanContinueFiring())
        {
            fuseController.HideFuseImmediate();
            return;
        }

        fuseController.SetFuseProgress(GetFuseCycleProgress());
    }
}
