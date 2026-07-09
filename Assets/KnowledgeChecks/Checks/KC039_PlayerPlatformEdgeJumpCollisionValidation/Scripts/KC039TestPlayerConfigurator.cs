using UnityEngine;

[ExecuteAlways]
public sealed class KC039TestPlayerConfigurator : MonoBehaviour
{
    private const string VisualRootName = "VisualRoot";
    private const string BoxVisualName = "BoxVisual";
    private const string CapsuleBodyVisualName = "CapsuleBodyVisual";
    private const string CapsuleTopVisualName = "CapsuleTopVisual";
    private const string CapsuleBottomVisualName = "CapsuleBottomVisual";

    public enum ColliderMode
    {
        Capsule = 0,
        Box = 1
    }

    [SerializeField] private ColliderMode colliderMode = ColliderMode.Capsule;
    [SerializeField] private CapsuleCollider2D capsuleCollider;
    [SerializeField] private BoxCollider2D boxCollider;
    [SerializeField] private BoxCollider2D climbBoundsCollider;
    [SerializeField] private PhysicsMaterial2D colliderMaterial;
    [SerializeField, Min(0f)] private float friction = 0f;
    [SerializeField, Min(0f)] private float bounciness = 0f;
    [SerializeField] private Sprite squareSprite;
    [SerializeField] private Sprite circleSprite;
    [SerializeField] private Color visualColor = new(0.22f, 0.85f, 0.95f, 1f);
    [SerializeField] private int sortingOrder = 3;

    private Transform visualRoot;
    private SpriteRenderer boxVisualRenderer;
    private SpriteRenderer capsuleBodyRenderer;
    private SpriteRenderer capsuleTopRenderer;
    private SpriteRenderer capsuleBottomRenderer;

    public void ApplyConfiguration()
    {
        ResolveReferences();
        ConfigureMaterial();
        ConfigureColliders();
        SyncClimbBounds();
        ConfigureVisuals();
    }

    private void Awake()
    {
        ApplyConfiguration();
    }

    private void Reset()
    {
        ResolveReferences();
        ApplyConfiguration();
    }

    private void OnValidate()
    {
        ApplyConfiguration();
    }

    private void ResolveReferences()
    {
        if (capsuleCollider == null)
        {
            capsuleCollider = GetComponent<CapsuleCollider2D>();
        }

        if (boxCollider == null)
        {
            boxCollider = GetComponent<BoxCollider2D>();
        }

        if (climbBoundsCollider == null)
        {
            var climbBounds = transform.Find("ClimbBounds");
            if (climbBounds != null)
            {
                climbBoundsCollider = climbBounds.GetComponent<BoxCollider2D>();
            }
        }

        EnsureVisualReferences();
    }

    private void ConfigureMaterial()
    {
        if (colliderMaterial == null)
        {
            return;
        }

        colliderMaterial.friction = friction;
        colliderMaterial.bounciness = bounciness;

        if (capsuleCollider != null)
        {
            capsuleCollider.sharedMaterial = colliderMaterial;
        }

        if (boxCollider != null)
        {
            boxCollider.sharedMaterial = colliderMaterial;
        }
    }

    private void ConfigureColliders()
    {
        if (capsuleCollider != null)
        {
            capsuleCollider.enabled = colliderMode == ColliderMode.Capsule;
        }

        if (boxCollider != null)
        {
            boxCollider.enabled = colliderMode == ColliderMode.Box;
        }
    }

    private void SyncClimbBounds()
    {
        if (climbBoundsCollider == null)
        {
            return;
        }

        climbBoundsCollider.isTrigger = true;

        if (colliderMode == ColliderMode.Capsule && capsuleCollider != null)
        {
            climbBoundsCollider.offset = capsuleCollider.offset;
            climbBoundsCollider.size = capsuleCollider.size;
        }
        else if (colliderMode == ColliderMode.Box && boxCollider != null)
        {
            climbBoundsCollider.offset = boxCollider.offset;
            climbBoundsCollider.size = boxCollider.size;
        }
    }

    private void EnsureVisualReferences()
    {
        var rootSpriteRenderer = GetComponent<SpriteRenderer>();
        if (rootSpriteRenderer != null)
        {
            rootSpriteRenderer.enabled = false;
        }

        visualRoot = FindOrCreateChild(transform, VisualRootName);
        boxVisualRenderer = FindOrCreateSpriteRenderer(visualRoot, BoxVisualName);
        capsuleBodyRenderer = FindOrCreateSpriteRenderer(visualRoot, CapsuleBodyVisualName);
        capsuleTopRenderer = FindOrCreateSpriteRenderer(visualRoot, CapsuleTopVisualName);
        capsuleBottomRenderer = FindOrCreateSpriteRenderer(visualRoot, CapsuleBottomVisualName);
    }

    private void ConfigureVisuals()
    {
        if (squareSprite == null || circleSprite == null)
        {
            return;
        }

        EnsureVisualReferences();

        ConfigureRenderer(boxVisualRenderer, squareSprite);
        ConfigureRenderer(capsuleBodyRenderer, squareSprite);
        ConfigureRenderer(capsuleTopRenderer, circleSprite);
        ConfigureRenderer(capsuleBottomRenderer, circleSprite);

        var useCapsuleVisual = colliderMode == ColliderMode.Capsule && capsuleCollider != null;
        boxVisualRenderer.gameObject.SetActive(!useCapsuleVisual);
        capsuleBodyRenderer.gameObject.SetActive(useCapsuleVisual);
        capsuleTopRenderer.gameObject.SetActive(useCapsuleVisual);
        capsuleBottomRenderer.gameObject.SetActive(useCapsuleVisual);

        if (useCapsuleVisual)
        {
            ApplyCapsuleVisual();
        }
        else if (boxCollider != null)
        {
            ApplyBoxVisual();
        }
    }

    private void ConfigureRenderer(SpriteRenderer renderer, Sprite sprite)
    {
        if (renderer == null)
        {
            return;
        }

        renderer.sprite = sprite;
        renderer.color = visualColor;
        renderer.sortingLayerName = "Default";
        renderer.sortingOrder = sortingOrder;
    }

    private void ApplyBoxVisual()
    {
        boxVisualRenderer.transform.localPosition = new Vector3(boxCollider.offset.x, boxCollider.offset.y, 0f);
        boxVisualRenderer.transform.localScale = GetSpriteScale(squareSprite, boxCollider.size);
    }

    private void ApplyCapsuleVisual()
    {
        var size = capsuleCollider.size;
        var offset = capsuleCollider.offset;
        var isVertical = capsuleCollider.direction == CapsuleDirection2D.Vertical;

        if (isVertical)
        {
            var capDiameter = size.x;
            var straightHeight = Mathf.Max(0f, size.y - capDiameter);

            capsuleBodyRenderer.transform.localPosition = new Vector3(offset.x, offset.y, 0f);
            capsuleBodyRenderer.transform.localScale = GetSpriteScale(squareSprite, new Vector2(size.x, straightHeight));

            var capOffsetY = straightHeight * 0.5f;
            capsuleTopRenderer.transform.localPosition = new Vector3(offset.x, offset.y + capOffsetY, 0f);
            capsuleBottomRenderer.transform.localPosition = new Vector3(offset.x, offset.y - capOffsetY, 0f);
            var capScale = GetSpriteScale(circleSprite, new Vector2(capDiameter, capDiameter));
            capsuleTopRenderer.transform.localScale = capScale;
            capsuleBottomRenderer.transform.localScale = capScale;
        }
        else
        {
            var capDiameter = size.y;
            var straightWidth = Mathf.Max(0f, size.x - capDiameter);

            capsuleBodyRenderer.transform.localPosition = new Vector3(offset.x, offset.y, 0f);
            capsuleBodyRenderer.transform.localScale = GetSpriteScale(squareSprite, new Vector2(straightWidth, size.y));

            var capOffsetX = straightWidth * 0.5f;
            capsuleTopRenderer.transform.localPosition = new Vector3(offset.x - capOffsetX, offset.y, 0f);
            capsuleBottomRenderer.transform.localPosition = new Vector3(offset.x + capOffsetX, offset.y, 0f);
            var capScale = GetSpriteScale(circleSprite, new Vector2(capDiameter, capDiameter));
            capsuleTopRenderer.transform.localScale = capScale;
            capsuleBottomRenderer.transform.localScale = capScale;
        }
    }

    private static Vector3 GetSpriteScale(Sprite sprite, Vector2 targetSize)
    {
        if (sprite == null)
        {
            return Vector3.one;
        }

        var spriteSize = sprite.bounds.size;
        var scaleX = spriteSize.x > 0.0001f ? targetSize.x / spriteSize.x : 1f;
        var scaleY = spriteSize.y > 0.0001f ? targetSize.y / spriteSize.y : 1f;
        return new Vector3(scaleX, scaleY, 1f);
    }

    private static Transform FindOrCreateChild(Transform parent, string childName)
    {
        var child = parent.Find(childName);
        if (child != null)
        {
            return child;
        }

        var childObject = new GameObject(childName);
        child = childObject.transform;
        child.SetParent(parent, false);
        child.localPosition = Vector3.zero;
        child.localRotation = Quaternion.identity;
        child.localScale = Vector3.one;
        return child;
    }

    private static SpriteRenderer FindOrCreateSpriteRenderer(Transform parent, string childName)
    {
        var child = FindOrCreateChild(parent, childName);
        var renderer = child.GetComponent<SpriteRenderer>();
        if (renderer == null)
        {
            renderer = child.gameObject.AddComponent<SpriteRenderer>();
        }

        return renderer;
    }
}
