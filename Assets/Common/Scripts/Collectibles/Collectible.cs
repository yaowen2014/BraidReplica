using System;
using UnityEngine;
using UnityEngine.Serialization;

[DisallowMultipleComponent]
[RequireComponent(typeof(Collider2D))]
public sealed class Collectible : MonoBehaviour
{
    private const string PickupAudioDirectory = "Assets/Audios/Environments/Puzzles";

    [SerializeField] private string fragmentId;
    [SerializeField] private Collider2D triggerCollider;
    [SerializeField] private Rigidbody2D body;
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip pickupClip;
    [SerializeField] private GameObject uncollectedVisualRoot;
    [SerializeField] private GameObject collectedVisualRoot;
    [FormerlySerializedAs("fragmentSpriteRenderer")]
    [SerializeField] private SpriteRenderer uncollectedSpriteRenderer;
    [SerializeField] private SpriteRenderer collectedSpriteRenderer;
    [SerializeField] private CollectibleUncollectedBorderVisual uncollectedBorderVisual;

    private bool isCollected;

    public string FragmentId => fragmentId?.Trim() ?? string.Empty;
    public bool IsCollected => isCollected;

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
        RefreshFromRepository();
    }

    private void OnDisable()
    {
        CollectibleSaveSlotContext.SlotChanged -= HandleSlotChanged;
        FragmentStateRepository.FragmentStateChanged -= HandleFragmentStateChanged;
    }

    private void OnValidate()
    {
        fragmentId = fragmentId?.Trim() ?? string.Empty;

        AssignReferences();
        EnsureBodyReference();
        ApplyPhysicsDefaults();

#if UNITY_EDITOR
        ValidatePickupClipPath();

        if (!Application.isPlaying)
        {
            ApplyEditorPreview();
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

        if (FragmentStateRepository.TryMarkCollected(FragmentId))
        {
            PlayPickupClip();
            RefreshFromRepository();
        }
    }

    public void RefreshFromRepository()
    {
        RefreshFromFragmentRepository();
    }

    private void RefreshFromFragmentRepository()
    {
        if (string.IsNullOrWhiteSpace(FragmentId))
        {
            isCollected = false;
            Debug.LogError($"[Collectible] Fragment collectible '{name}' is missing FragmentId.", this);
            ApplyFragmentSafePlaceholder();
            return;
        }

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
        if (string.Equals(change.FragmentId, FragmentId, StringComparison.Ordinal))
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

        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>();
        }

        if (audioSource != null)
        {
            audioSource.playOnAwake = false;
            audioSource.loop = false;
            SpatialSfxAudio.Apply(audioSource);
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
            var visualTransform = transform.Find("Visual_Collected") ?? transform.Find("Visual_CollectedFrame");
            if (visualTransform != null)
            {
                collectedVisualRoot = visualTransform.gameObject;
            }
        }

        if (uncollectedSpriteRenderer == null && uncollectedVisualRoot != null)
        {
            uncollectedSpriteRenderer = uncollectedVisualRoot.GetComponentInChildren<SpriteRenderer>(true);
        }

        if (collectedSpriteRenderer == null && collectedVisualRoot != null)
        {
            collectedSpriteRenderer = collectedVisualRoot.GetComponentInChildren<SpriteRenderer>(true);
        }

        if (uncollectedBorderVisual == null && uncollectedVisualRoot != null)
        {
            uncollectedBorderVisual = uncollectedVisualRoot.GetComponentInChildren<CollectibleUncollectedBorderVisual>(true);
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

        var activeVisualRoot = isCollected ? collectedVisualRoot : uncollectedVisualRoot;
        var activeSpriteRenderer = isCollected ? collectedSpriteRenderer : uncollectedSpriteRenderer;
        if (activeVisualRoot == null || activeSpriteRenderer == null)
        {
            Debug.LogError($"[Collectible] Fragment collectible '{name}' is missing its {(isCollected ? "collected" : "uncollected")} visual root or SpriteRenderer.", this);
            ApplyFragmentSafePlaceholder();
            return;
        }

        if (uncollectedVisualRoot != null)
        {
            uncollectedVisualRoot.SetActive(!isCollected);
        }

        if (collectedVisualRoot != null)
        {
            collectedVisualRoot.SetActive(isCollected);
        }

        if (uncollectedSpriteRenderer != null)
        {
            uncollectedSpriteRenderer.enabled = !isCollected;
        }

        if (collectedSpriteRenderer != null)
        {
            collectedSpriteRenderer.enabled = isCollected;
        }

        activeSpriteRenderer.sprite = sprite;
        activeSpriteRenderer.enabled = true;

        if (!isCollected && uncollectedBorderVisual != null)
        {
            // The Collected artwork is a slightly larger hollow rim; behind the Uncollected
            // artwork it reads as a gold border around the fragment.
            uncollectedBorderVisual.SetSprites(definition.CollectedSprite, definition.UncollectedSprite);
        }

        if (triggerCollider != null)
        {
            triggerCollider.enabled = !isCollected;
        }
    }

    private void ApplyFragmentSafePlaceholder()
    {
        if (uncollectedSpriteRenderer != null)
        {
            uncollectedSpriteRenderer.enabled = false;
        }

        if (collectedSpriteRenderer != null)
        {
            collectedSpriteRenderer.enabled = false;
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

    private void PlayPickupClip()
    {
        if (audioSource == null || pickupClip == null)
        {
            return;
        }

        PcmSfx.Play(pickupClip, transform.position, audioSource);
    }

#if UNITY_EDITOR
    private void ValidatePickupClipPath()
    {
        if (pickupClip == null)
        {
            return;
        }

        var assetPath = UnityEditor.AssetDatabase.GetAssetPath(pickupClip);
        if (!assetPath.StartsWith(PickupAudioDirectory + "/", StringComparison.Ordinal))
        {
            Debug.LogWarning(
                $"[Collectible] Cleared pickup clip on '{name}' because it is outside '{PickupAudioDirectory}'.",
                this);
            pickupClip = null;
        }
    }

    private void ApplyEditorPreview()
    {
        if (string.IsNullOrWhiteSpace(FragmentId))
        {
            ApplyFragmentSafePlaceholder();
            return;
        }

        var collection = FragmentCollection.LoadDefault();
        if (collection == null || !collection.TryGet(FragmentId, out var definition))
        {
            ApplyFragmentSafePlaceholder();
            return;
        }

        isCollected = false;
        ApplyFragmentVisualState(definition);
    }
#endif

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
