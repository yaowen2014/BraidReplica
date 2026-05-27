using UnityEngine;

public sealed class CannonSpawner : MonoBehaviour, IRewindable
{
    private struct Snapshot
    {
        public float SpawnTimer;
        public int SpawnedEnemyCount;
    }

    [SerializeField] private EnemyPatrol enemyPrefab;
    [SerializeField, Min(0.1f)] private float spawnInterval = 2f;
    [SerializeField] private float initialSpeed = 5f;
    [SerializeField] private Transform muzzleTransform;

    private readonly System.Collections.Generic.List<EnemyPatrol> spawnedEnemies = new();
    private RewindBuffer<Snapshot> buffer;
    private bool registeredWithManager;
    private float spawnTimer;

    private void Awake()
    {
        TryInitializeRewind();
    }

    private void OnEnable()
    {
        TryInitializeRewind();
    }

    private void OnDisable()
    {
        if (registeredWithManager && TimeRewindManager.Instance != null)
        {
            TimeRewindManager.Instance.Unregister(this);
        }

        registeredWithManager = false;
    }

    private void Update()
    {
        TryInitializeRewind();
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

        spawnTimer += Time.deltaTime;
        while (spawnTimer >= spawnInterval)
        {
            spawnTimer -= spawnInterval;
            SpawnEnemy();
        }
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
    }

    private void ApplySnapshot(in Snapshot snapshot)
    {
        spawnTimer = snapshot.SpawnTimer;
        SyncSpawnedEnemyPresence(snapshot.SpawnedEnemyCount);
    }

    private void OnValidate()
    {
        if (spawnInterval < 0.1f)
        {
            spawnInterval = 0.1f;
        }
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
}
