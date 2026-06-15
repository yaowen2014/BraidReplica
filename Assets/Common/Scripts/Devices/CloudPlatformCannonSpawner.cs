using System.Collections.Generic;
using UnityEngine;

public sealed class CloudPlatformCannonSpawner : MonoBehaviour, IRewindable
{
    private struct Snapshot
    {
        public float SpawnTimer;
        public bool IsPreparingToFire;
        public int SpawnedPlatformCount;
    }

    [SerializeField] private CloudPlatform cloudPlatformPrefab;
    [SerializeField, Min(0.1f)] private float spawnInterval = 2f;
    [SerializeField, Min(0f)] private float windupDuration = 0.75f;
    [SerializeField] private Transform muzzleTransform;
    [SerializeField] private Vector2 defaultMoveDirection = Vector2.right;
    [SerializeField, Min(0f)] private float defaultMoveSpeed = 3f;
    [SerializeField, Min(0f)] private float defaultLifetime = 5f;
    [SerializeField] private CannonFuseController fuseController;

    private readonly List<CloudPlatform> spawnedPlatforms = new();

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
        CleanupSpawnedPlatforms();
        var manager = TimeRewindManager.Instance;
        if (manager != null && !manager.ShouldAdvanceWorldSimulation(this))
        {
            return;
        }

        if (cloudPlatformPrefab == null || muzzleTransform == null)
        {
            return;
        }

        AdvanceShotCycle(Time.deltaTime);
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
            IsPreparingToFire = isPreparingToFire,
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
        SyncFuseVisualState();
    }

    private void ApplySnapshot(in Snapshot snapshot)
    {
        spawnTimer = snapshot.SpawnTimer;
        isPreparingToFire = snapshot.IsPreparingToFire;
        SyncSpawnedPlatformPresence(snapshot.SpawnedPlatformCount);
        RefreshPreparingState();
        SyncFuseVisualState();
    }

    private void SpawnPlatform()
    {
        CleanupSpawnedPlatforms();
        DiscardHiddenFuturePlatforms();
        var instance = Instantiate(cloudPlatformPrefab, muzzleTransform.position, Quaternion.identity);
        instance.name = cloudPlatformPrefab.name;
        IgnoreTimeRewindInheritanceUtility.ApplyFromSpawner(this, instance.gameObject);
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
        windupDuration = Mathf.Clamp(windupDuration, 0f, spawnInterval);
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

        ResolveReferences();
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
            SpawnPlatform();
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

        if (cloudPlatformPrefab == null || muzzleTransform == null)
        {
            fuseController.HideFuseImmediate();
            return;
        }

        fuseController.SetFuseProgress(GetFuseCycleProgress());
    }
}
