using UnityEngine;

public sealed class CannonSpawner : MonoBehaviour, IRewindable, IRewindRestorePriority
{
    private struct Snapshot
    {
        public float SpawnTimer;
        public bool IsPreparingToFire;
        public int SpawnedEnemyTotalCount;
    }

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
    private RewindBuffer<Snapshot> buffer;
    private bool isPreparingToFire;
    private bool registeredWithManager;
    private float spawnTimer;
    private int spawnedEnemyTotalCount;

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

    public void CaptureSnapshot()
    {
        TryInitializeRewind();
        CleanupSpawnedEnemies();
        if (buffer == null)
        {
            return;
        }

        buffer.Push(new Snapshot
        {
            SpawnTimer = spawnTimer,
            IsPreparingToFire = isPreparingToFire,
            SpawnedEnemyTotalCount = spawnedEnemyTotalCount
        });
    }

    public void StepBackward()
    {
        CleanupSpawnedEnemies();
        if (buffer == null || !buffer.TryStepBackward(out var snapshot))
        {
            return;
        }

        ApplySnapshot(snapshot);
    }

    public void StepForward()
    {
        CleanupSpawnedEnemies();
        if (buffer == null || !buffer.TryStepForward(out var snapshot))
        {
            return;
        }

        ApplySnapshot(snapshot);
    }

    public void OnRewindStart()
    {
    }

    public void OnRewindEnd()
    {
        DiscardHiddenFutureEnemies();
        SyncFuseVisualState();
    }

    private void ApplySnapshot(in Snapshot snapshot)
    {
        spawnTimer = snapshot.SpawnTimer;
        isPreparingToFire = snapshot.IsPreparingToFire;
        spawnedEnemyTotalCount = Mathf.Max(0, snapshot.SpawnedEnemyTotalCount);
        SyncSpawnedEnemyPresence(spawnedEnemyTotalCount);
        RefreshPreparingState();
        SyncFuseVisualState();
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
        instance.BeginCannonLaunch(muzzleTransform, launchDirection, initialSpeed, ejectionSettings);
        spawnedEnemies.Add(instance);
        spawnedEnemyTotalCount++;
        PlayFireSound();
    }

    private void EnsureBuffer()
    {
        if (buffer != null)
        {
            return;
        }

        var manager = TimeRewindManager.Instance;
        if (manager != null)
        {
            buffer = new RewindBuffer<Snapshot>(manager.BufferCapacity);
        }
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

        EnsureBuffer();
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
