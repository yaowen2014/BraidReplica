using UnityEngine;

[DefaultExecutionOrder(1000)]
[DisallowMultipleComponent]
public sealed class EnemyHeldKeyVisual : MonoBehaviour
{
    private const string HandSocketName = "HandSocket";
    private const string HeldKeyVisualName = "HeldKeyVisual";

    [SerializeField] private Transform handSocket;
    [SerializeField] private SpriteRenderer ownerSpriteRenderer;
    [SerializeField] private SpriteRenderer heldKeyRenderer;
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
        ResolveReferences();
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
            if (ownerSpriteRenderer == null)
            {
                ownerSpriteRenderer = GetComponentInChildren<SpriteRenderer>(true);
            }
        }

        if (handSocket == null)
        {
            var socket = transform.Find(HandSocketName);
            if (socket != null)
            {
                handSocket = socket;
            }
        }

        if (heldKeyRenderer == null && handSocket != null)
        {
            var heldKey = handSocket.Find(HeldKeyVisualName);
            if (heldKey != null)
            {
                heldKeyRenderer = heldKey.GetComponent<SpriteRenderer>();
            }
        }
    }

    private void SyncFacingAndSorting()
    {
        if (handSocket == null || ownerSpriteRenderer == null)
        {
            return;
        }

        var socketPosition = handSocket.localPosition;
        socketPosition.x = ownerSpriteRenderer.flipX ? -Mathf.Abs(socketPosition.x) : Mathf.Abs(socketPosition.x);
        handSocket.localPosition = socketPosition;

        if (heldKeyRenderer == null)
        {
            return;
        }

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
