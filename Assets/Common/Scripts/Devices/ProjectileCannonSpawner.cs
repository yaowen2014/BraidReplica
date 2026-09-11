using System.Collections.Generic;
using UnityEngine;

public sealed class ProjectileCannonSpawner : MonoBehaviour, IRewindable, IRewindRestorePriority
{
    private struct Snapshot
    {
        public float CycleElapsedTime;
        public bool HasFiredAtLeastOnce;
        public long SpawnedProjectileSequence;
    }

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

    // Entries are intentionally kept after their instance has been reclaimed so
    // retained snapshots can still address creation order by sequence number.
    private readonly List<ProjectileLedgerEntry> projectileLedger = new();
    private readonly List<CannonMuzzleSmokeEffect> activeSmokeEffects = new();

    private RewindBuffer<Snapshot> buffer;
    private bool hasFiredAtLeastOnce;
    private bool isPreparingToFire;
    private bool registeredWithManager;
    private float cycleElapsedTime;
    private long spawnedProjectileSequence;
    private long activeTimelineProjectileSequence;

    public int RestorePriority => -100;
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
        TryInitializeRewind();
        ResolveReferences();
        RefreshPreparingState();
        SyncFuseVisualState();
    }

    private void OnEnable()
    {
        TryInitializeRewind();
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

        if (registeredWithManager && TimeRewindManager.Instance != null)
        {
            TimeRewindManager.Instance.Unregister(this);
        }

        registeredWithManager = false;
    }

    private void FixedUpdate()
    {
        TryInitializeRewind();
        ResolveReferences();
        CleanupSpawnedProjectiles();
        CleanupSpawnedSmokeEffects();

        var manager = TimeRewindManager.Instance;
        if (manager != null && !manager.ShouldAdvanceWorldSimulation(this))
        {
            return;
        }

        if (projectilePrefab == null || muzzleTransform == null)
        {
            return;
        }

        AdvanceShotCycle(Time.fixedDeltaTime);
    }

    public void CaptureSnapshot()
    {
        TryInitializeRewind();
        // TimeRewindManager is currently iterating its participant list. Do not
        // unregister/destroy a projectile from this capture callback.
        CleanupSpawnedProjectiles(allowReclaim: false);
        if (buffer == null)
        {
            return;
        }

        buffer.Push(new Snapshot
        {
            CycleElapsedTime = cycleElapsedTime,
            HasFiredAtLeastOnce = hasFiredAtLeastOnce,
            SpawnedProjectileSequence = activeTimelineProjectileSequence
        });
    }

    public void StepBackward()
    {
        CleanupSpawnedProjectiles(allowReclaim: false);
        if (buffer == null || !buffer.TryStepBackward(out var snapshot))
        {
            return;
        }

        ApplySnapshot(snapshot);
    }

    public void StepForward()
    {
        CleanupSpawnedProjectiles(allowReclaim: false);
        if (buffer == null || !buffer.TryStepForward(out var snapshot))
        {
            return;
        }

        ApplySnapshot(snapshot);
    }

    public void OnRewindStart()
    {
        DestroyActiveSmokeEffects();
    }

    public void OnRewindEnd()
    {
        DiscardHiddenFutureProjectiles();
        SyncFuseVisualState();
    }

    private void ApplySnapshot(in Snapshot snapshot)
    {
        cycleElapsedTime = snapshot.CycleElapsedTime;
        hasFiredAtLeastOnce = snapshot.HasFiredAtLeastOnce;
        activeTimelineProjectileSequence = snapshot.SpawnedProjectileSequence;
        SyncSpawnedProjectilePresence(activeTimelineProjectileSequence);
        RefreshPreparingState();
        SyncFuseVisualState();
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
        instance.BeginCannonLaunch(transform, muzzleTransform, direction, projectileSpeed, ejectionSettings);
        var manager = TimeRewindManager.Instance;
        var logicalEntityId = 0L;
        if (manager != null)
        {
            manager.HistoryStore.TryGetObjectId(instance, out logicalEntityId);
        }

        var spawnFrameId = manager != null ? manager.NextTimelineFrameId : -1;
        if (manager != null)
        {
            manager.HistoryStore.RecordLifecycle(instance, spawnFrameId, RewindHistoryStore.LifecycleKind.Spawned);
        }

        spawnedProjectileSequence++;
        activeTimelineProjectileSequence = spawnedProjectileSequence;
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

    private void SyncSpawnedProjectilePresence(long targetSequence)
    {
        CleanupSpawnedProjectiles();
        for (var i = 0; i < projectileLedger.Count; i++)
        {
            var projectile = projectileLedger[i].Instance;
            if (projectile != null)
            {
                projectile.SetTimelinePresence(projectileLedger[i].SpawnSequence <= targetSequence);
            }
        }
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

    private void CleanupSpawnedProjectiles(bool allowReclaim = true)
    {
        var manager = TimeRewindManager.Instance;
        var canReclaim = allowReclaim && manager != null && manager.IsNormalTimeFlowActive &&
            manager.OldestTimelineFrameId >= 0;
        for (var i = projectileLedger.Count - 1; i >= 0; i--)
        {
            var entry = projectileLedger[i];
            var projectile = entry.Instance;
            if (projectile == null)
            {
                projectileLedger.RemoveAt(i);
                continue;
            }

            // A reclaimed projectile must be inactive throughout every retained
            // frame. Live, unbounded projectiles are deliberately never culled.
            if (canReclaim && !projectile.IsActiveInTimeline && projectile.LifecycleEndedFrameId >= 0 &&
                projectile.LifecycleEndedFrameId < manager.OldestTimelineFrameId)
            {
                manager.HistoryStore.RecordLifecycle(
                    projectile,
                    manager.NextTimelineFrameId,
                    RewindHistoryStore.LifecycleKind.Reclaimed);
                entry.Instance = null;
                DestroyProjectileInstance(projectile);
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
            projectile.gameObject.SetActive(false);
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
                fireAudioSource.PlayOneShot(clip);
                return;
            }
        }
    }

    private Vector2 GetLaunchDirection()
    {
        return CannonFacingUtility.GetWorldRight(muzzleTransform);
    }

    private void TryInitializeRewind()
    {
        var manager = TimeRewindManager.Instance;
        if (manager == null)
        {
            return;
        }

        if (!registeredWithManager)
        {
            manager.Register(this);
            registeredWithManager = true;
        }

        if (buffer == null)
        {
            buffer = new RewindBuffer<Snapshot>(manager.BufferCapacity);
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
