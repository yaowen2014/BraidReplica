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
            SpawnedEnemyCount = spawnedEnemies.Count
        });
    }

    public void StepBackward()
    {
        CleanupSpawnedEnemies();
        if (buffer == null || !buffer.TryPop(out var snapshot))
        {
            return;
        }

        spawnTimer = snapshot.SpawnTimer;
        TrimSpawnedEnemies(snapshot.SpawnedEnemyCount);
    }

    public void OnRewindStart()
    {
    }

    public void OnRewindEnd()
    {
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

    private void TrimSpawnedEnemies(int targetCount)
    {
        CleanupSpawnedEnemies();
        while (spawnedEnemies.Count > targetCount)
        {
            var lastIndex = spawnedEnemies.Count - 1;
            var enemy = spawnedEnemies[lastIndex];
            spawnedEnemies.RemoveAt(lastIndex);

            if (enemy != null)
            {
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
