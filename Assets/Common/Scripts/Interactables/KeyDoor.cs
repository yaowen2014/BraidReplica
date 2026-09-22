using UnityEngine;

[RequireComponent(typeof(Collider2D))]
[RewindState("game.key-door/v1")]
public sealed partial class KeyDoor : MonoBehaviour, IRewindEntityFactory, IRewindPostRestore
{
    [SerializeField] private Collider2D blockingCollider;
    [SerializeField] private SpriteRenderer borderRenderer;
    [SerializeField] private SpriteRenderer panelRenderer;
    [SerializeField] private UsedKeyDrop usedKeyDropPrefab;
    [SerializeField] [Min(0.01f)] private float openDuration = 0.18f;
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip unlockClip;
    [SerializeField] private AudioClip usedKeyBreakClip;

    [RewindField] private bool isOpen;
    // A rewind can stop halfway through the visual opening motion, so this is state.
    [RewindField] private float panelLocalY;

    private RewindEntity rewindEntity;
    private float closedPanelLocalY;
    private float openPanelLocalY;
    private float panelMoveSpeed;
    private UsedKeyDrop usedKeyDropInstance;
    private TimeRewindManager registeredFactoryManager;
    // This is deliberately not rewind state: it originates from an immune key
    // and must survive restoring an earlier door snapshot or factory rebuild.
    private bool usedKeyDropIgnoresTimeRewind;

    public bool IsOpen => isOpen;
    private string UsedKeyDropFactoryKey => $"key-door-used-key:{(rewindEntity != null ? rewindEntity.EntityId : 0)}";

    private void Awake()
    {
        ResolveReferences();
        CachePanelMotionAnchors();
        EnsureCentralizedRewindEntity();
        SynchronizeDerivedState();
    }

    private void OnEnable()
    {
        ResolveReferences();
        CachePanelMotionAnchors();
        EnsureCentralizedRewindEntity();
        SynchronizeDerivedState();
    }

    private void Update()
    {
        EnsureCentralizedRewindEntity();
        SynchronizeDerivedState();
        var manager = TimeRewindManager.Instance;
        if (manager != null && !manager.ShouldAdvanceWorldSimulation(this))
        {
            return;
        }

        AdvancePanelTowardsTarget();
    }

    private void OnDestroy()
    {
        if (usedKeyDropInstance == null)
        {
            return;
        }

        if (Application.isPlaying)
        {
            Destroy(usedKeyDropInstance.gameObject);
        }
        else
        {
            DestroyImmediate(usedKeyDropInstance.gameObject);
        }
    }

    private void Reset()
    {
        ResolveReferences();
        CachePanelMotionAnchors();
        panelLocalY = closedPanelLocalY;
        SynchronizeDerivedState();
    }

    private void OnValidate()
    {
        ResolveReferences();
        CachePanelMotionAnchors();
        if (!Application.isPlaying)
        {
            panelLocalY = isOpen ? openPanelLocalY : closedPanelLocalY;
        }
        SynchronizeDerivedState();
    }

    private void OnCollisionEnter2D(Collision2D collision) => TryOpen(collision.gameObject, collision.rigidbody);
    private void OnCollisionStay2D(Collision2D collision) => TryOpen(collision.gameObject, collision.rigidbody);

    private void TryOpen(GameObject other, Rigidbody2D otherBody)
    {
        var manager = TimeRewindManager.Instance;
        if ((manager != null && !manager.ShouldAdvanceWorldSimulation(this)) || isOpen)
        {
            return;
        }

        var keyState = ResolvePlayerKeyState(other, otherBody);
        if (keyState == null || !keyState.TryConsumeKey(out var consumedIgnoreTimeRewind))
        {
            return;
        }

        isOpen = true;
        SynchronizeDerivedState();
        PlayDoorClip(unlockClip);
        SpawnUsedKeyDrop(keyState.transform.position, consumedIgnoreTimeRewind);
    }

    private static PlayerKeyState ResolvePlayerKeyState(GameObject other, Rigidbody2D otherBody)
    {
        if (other == null)
        {
            return null;
        }

        var keyState = other.GetComponent<PlayerKeyState>();
        if (keyState != null)
        {
            return keyState;
        }

        if (otherBody != null && otherBody.TryGetComponent(out keyState))
        {
            return keyState;
        }

        return other.GetComponentInParent<PlayerKeyState>();
    }

    private UsedKeyDrop CreateUsedKeyDrop(bool shouldIgnoreTimeRewind)
    {
        if (!Application.isPlaying || usedKeyDropPrefab == null || usedKeyDropInstance != null)
        {
            return usedKeyDropInstance;
        }

        usedKeyDropInstance = Instantiate(usedKeyDropPrefab);
        usedKeyDropInstance.name = $"{name}_UsedKey";
        if (shouldIgnoreTimeRewind)
        {
            // The instance has no historical frames yet. Remove its transient
            // OnEnable registration after making its immutable immunity explicit.
            IgnoreTimeRewindInheritanceUtility.ApplyIfNeeded(true, usedKeyDropInstance.gameObject);
            TimeRewindManager.Instance?.UnregisterEntity(usedKeyDropInstance.RewindEntity);
        }
        else
        {
            usedKeyDropInstance.ConfigureRuntimeRebuildRecipe(new RebuildRecipe(
                UsedKeyDropFactoryKey,
                usedKeyDropPrefab.name,
                rewindEntity != null ? rewindEntity.EntityId : 0,
                0,
                1));
        }

        return usedKeyDropInstance;
    }

    private void SpawnUsedKeyDrop(Vector3 worldPosition, bool shouldIgnoreTimeRewind)
    {
        usedKeyDropIgnoresTimeRewind = shouldIgnoreTimeRewind;
        var usedKeyDrop = CreateUsedKeyDrop(shouldIgnoreTimeRewind);
        if (usedKeyDrop == null || usedKeyDrop.IsDropped)
        {
            return;
        }

        if (shouldIgnoreTimeRewind)
        {
            IgnoreTimeRewindInheritanceUtility.ApplyIfNeeded(true, usedKeyDrop.gameObject);
            TimeRewindManager.Instance?.UnregisterEntity(usedKeyDrop.RewindEntity);
        }

        PlayDoorClip(usedKeyBreakClip);
        usedKeyDrop.DropAt(worldPosition);
    }

    private void ResolveReferences()
    {
        blockingCollider ??= GetComponent<Collider2D>();
        if (borderRenderer == null)
        {
            var border = transform.Find("Border");
            if (border != null)
            {
                borderRenderer = border.GetComponent<SpriteRenderer>();
            }
        }

        if (panelRenderer == null)
        {
            var panel = transform.Find("Panel");
            if (panel != null)
            {
                panelRenderer = panel.GetComponent<SpriteRenderer>();
            }
        }

        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>();
            if (audioSource == null && Application.isPlaying)
            {
                audioSource = gameObject.AddComponent<AudioSource>();
            }
        }

        if (audioSource != null)
        {
            audioSource.playOnAwake = false;
            audioSource.loop = false;
            SpatialSfxAudio.Apply(audioSource);
        }
    }

    private void CachePanelMotionAnchors()
    {
        if (panelRenderer == null)
        {
            closedPanelLocalY = openPanelLocalY = panelMoveSpeed = 0f;
            return;
        }

        closedPanelLocalY = panelRenderer.transform.localPosition.y;
        openPanelLocalY = closedPanelLocalY;
        if (borderRenderer != null)
        {
            var panelPosition = panelRenderer.transform.position;
            var targetWorldY = borderRenderer.bounds.center.y - borderRenderer.bounds.extents.y - panelRenderer.bounds.extents.y;
            openPanelLocalY = transform.InverseTransformPoint(new Vector3(panelPosition.x, targetWorldY, panelPosition.z)).y;
        }

        var travelDistance = Mathf.Abs(openPanelLocalY - closedPanelLocalY);
        panelMoveSpeed = travelDistance <= Mathf.Epsilon ? 0f : travelDistance / Mathf.Max(0.01f, openDuration);
        if (Mathf.Approximately(panelLocalY, 0f) && !isOpen)
        {
            panelLocalY = closedPanelLocalY;
        }
    }

    private void SynchronizeDerivedState()
    {
        if (blockingCollider != null)
        {
            blockingCollider.enabled = !isOpen;
        }

        SetPanelLocalY(panelLocalY);
    }

    public void SynchronizeRewindDerivedState()
    {
        SynchronizeDerivedState();
    }

    private void AdvancePanelTowardsTarget()
    {
        if (panelRenderer == null || panelMoveSpeed <= 0f)
        {
            return;
        }

        var targetLocalY = isOpen ? openPanelLocalY : closedPanelLocalY;
        panelLocalY = Mathf.MoveTowards(panelLocalY, targetLocalY, panelMoveSpeed * Time.deltaTime);
        SetPanelLocalY(panelLocalY);
    }

    private void SetPanelLocalY(float localY)
    {
        if (panelRenderer == null)
        {
            return;
        }

        var localPosition = panelRenderer.transform.localPosition;
        localPosition.y = localY;
        panelRenderer.transform.localPosition = localPosition;
    }

    private void EnsureCentralizedRewindEntity()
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
            if (registeredFactoryManager != manager && rewindEntity.EntityId > 0)
            {
                manager.RegisterEntityFactory(UsedKeyDropFactoryKey, this);
                registeredFactoryManager = manager;
            }
        }
    }

    public RewindEntity Create(in RebuildRecipe recipe)
    {
        // An immune key creates no historical UsedKey, so a stale historical
        // recipe must never materialize it as an ordinary rewindable object.
        if (usedKeyDropPrefab == null || usedKeyDropIgnoresTimeRewind)
        {
            return null;
        }

        usedKeyDropInstance = Instantiate(usedKeyDropPrefab, Vector3.zero, Quaternion.identity);
        usedKeyDropInstance.name = $"{name}_UsedKey";
        usedKeyDropInstance.ConfigureRuntimeRebuildRecipe(recipe);
        usedKeyDropInstance.gameObject.SetActive(false);
        return usedKeyDropInstance.RewindEntity;
    }

    public void Release(RewindEntity entity)
    {
        if (entity != null)
        {
            entity.gameObject.SetActive(false);
        }
    }

    private void PlayDoorClip(AudioClip clip)
    {
        if (audioSource != null && clip != null)
        {
            PcmSfx.Play(clip, transform.position, audioSource);
        }
    }
}
