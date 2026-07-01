using UnityEngine;

[DefaultExecutionOrder(1000)]
[DisallowMultipleComponent]
public sealed class EnemyHeldKeyVisual : MonoBehaviour
{
    private const string HeldKeyVisualName = "HeldKeyVisual";

    [SerializeField] private SpriteRenderer ownerSpriteRenderer;
    [SerializeField] private SpriteRenderer heldKeyRenderer;
    [SerializeField] private Vector3 localOffset = new Vector3(0.28f, 0.12f, 0f);
    [SerializeField] private int sortingOrderOffset = 1;

    private bool shouldBeVisible;

    private void Awake()
    {
        ResolveReferences();
        SetVisible(false);
    }

    private void LateUpdate()
    {
        ResolveReferences();
        SyncFacingAndSorting();
    }

    public void SetVisible(bool visible)
    {
        shouldBeVisible = visible;
        ApplyVisibility();
    }

    public void SyncAppearanceFromKey(KeyPickup keyPickup)
    {
        ResolveReferences();
        if (heldKeyRenderer == null || keyPickup == null)
        {
            return;
        }

        var keyRenderer = keyPickup.GetComponent<SpriteRenderer>();
        if (keyRenderer == null)
        {
            return;
        }

        if (keyRenderer.sprite != null)
        {
            heldKeyRenderer.sprite = keyRenderer.sprite;
        }

        heldKeyRenderer.color = keyRenderer.color;
        heldKeyRenderer.transform.localScale = Vector3.one;
    }

    private void ResolveReferences()
    {
        if (ownerSpriteRenderer == null)
        {
            ownerSpriteRenderer = GetComponent<SpriteRenderer>();
        }

        if (heldKeyRenderer == null && Application.isPlaying)
        {
            var child = transform.Find(HeldKeyVisualName);
            if (child == null)
            {
                child = new GameObject(HeldKeyVisualName).transform;
                child.SetParent(transform, false);
            }

            heldKeyRenderer = child.GetComponent<SpriteRenderer>();
            if (heldKeyRenderer == null)
            {
                heldKeyRenderer = child.gameObject.AddComponent<SpriteRenderer>();
            }
        }
    }

    private void SyncFacingAndSorting()
    {
        if (ownerSpriteRenderer == null || heldKeyRenderer == null)
        {
            return;
        }

        var position = localOffset;
        position.x = ownerSpriteRenderer.flipX ? -Mathf.Abs(localOffset.x) : Mathf.Abs(localOffset.x);
        heldKeyRenderer.transform.localPosition = position;
        heldKeyRenderer.flipX = ownerSpriteRenderer.flipX;
        heldKeyRenderer.sortingLayerID = ownerSpriteRenderer.sortingLayerID;
        heldKeyRenderer.sortingOrder = ownerSpriteRenderer.sortingOrder + sortingOrderOffset;
        ApplyVisibility();
    }

    private void ApplyVisibility()
    {
        if (heldKeyRenderer == null)
        {
            return;
        }

        heldKeyRenderer.enabled = shouldBeVisible && ownerSpriteRenderer != null && ownerSpriteRenderer.enabled;
    }
}
