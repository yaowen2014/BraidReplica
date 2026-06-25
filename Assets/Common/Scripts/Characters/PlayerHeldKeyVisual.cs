using UnityEngine;

[DefaultExecutionOrder(1000)]
[DisallowMultipleComponent]
public sealed class PlayerHeldKeyVisual : MonoBehaviour
{
    private const string HandSocketName = "HandSocket";
    private const string HeldKeyVisualName = "HeldKeyVisual";

    [SerializeField] private Transform handSocket;
    [SerializeField] private SpriteRenderer heldKeyRenderer;
    [SerializeField] private SpriteRenderer ownerSpriteRenderer;

    private void Awake()
    {
        ResolveReferences();
        SetVisible(false);
    }

    private void LateUpdate()
    {
        ResolveReferences();
        SyncFacing();
    }

    public void SetVisible(bool visible)
    {
        ResolveReferences();
        if (heldKeyRenderer != null)
        {
            heldKeyRenderer.enabled = visible;
        }
    }

    public void SyncAppearanceFromSceneKey()
    {
        ResolveReferences();
        if (heldKeyRenderer == null)
        {
            return;
        }

        var keyPickup = FindFirstObjectByType<KeyPickup>();
        if (keyPickup == null)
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

    private void SyncFacing()
    {
        if (handSocket == null || ownerSpriteRenderer == null)
        {
            return;
        }

        var socketPosition = handSocket.localPosition;
        socketPosition.x = ownerSpriteRenderer.flipX ? -Mathf.Abs(socketPosition.x) : Mathf.Abs(socketPosition.x);
        handSocket.localPosition = socketPosition;

        if (heldKeyRenderer != null)
        {
            heldKeyRenderer.flipX = ownerSpriteRenderer.flipX;
        }
    }
}
