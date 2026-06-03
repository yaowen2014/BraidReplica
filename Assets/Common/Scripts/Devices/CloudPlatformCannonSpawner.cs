using System.Collections.Generic;
using UnityEngine;

public sealed class CloudPlatformCannonSpawner : MonoBehaviour, IRewindable
{
    private struct Snapshot
    {
        public float SpawnTimer;
        public int SpawnedPlatformCount;
    }

    [SerializeField] private CloudPlatform cloudPlatformPrefab;
    [SerializeField, Min(0.1f)] private float spawnInterval = 2f;
    [SerializeField] private Transform muzzleTransform;
    [SerializeField] private Vector2 defaultMoveDirection = Vector2.right;
    [SerializeField, Min(0f)] private float defaultMoveSpeed = 3f;
    [SerializeField, Min(0f)] private float defaultLifetime = 5f;

    private readonly List<CloudPlatform> spawnedPlatforms = new();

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
        CleanupSpawnedPlatforms();
        var manager = TimeRewindManager.Instance;
        if (manager != null && manager.IsRewindingFor(this))
        {
            return;
        }

        if (cloudPlatformPrefab == null || muzzleTransform == null)
        {
            return;
        }

        spawnTimer += Time.deltaTime;
        while (spawnTimer >= spawnInterval)
        {
            spawnTimer -= spawnInterval;
            SpawnPlatform();
        }
    }

    public void CaptureSnapshot()
    {
        TryInitializeRewind();
        CleanupSpawnedPlatforms();
        if (buffer == null)
        {
            return;
        }

        buffer.Push(new Snapshot
        {
            SpawnTimer = spawnTimer,
            SpawnedPlatformCount = spawnedPlatforms.Count
        });
    }

    public void StepBackward()
    {
        CleanupSpawnedPlatforms();
        if (buffer == null || !buffer.TryStepBackward(out var snapshot))
        {
            return;
        }

        ApplySnapshot(snapshot);
    }

    public void StepForward()
    {
        CleanupSpawnedPlatforms();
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
        DiscardHiddenFuturePlatforms();
    }

    private void ApplySnapshot(in Snapshot snapshot)
    {
        spawnTimer = snapshot.SpawnTimer;
        SyncSpawnedPlatformPresence(snapshot.SpawnedPlatformCount);
    }

    private void SpawnPlatform()
    {
        CleanupSpawnedPlatforms();
        DiscardHiddenFuturePlatforms();
        var instance = Instantiate(cloudPlatformPrefab, muzzleTransform.position, Quaternion.identity);
        instance.name = cloudPlatformPrefab.name;
        instance.Initialize(GetSpawnDirection(), defaultMoveSpeed, defaultLifetime);
        spawnedPlatforms.Add(instance);
    }

    private Vector2 GetSpawnDirection()
    {
        if (Mathf.Abs(defaultMoveDirection.x) > 0.001f)
        {
            return defaultMoveDirection.x < 0f ? Vector2.left : Vector2.right;
        }

        return muzzleTransform != null && muzzleTransform.right.x < 0f ? Vector2.left : Vector2.right;
    }

    private void SyncSpawnedPlatformPresence(int targetCount)
    {
        CleanupSpawnedPlatforms();
        for (var i = 0; i < spawnedPlatforms.Count; i++)
        {
            var platform = spawnedPlatforms[i];
            if (platform != null)
            {
                platform.SetTimelinePresence(i < targetCount);
            }
        }
    }

    private void DiscardHiddenFuturePlatforms()
    {
        CleanupSpawnedPlatforms();
        for (var i = spawnedPlatforms.Count - 1; i >= 0; i--)
        {
            var platform = spawnedPlatforms[i];
            if (platform == null)
            {
                spawnedPlatforms.RemoveAt(i);
                continue;
            }

            if (platform.IsSpawnedInTimeline)
            {
                break;
            }

            spawnedPlatforms.RemoveAt(i);
            if (Application.isPlaying)
            {
                Destroy(platform.gameObject);
            }
            else
            {
                DestroyImmediate(platform.gameObject);
            }
        }
    }

    private void CleanupSpawnedPlatforms()
    {
        for (var i = spawnedPlatforms.Count - 1; i >= 0; i--)
        {
            if (spawnedPlatforms[i] == null)
            {
                spawnedPlatforms.RemoveAt(i);
            }
        }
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

    private void OnValidate()
    {
        spawnInterval = Mathf.Max(0.1f, spawnInterval);
        defaultMoveSpeed = Mathf.Max(0f, defaultMoveSpeed);
        defaultLifetime = Mathf.Max(0f, defaultLifetime);
        if (Mathf.Abs(defaultMoveDirection.x) <= 0.001f)
        {
            defaultMoveDirection = Vector2.right;
        }
        else
        {
            defaultMoveDirection = defaultMoveDirection.x < 0f ? Vector2.left : Vector2.right;
        }
    }
}
