using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class FragmentDisplay : MonoBehaviour
{
    [SerializeField] private string fragmentId;
    [SerializeField] private SpriteRenderer spriteRenderer;
    [SerializeField] private Image image;

    public string FragmentId => fragmentId?.Trim() ?? string.Empty;

    private void Awake()
    {
        AssignReferences();
    }

    private void OnEnable()
    {
        FragmentStateRepository.FragmentStateChanged += HandleStateChanged;
        CollectibleSaveSlotContext.SlotChanged += HandleSlotChanged;
        Refresh();
    }

    private void OnDisable()
    {
        FragmentStateRepository.FragmentStateChanged -= HandleStateChanged;
        CollectibleSaveSlotContext.SlotChanged -= HandleSlotChanged;
    }

    private void OnValidate()
    {
        fragmentId = FragmentId;
        AssignReferences();
    }

    public void Refresh()
    {
        if (string.IsNullOrWhiteSpace(FragmentId) || !FragmentStateRepository.TryGetCurrentSprite(FragmentId, out var currentSprite))
        {
            ApplySafePlaceholder();
            return;
        }

        if (spriteRenderer != null)
        {
            spriteRenderer.sprite = currentSprite;
            spriteRenderer.enabled = true;
        }

        if (image != null)
        {
            image.sprite = currentSprite;
            image.enabled = true;
        }
    }

    private void HandleStateChanged(FragmentStateChange change)
    {
        if (string.Equals(change.FragmentId, FragmentId, System.StringComparison.Ordinal))
        {
            Refresh();
        }
    }

    private void HandleSlotChanged(string _)
    {
        Refresh();
    }

    private void AssignReferences()
    {
        if (spriteRenderer == null)
        {
            spriteRenderer = GetComponent<SpriteRenderer>();
        }

        if (image == null)
        {
            image = GetComponent<Image>();
        }
    }

    private void ApplySafePlaceholder()
    {
        if (spriteRenderer != null)
        {
            spriteRenderer.enabled = false;
        }

        if (image != null)
        {
            image.enabled = false;
        }
    }
}
