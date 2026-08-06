using System.Collections.Generic;
using UnityEngine;

public sealed class CloudPlatformCannonSpawner : MonoBehaviour, IRewindable, IRewindRestorePriority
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
    [SerializeField, Min(0f)] private float defaultMoveSpeed = 3f;
    [SerializeField] private CannonFuseController fuseController;
    [SerializeField] private AudioSource fireAudioSource;
    [SerializeField] private AudioClip[] fireClips;

    private readonly List<CloudPlatform> spawnedPlatforms = new();

    private RewindBuffer<Snapshot> buffer;
    private bool isPreparingToFire;
    private bool registeredWithManager;
    private float spawnTimer;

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

        AdvanceShotCycle(Time.fixedDeltaTime);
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
        instance.Initialize(GetSpawnDirection(), defaultMoveSpeed);
        spawnedPlatforms.Add(instance);
        PlayFireSound();
    }

    private Vector2 GetSpawnDirection()
    {
        return CannonFacingUtility.GetWorldRight(muzzleTransform);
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
        ResolveReferences();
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
