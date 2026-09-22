using System.Collections.Generic;
using UnityEngine;

public sealed class CloudPlatformCannonSpawner : MonoBehaviour, IRewindEntityStateChannel, IRewindEntityFactory, IRewindPostRestore, IRewindTimeControlListener
{
    [SerializeField] private CloudPlatform cloudPlatformPrefab;
    [SerializeField, Min(0.1f)] private float spawnInterval = 2f;
    [SerializeField, Min(0f)] private float windupDuration = 0.75f;
    [SerializeField] private Transform muzzleTransform;
    [SerializeField, Min(0f)] private float defaultMoveSpeed = 3f;
    [SerializeField] private CannonFuseController fuseController;
    [SerializeField] private AudioSource fireAudioSource;
    [SerializeField] private AudioClip[] fireClips;

    private readonly List<CloudPlatform> spawnedPlatforms = new();

    private bool isPreparingToFire;
    private float spawnTimer;
    private RewindEntity rewindEntity;

    private string RuntimeFactoryKey => $"cloud-platform-cannon:{(rewindEntity != null ? rewindEntity.EntityId : 0)}";
    public string ChannelId => "game.cloud-platform-cannon-spawner/v1";
    public int Version => 2;

    public void WriteFullState(RewindStateWriter writer)
    {
        writer.WriteSingle(spawnTimer);
        writer.WriteBool(isPreparingToFire);
    }

    public void ApplyFullState(ref RewindStateReader reader)
    {
        spawnTimer = reader.ReadSingle();
        isPreparingToFire = reader.ReadBool();
    }

    public void SynchronizeRewindDerivedState()
    {
        CleanupSpawnedPlatforms();
        RefreshPreparingState();
        SyncFuseVisualState();
    }

    public void OnRewindTimeControlStarted() { }

    public void OnRewindTimeControlEnded() => SynchronizeRewindDerivedState();

    private void Awake()
    {
        EnsureRewindEntity();
        ResolveReferences();
        RefreshPreparingState();
        SyncFuseVisualState();
    }

    private void OnEnable()
    {
        EnsureRewindEntity();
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

    }

    private void FixedUpdate()
    {
        EnsureRewindEntity();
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

    private void SpawnPlatform()
    {
        CleanupSpawnedPlatforms();
        var instance = Instantiate(cloudPlatformPrefab, muzzleTransform.position, Quaternion.identity);
        instance.name = cloudPlatformPrefab.name;
        IgnoreTimeRewindInheritanceUtility.ApplyFromSpawner(this, instance.gameObject);
        var entity = RewindFrameworkChannelBootstrap.EnsureRigidbody2DChannel(instance.gameObject);

        entity.ConfigureRuntimeRebuildRecipe(new RebuildRecipe(
            RuntimeFactoryKey,
            cloudPlatformPrefab.name,
            rewindEntity != null ? rewindEntity.EntityId : 0,
            0,
            spawnedPlatforms.Count + 1));
        instance.Initialize(GetSpawnDirection(), defaultMoveSpeed);
        spawnedPlatforms.Add(instance);
        PlayFireSound();
    }

    private Vector2 GetSpawnDirection()
    {
        return CannonFacingUtility.GetWorldRight(muzzleTransform);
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

    public RewindEntity Create(in RebuildRecipe recipe)
    {
        if (cloudPlatformPrefab == null)
        {
            return null;
        }

        var instance = Instantiate(cloudPlatformPrefab, Vector3.zero, Quaternion.identity);
        var entity = RewindFrameworkChannelBootstrap.EnsureRigidbody2DChannel(instance.gameObject);
        entity.ConfigureRuntimeRebuildRecipe(recipe);
        var platform = instance.GetComponent<CloudPlatform>();
        if (platform != null)
        {
            spawnedPlatforms.Add(platform);
        }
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

    private void EnsureRewindEntity()
    {
        rewindEntity ??= GetComponent<RewindEntity>();
        if (rewindEntity == null)
        {
            rewindEntity = gameObject.AddComponent<RewindEntity>();
        }

        var manager = TimeRewindManager.Instance;
        if (manager != null)
        {
            manager.RegisterEntity(rewindEntity);
            manager.RegisterEntityFactory(RuntimeFactoryKey, this);
        }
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
                PcmSfx.Play(clip, transform.position, fireAudioSource);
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
