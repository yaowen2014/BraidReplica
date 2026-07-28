using System;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Collider2D))]
public sealed class Collectible : MonoBehaviour
{
    // Retained only for compatibility with existing scenes and one-time legacy-save migration.
    [SerializeField] private string collectibleId;
    [SerializeField] private string levelId;
    [SerializeField] private string fragmentId;
    [SerializeField] private Collider2D triggerCollider;
    [SerializeField] private Rigidbody2D body;
    [SerializeField] private GameObject uncollectedVisualRoot;
    [SerializeField] private GameObject collectedVisualRoot;
    [SerializeField] private SpriteRenderer fragmentSpriteRenderer;
    [SerializeField, HideInInspector] private string editorObjectKey;

    private bool isCollected;

    public string FragmentId => fragmentId?.Trim() ?? string.Empty;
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
        FragmentStateRepository.FragmentStateChanged += HandleFragmentStateChanged;
        if (!UsesFragmentSystem)
        {
            CollectibleRegistry.Register(this);
        }

        RefreshFromRepository();
    }

    private void OnDisable()
    {
        CollectibleSaveSlotContext.SlotChanged -= HandleSlotChanged;
        FragmentStateRepository.FragmentStateChanged -= HandleFragmentStateChanged;
        CollectibleRegistry.Unregister(this);
    }

    private void OnValidate()
    {
        collectibleId = collectibleId?.Trim() ?? string.Empty;
        levelId = levelId?.Trim() ?? string.Empty;
        fragmentId = fragmentId?.Trim() ?? string.Empty;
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

        if (FindPlayer(other) == null)
        {
            return;
        }

        if (UsesFragmentSystem)
        {
            if (FragmentStateRepository.TryMarkCollected(FragmentId))
            {
                RefreshFromRepository();
            }

            return;
        }

        if (!HasValidLegacyRuntimeConfiguration(true) || !CollectibleStateRepository.TryMarkCollected(LevelId, CollectibleId))
        {
            return;
        }

        isCollected = true;
        ApplyLegacyVisualState();
    }

    public void RefreshFromRepository()
    {
        if (UsesFragmentSystem)
        {
            RefreshFromFragmentRepository();
            return;
        }

        if (!HasValidLegacyRuntimeConfiguration(true))
        {
            isCollected = false;
            ApplyLegacyVisualState();
            return;
        }

        isCollected = CollectibleStateRepository.IsCollected(LevelId, CollectibleId);
        ApplyLegacyVisualState();
    }

    private bool UsesFragmentSystem => !string.IsNullOrWhiteSpace(FragmentId);

    private void RefreshFromFragmentRepository()
    {
        if (!FragmentStateRepository.TryGetDefinition(FragmentId, out var definition))
        {
            isCollected = false;
            ApplyFragmentSafePlaceholder();
            return;
        }

        isCollected = FragmentStateRepository.IsCollected(FragmentId);
        ApplyFragmentVisualState(definition);
    }

    private void HandleSlotChanged(string _)
    {
        RefreshFromRepository();
    }

    private void HandleFragmentStateChanged(FragmentStateChange change)
    {
        if (UsesFragmentSystem && string.Equals(change.FragmentId, FragmentId, StringComparison.Ordinal))
        {
            RefreshFromRepository();
        }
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

        if (fragmentSpriteRenderer == null && uncollectedVisualRoot != null)
        {
            fragmentSpriteRenderer = uncollectedVisualRoot.GetComponentInChildren<SpriteRenderer>(true);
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

    private void ApplyFragmentVisualState(FragmentDefinition definition)
    {
        var sprite = definition.GetSprite(isCollected);
        if (sprite == null)
        {
            Debug.LogError($"[Collectible] Fragment '{FragmentId}' has a missing {(isCollected ? "collected" : "uncollected")} sprite on '{name}'.");
            ApplyFragmentSafePlaceholder();
            return;
        }

        if (uncollectedVisualRoot != null)
        {
            uncollectedVisualRoot.SetActive(true);
        }

        if (collectedVisualRoot != null)
        {
            collectedVisualRoot.SetActive(false);
        }

        if (fragmentSpriteRenderer == null)
        {
            Debug.LogError($"[Collectible] Fragment collectible '{name}' is missing its SpriteRenderer.");
            ApplyFragmentSafePlaceholder();
            return;
        }

        fragmentSpriteRenderer.sprite = sprite;
        fragmentSpriteRenderer.enabled = true;
        if (triggerCollider != null)
        {
            triggerCollider.enabled = !isCollected;
        }
    }

    private void ApplyFragmentSafePlaceholder()
    {
        if (fragmentSpriteRenderer != null)
        {
            fragmentSpriteRenderer.enabled = false;
        }

        if (uncollectedVisualRoot != null)
        {
            uncollectedVisualRoot.SetActive(false);
        }

        if (collectedVisualRoot != null)
        {
            collectedVisualRoot.SetActive(false);
        }

        if (triggerCollider != null)
        {
            triggerCollider.enabled = false;
        }
    }

    private void ApplyLegacyVisualState()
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

    private bool HasValidLegacyRuntimeConfiguration(bool logErrors)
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
            Debug.LogError($"[Collectible] Legacy collectible '{name}' is missing CollectibleId and FragmentId.");
        }

        if (string.IsNullOrWhiteSpace(LevelId))
        {
            Debug.LogError($"[Collectible] Legacy collectible '{name}' is missing LevelId.");
        }

        return false;
    }

    private string ResolveLevelId()
    {
        if (!string.IsNullOrWhiteSpace(levelId))
        {
            return levelId.Trim();
        }

        return gameObject.scene.path?.Trim() ?? string.Empty;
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
