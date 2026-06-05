using UnityEngine;

public sealed class CannonSpawner : MonoBehaviour, IRewindable
{
    private struct Snapshot
    {
        public float SpawnTimer;
        public bool IsPreparingToFire;
        public int SpawnedEnemyCount;
    }

    [SerializeField] private EnemyPatrol enemyPrefab;
    [SerializeField, Min(0.1f)] private float spawnInterval = 2f;
    [SerializeField, Min(0f)] private float windupDuration = 0.75f;
    [SerializeField] private float initialSpeed = 5f;
    [SerializeField] private Transform muzzleTransform;
    [SerializeField] private CannonFuseController fuseController;

    private readonly System.Collections.Generic.List<EnemyPatrol> spawnedEnemies = new();
    private RewindBuffer<Snapshot> buffer;
    private bool isPreparingToFire;
    private bool registeredWithManager;
    private float spawnTimer;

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

    private void Update()
    {
        TryInitializeRewind();
        ResolveReferences();
        CleanupSpawnedEnemies();
        var manager = TimeRewindManager.Instance;
        if (manager != null && manager.IsRewindingFor(this))
        {
            return;
        }

        if (enemyPrefab == null || muzzleTransform == null)
        {
            return;
        }

        AdvanceShotCycle(Time.deltaTime);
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
            SpawnedEnemyCount = GetPresentEnemyCount()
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
        SyncSpawnedEnemyPresence(snapshot.SpawnedEnemyCount);
        RefreshPreparingState();
        SyncFuseVisualState();
    }

    private void OnValidate()
    {
        spawnInterval = Mathf.Max(0.1f, spawnInterval);
        windupDuration = Mathf.Clamp(windupDuration, 0f, spawnInterval);
        ResolveReferences();
    }

    private void SpawnEnemy()
    {
        CleanupSpawnedEnemies();
        DiscardHiddenFutureEnemies();
        var instance = Instantiate(enemyPrefab, muzzleTransform.position, Quaternion.identity);
        instance.name = enemyPrefab.name;
        instance.SetFacingDirection(muzzleTransform.right);
        instance.Launch(muzzleTransform.right, initialSpeed);
        spawnedEnemies.Add(instance);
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

    private int GetPresentEnemyCount()
    {
        var presentCount = 0;
        for (var i = 0; i < spawnedEnemies.Count; i++)
        {
            var enemy = spawnedEnemies[i];
            if (enemy != null && enemy.IsPresentInTimeline)
            {
                presentCount++;
            }
        }

        return presentCount;
    }

    private void SyncSpawnedEnemyPresence(int targetCount)
    {
        CleanupSpawnedEnemies();
        for (var i = 0; i < spawnedEnemies.Count; i++)
        {
            var enemy = spawnedEnemies[i];
            if (enemy != null)
            {
                enemy.SetTimelinePresence(i < targetCount);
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

            if (enemy.IsPresentInTimeline)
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
        muzzleTransform = muzzleTransform != null ? muzzleTransform : transform.Find("Barrel/Muzzle");
        fuseController = fuseController != null ? fuseController : GetComponent<CannonFuseController>();
    }

    private void AdvanceShotCycle(float deltaTime)
    {
        spawnTimer += deltaTime;

        while (spawnTimer >= spawnInterval)
        {
            spawnTimer -= spawnInterval;
            SpawnEnemy();
        }

        RefreshPreparingState();
        SyncFuseVisualState();
    }

    private void RefreshPreparingState()
    {
        isPreparingToFire = windupDuration > 0f && spawnTimer >= GetPrepareStartTime() && spawnTimer < spawnInterval;
    }

    private float GetPrepareStartTime()
    {
        return Mathf.Max(0f, spawnInterval - windupDuration);
    }

    private float GetWindupProgress()
    {
        if (!isPreparingToFire || windupDuration <= Mathf.Epsilon)
        {
            return 0f;
        }

        return Mathf.Clamp01((spawnTimer - GetPrepareStartTime()) / windupDuration);
    }

    private void SyncFuseVisualState()
    {
        if (fuseController == null)
        {
            return;
        }

        if (isPreparingToFire)
        {
            fuseController.SetFuseProgress(GetWindupProgress());
        }
        else
        {
            fuseController.HideFuseImmediate();
        }
    }
}
