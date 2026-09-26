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
        if (usedKeyDrop == null)
        {
            return;
        }

        var action = ResolveUsedKeyDropAction(
            usedKeyDrop != null,
            usedKeyDrop != null && usedKeyDrop.gameObject.activeSelf,
            usedKeyDrop != null && usedKeyDrop.IsDropped);
        if (action == UsedKeyDropAction.Skip)
        {
            // 当前分支已经投放过了，不重复投放。
            return;
        }

        if (action == UsedKeyDropAction.ReactivateThenDrop)
        {
            // 缓存里这颗属于被回溯掉的旧分支（被 KeyDoor.Release 停用）：复位投放状态并重新激活后，
            // 再按当前位置投放一次；不能直接跳过，否则回溯后的再次开门不会出现用过的钥匙（#250）。
            usedKeyDrop.HideImmediate();
            usedKeyDrop.gameObject.SetActive(true);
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
            // 被回溯掉的未来分支不再属于当前时间线：清掉缓存引用，下一次开门会生成属于当前分支的
            // 新实例，而不是复用这颗已经停用的旧钥匙；若之后沿原未来分支继续前进，factory 会重建
            // 并把 usedKeyDropInstance 指回重建实例（#250）。
            if (ShouldReleaseCachedUsedKey(
                    usedKeyDropInstance != null,
                    usedKeyDropInstance != null && usedKeyDropInstance.RewindEntity == entity))
            {
                usedKeyDropInstance = null;
            }

            entity.gameObject.SetActive(false);
        }
    }

    /// <summary>#250：复用缓存 UsedKey 时要采取的动作。</summary>
    public enum UsedKeyDropAction
    {
        /// <summary>当前分支已经投放过了，跳过。</summary>
        Skip = 0,

        /// <summary>缓存实例属于被回溯掉的旧分支（仍被停用），复位后重新激活再投放。</summary>
        ReactivateThenDrop = 1,

        /// <summary>没有可用实例，按当前位置投放。</summary>
        Drop = 2
    }

    /// <summary>
    /// #250：决定"复用缓存实例时该怎么处理"。抽成纯函数便于单测覆盖（真实投放路径只在播放态执行）。
    /// </summary>
    public static UsedKeyDropAction ResolveUsedKeyDropAction(
        bool instanceExists,
        bool instanceActive,
        bool isDropped)
    {
        if (!instanceExists)
        {
            return UsedKeyDropAction.Drop;
        }

        if (!instanceActive)
        {
            return UsedKeyDropAction.ReactivateThenDrop;
        }

        return isDropped ? UsedKeyDropAction.Skip : UsedKeyDropAction.Drop;
    }

    /// <summary>
    /// #250：回溯释放（factory.Release）时，若释放的就是门缓存的这颗 UsedKey，则应清掉缓存引用，
    /// 让下一次开门生成属于当前分支的新实例。
    /// </summary>
    public static bool ShouldReleaseCachedUsedKey(bool hasCachedInstance, bool cachedEntityMatchesReleasedEntity)
    {
        return hasCachedInstance && cachedEntityMatchesReleasedEntity;
    }

    private void PlayDoorClip(AudioClip clip)
    {
        if (audioSource != null && clip != null)
        {
            PcmSfx.Play(clip, transform.position, audioSource);
        }
    }
}
