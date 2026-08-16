using System.Collections.Generic;
using UnityEngine;

public sealed class ProjectileCannonSpawner : MonoBehaviour, IRewindable, IRewindRestorePriority
{
    private struct Snapshot
    {
        public float CycleElapsedTime;
        public bool HasFiredAtLeastOnce;
        public int SpawnedProjectileCount;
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

    private readonly List<CannonProjectile> spawnedProjectiles = new();
    private readonly List<CannonMuzzleSmokeEffect> activeSmokeEffects = new();

    private RewindBuffer<Snapshot> buffer;
    private bool hasFiredAtLeastOnce;
    private bool isPreparingToFire;
    private bool registeredWithManager;
    private float cycleElapsedTime;

    public int RestorePriority => -100;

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
        CleanupSpawnedProjectiles();
        if (buffer == null)
        {
            return;
        }

        buffer.Push(new Snapshot
        {
            CycleElapsedTime = cycleElapsedTime,
            HasFiredAtLeastOnce = hasFiredAtLeastOnce,
            SpawnedProjectileCount = GetSpawnedProjectileCount()
        });
    }

    public void StepBackward()
    {
        CleanupSpawnedProjectiles();
        if (buffer == null || !buffer.TryStepBackward(out var snapshot))
        {
            return;
        }

        ApplySnapshot(snapshot);
    }

    public void StepForward()
    {
        CleanupSpawnedProjectiles();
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
        SyncSpawnedProjectilePresence(snapshot.SpawnedProjectileCount);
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
        spawnedProjectiles.Add(instance);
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

    private int GetSpawnedProjectileCount()
    {
        var presentCount = 0;
        for (var i = 0; i < spawnedProjectiles.Count; i++)
        {
            var projectile = spawnedProjectiles[i];
            if (projectile != null && projectile.IsSpawnedInTimeline)
            {
                presentCount++;
            }
        }

        return presentCount;
    }

    private void SyncSpawnedProjectilePresence(int targetCount)
    {
        CleanupSpawnedProjectiles();
        for (var i = 0; i < spawnedProjectiles.Count; i++)
        {
            var projectile = spawnedProjectiles[i];
            if (projectile != null)
            {
                projectile.SetTimelinePresence(i < targetCount);
            }
        }
    }

    private void DiscardHiddenFutureProjectiles()
    {
        CleanupSpawnedProjectiles();
        for (var i = spawnedProjectiles.Count - 1; i >= 0; i--)
        {
            var projectile = spawnedProjectiles[i];
            if (projectile == null)
            {
                spawnedProjectiles.RemoveAt(i);
                continue;
            }

            if (projectile.IsSpawnedInTimeline)
            {
                break;
            }

            spawnedProjectiles.RemoveAt(i);
            if (Application.isPlaying)
            {
                Destroy(projectile.gameObject);
            }
            else
            {
                DestroyImmediate(projectile.gameObject);
            }
        }
    }

    private void CleanupSpawnedProjectiles()
    {
        for (var i = spawnedProjectiles.Count - 1; i >= 0; i--)
        {
            if (spawnedProjectiles[i] == null)
            {
                spawnedProjectiles.RemoveAt(i);
            }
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
