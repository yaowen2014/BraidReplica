using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Collider2D))]
public sealed class Collectible : MonoBehaviour
{
    [SerializeField] private string collectibleId;
    [SerializeField] private string levelId;
    [SerializeField] private Collider2D triggerCollider;
    [SerializeField] private Rigidbody2D body;
    [SerializeField] private GameObject uncollectedVisualRoot;
    [SerializeField] private GameObject collectedVisualRoot;
    [SerializeField, HideInInspector] private string editorObjectKey;

    private bool isCollected;

    public string CollectibleId => collectibleId?.Trim() ?? string.Empty;
    public string LevelId => ResolveLevelId();
    public bool IsCollected => isCollected;

    internal string EditorCollectibleId
    {
        get => collectibleId;
        set => collectibleId = value?.Trim() ?? string.Empty;
    }

    internal string EditorLevelId
    {
        get => levelId;
        set => levelId = value?.Trim() ?? string.Empty;
    }

    internal string EditorObjectKey
    {
        get => editorObjectKey;
        set => editorObjectKey = value?.Trim() ?? string.Empty;
    }

    private void Reset()
    {
        AssignReferences();
        EnsureBodyReference();
        ApplyPhysicsDefaults();
    }

    private void Awake()
    {
        AssignReferences();
        ApplyPhysicsDefaults();
    }

    private void OnEnable()
    {
        CollectibleSaveSlotContext.SlotChanged += HandleSlotChanged;
        CollectibleRegistry.Register(this);
        RefreshFromRepository();
    }

    private void OnDisable()
    {
        CollectibleSaveSlotContext.SlotChanged -= HandleSlotChanged;
        CollectibleRegistry.Unregister(this);
    }

    private void OnValidate()
    {
        collectibleId = collectibleId?.Trim() ?? string.Empty;
        levelId = levelId?.Trim() ?? string.Empty;
        editorObjectKey = editorObjectKey?.Trim() ?? string.Empty;

        AssignReferences();
        EnsureBodyReference();
        ApplyPhysicsDefaults();

#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            CollectibleEditorUtility.SynchronizeEditorState(this);
        }
#endif
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (isCollected || other == null)
        {
            return;
        }

        var manager = TimeRewindManager.Instance;
        if (manager != null && manager.IsTimeControlActive)
        {
            return;
        }

        if (!HasValidRuntimeConfiguration(true) || FindPlayer(other) == null)
        {
            return;
        }

        if (!CollectibleStateRepository.TryMarkCollected(LevelId, CollectibleId))
        {
            return;
        }

        isCollected = true;
        ApplyVisualState();
    }

    public void RefreshFromRepository()
    {
        if (!HasValidRuntimeConfiguration(true))
        {
            isCollected = false;
            ApplyVisualState();
            return;
        }

        isCollected = CollectibleStateRepository.IsCollected(LevelId, CollectibleId);
        ApplyVisualState();
    }

    private void HandleSlotChanged(string _)
    {
        RefreshFromRepository();
    }

    private void AssignReferences()
    {
        if (triggerCollider == null)
        {
            triggerCollider = GetComponent<Collider2D>();
        }

        if (body == null)
        {
            body = GetComponent<Rigidbody2D>();
        }

        if (uncollectedVisualRoot == null)
        {
            var visualTransform = transform.Find("Visual_Uncollected");
            if (visualTransform != null)
            {
                uncollectedVisualRoot = visualTransform.gameObject;
            }
        }

        if (collectedVisualRoot == null)
        {
            var visualTransform = transform.Find("Visual_CollectedFrame");
            if (visualTransform != null)
            {
                collectedVisualRoot = visualTransform.gameObject;
            }
        }
    }

    private void EnsureBodyReference()
    {
        if (body != null)
        {
            return;
        }

        body = GetComponent<Rigidbody2D>();
        if (body == null)
        {
            body = gameObject.AddComponent<Rigidbody2D>();
        }
    }

    private void ApplyPhysicsDefaults()
    {
        if (triggerCollider != null)
        {
            triggerCollider.isTrigger = true;
        }

        if (body == null)
        {
            return;
        }

        body.bodyType = RigidbodyType2D.Kinematic;
        body.simulated = true;
        body.gravityScale = 0f;
        body.linearDamping = 0f;
        body.angularDamping = 0.05f;
        body.constraints = RigidbodyConstraints2D.FreezeRotation;
    }

    private void ApplyVisualState()
    {
        if (uncollectedVisualRoot != null)
        {
            uncollectedVisualRoot.SetActive(!isCollected);
        }

        if (collectedVisualRoot != null)
        {
            collectedVisualRoot.SetActive(isCollected);
        }
    }

    private bool HasValidRuntimeConfiguration(bool logErrors)
    {
        if (!string.IsNullOrWhiteSpace(CollectibleId) && !string.IsNullOrWhiteSpace(LevelId))
        {
            return true;
        }

        if (!logErrors)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(CollectibleId))
        {
            Debug.LogError($"[Collectible] Collectible '{name}' is missing CollectibleId.");
        }

        if (string.IsNullOrWhiteSpace(LevelId))
        {
            Debug.LogError($"[Collectible] Collectible '{name}' is missing LevelId.");
        }

        return false;
    }

    private string ResolveLevelId()
    {
        if (!string.IsNullOrWhiteSpace(levelId))
        {
            return levelId.Trim();
        }

        var scenePath = gameObject.scene.path;
        return scenePath?.Trim() ?? string.Empty;
    }

    private static PlayerController FindPlayer(Collider2D other)
    {
        var player = other.GetComponent<PlayerController>();
        if (player != null)
        {
            return player;
        }

        var attachedBody = other.attachedRigidbody;
        if (attachedBody != null)
        {
            player = attachedBody.GetComponent<PlayerController>();
            if (player != null)
            {
                return player;
            }
        }

        return other.GetComponentInParent<PlayerController>();
    }
}
