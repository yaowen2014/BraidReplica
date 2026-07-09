using UnityEngine;

[ExecuteAlways]
public sealed class KC039TestObstacleConfigurator : MonoBehaviour
{
    private const string VisualRootName = "VisualRoot";
    private const string RectangleVisualName = "RectangleVisual";
    private const string RoundedCenterName = "RoundedCenter";
    private const string RoundedTopName = "RoundedTop";
    private const string RoundedBottomName = "RoundedBottom";
    private const string RoundedLeftName = "RoundedLeft";
    private const string RoundedRightName = "RoundedRight";
    private const string RoundedTopLeftName = "RoundedTopLeft";
    private const string RoundedTopRightName = "RoundedTopRight";
    private const string RoundedBottomLeftName = "RoundedBottomLeft";
    private const string RoundedBottomRightName = "RoundedBottomRight";

    public enum EdgeMode
    {
        Rectangle = 0,
        Rounded = 1
    }

    [SerializeField] private EdgeMode edgeMode = EdgeMode.Rectangle;
    [SerializeField] private BoxCollider2D boxCollider;
    [SerializeField] private PhysicsMaterial2D colliderMaterial;
    [SerializeField, Min(0f)] private float friction = 0f;
    [SerializeField, Min(0f)] private float bounciness = 0f;
    [SerializeField, Min(0f)] private float roundedEdgeRadius = 0.12f;
    [SerializeField] private Sprite squareSprite;
    [SerializeField] private Sprite circleSprite;
    [SerializeField] private Color visualColor = new(0.88f, 0.68f, 0.22f, 1f);
    [SerializeField] private int sortingOrder = 1;

    private Transform visualRoot;
    private SpriteRenderer rectangleRenderer;
    private SpriteRenderer roundedCenterRenderer;
    private SpriteRenderer roundedTopRenderer;
    private SpriteRenderer roundedBottomRenderer;
    private SpriteRenderer roundedLeftRenderer;
    private SpriteRenderer roundedRightRenderer;
    private SpriteRenderer roundedTopLeftRenderer;
    private SpriteRenderer roundedTopRightRenderer;
    private SpriteRenderer roundedBottomLeftRenderer;
    private SpriteRenderer roundedBottomRightRenderer;

    public void ApplyConfiguration()
    {
        ResolveReferences();
        ConfigureMaterial();
        ConfigureColliderShape();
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
        if (boxCollider == null)
        {
            boxCollider = GetComponent<BoxCollider2D>();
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

        if (boxCollider != null)
        {
            boxCollider.sharedMaterial = colliderMaterial;
        }
    }

    private void ConfigureColliderShape()
    {
        if (boxCollider == null)
        {
            return;
        }

        boxCollider.edgeRadius = edgeMode == EdgeMode.Rounded ? roundedEdgeRadius : 0f;
    }

    private void EnsureVisualReferences()
    {
        var rootSpriteRenderer = GetComponent<SpriteRenderer>();
        if (rootSpriteRenderer != null)
        {
            rootSpriteRenderer.enabled = false;
        }

        visualRoot = FindOrCreateChild(transform, VisualRootName);
        rectangleRenderer = FindOrCreateSpriteRenderer(visualRoot, RectangleVisualName);
        roundedCenterRenderer = FindOrCreateSpriteRenderer(visualRoot, RoundedCenterName);
        roundedTopRenderer = FindOrCreateSpriteRenderer(visualRoot, RoundedTopName);
        roundedBottomRenderer = FindOrCreateSpriteRenderer(visualRoot, RoundedBottomName);
        roundedLeftRenderer = FindOrCreateSpriteRenderer(visualRoot, RoundedLeftName);
        roundedRightRenderer = FindOrCreateSpriteRenderer(visualRoot, RoundedRightName);
        roundedTopLeftRenderer = FindOrCreateSpriteRenderer(visualRoot, RoundedTopLeftName);
        roundedTopRightRenderer = FindOrCreateSpriteRenderer(visualRoot, RoundedTopRightName);
        roundedBottomLeftRenderer = FindOrCreateSpriteRenderer(visualRoot, RoundedBottomLeftName);
        roundedBottomRightRenderer = FindOrCreateSpriteRenderer(visualRoot, RoundedBottomRightName);
    }

    private void ConfigureVisuals()
    {
        if (boxCollider == null || squareSprite == null || circleSprite == null)
        {
            return;
        }

        EnsureVisualReferences();

        ConfigureRenderer(rectangleRenderer, squareSprite);
        ConfigureRenderer(roundedCenterRenderer, squareSprite);
        ConfigureRenderer(roundedTopRenderer, squareSprite);
        ConfigureRenderer(roundedBottomRenderer, squareSprite);
        ConfigureRenderer(roundedLeftRenderer, squareSprite);
        ConfigureRenderer(roundedRightRenderer, squareSprite);
        ConfigureRenderer(roundedTopLeftRenderer, circleSprite);
        ConfigureRenderer(roundedTopRightRenderer, circleSprite);
        ConfigureRenderer(roundedBottomLeftRenderer, circleSprite);
        ConfigureRenderer(roundedBottomRightRenderer, circleSprite);

        var useRoundedVisual = edgeMode == EdgeMode.Rounded && roundedEdgeRadius > 0.0001f;
        rectangleRenderer.gameObject.SetActive(!useRoundedVisual);
        SetRoundedRenderersActive(useRoundedVisual);

        if (useRoundedVisual)
        {
            ApplyRoundedVisual();
        }
        else
        {
            ApplyRectangleVisual();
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

    private void ApplyRectangleVisual()
    {
        rectangleRenderer.transform.localPosition = new Vector3(boxCollider.offset.x, boxCollider.offset.y, 0f);
        rectangleRenderer.transform.localScale = GetSpriteScale(squareSprite, boxCollider.size);
    }

    private void ApplyRoundedVisual()
    {
        var size = boxCollider.size;
        var offset = boxCollider.offset;
        var radius = Mathf.Min(roundedEdgeRadius, size.x * 0.5f, size.y * 0.5f);
        var diameter = radius * 2f;
        var centerWidth = Mathf.Max(0f, size.x - diameter);
        var centerHeight = Mathf.Max(0f, size.y - diameter);

        roundedCenterRenderer.transform.localPosition = new Vector3(offset.x, offset.y, 0f);
        roundedCenterRenderer.transform.localScale = GetSpriteScale(squareSprite, new Vector2(centerWidth, centerHeight));

        roundedTopRenderer.transform.localPosition = new Vector3(offset.x, offset.y + size.y * 0.5f - radius * 0.5f, 0f);
        roundedTopRenderer.transform.localScale = GetSpriteScale(squareSprite, new Vector2(centerWidth, radius));

        roundedBottomRenderer.transform.localPosition = new Vector3(offset.x, offset.y - size.y * 0.5f + radius * 0.5f, 0f);
        roundedBottomRenderer.transform.localScale = GetSpriteScale(squareSprite, new Vector2(centerWidth, radius));

        roundedLeftRenderer.transform.localPosition = new Vector3(offset.x - size.x * 0.5f + radius * 0.5f, offset.y, 0f);
        roundedLeftRenderer.transform.localScale = GetSpriteScale(squareSprite, new Vector2(radius, centerHeight));

        roundedRightRenderer.transform.localPosition = new Vector3(offset.x + size.x * 0.5f - radius * 0.5f, offset.y, 0f);
        roundedRightRenderer.transform.localScale = GetSpriteScale(squareSprite, new Vector2(radius, centerHeight));

        var cornerScale = GetSpriteScale(circleSprite, new Vector2(diameter, diameter));
        roundedTopLeftRenderer.transform.localPosition = new Vector3(offset.x - size.x * 0.5f + radius, offset.y + size.y * 0.5f - radius, 0f);
        roundedTopLeftRenderer.transform.localScale = cornerScale;
        roundedTopRightRenderer.transform.localPosition = new Vector3(offset.x + size.x * 0.5f - radius, offset.y + size.y * 0.5f - radius, 0f);
        roundedTopRightRenderer.transform.localScale = cornerScale;
        roundedBottomLeftRenderer.transform.localPosition = new Vector3(offset.x - size.x * 0.5f + radius, offset.y - size.y * 0.5f + radius, 0f);
        roundedBottomLeftRenderer.transform.localScale = cornerScale;
        roundedBottomRightRenderer.transform.localPosition = new Vector3(offset.x + size.x * 0.5f - radius, offset.y - size.y * 0.5f + radius, 0f);
        roundedBottomRightRenderer.transform.localScale = cornerScale;
    }

    private void SetRoundedRenderersActive(bool isActive)
    {
        roundedCenterRenderer.gameObject.SetActive(isActive);
        roundedTopRenderer.gameObject.SetActive(isActive);
        roundedBottomRenderer.gameObject.SetActive(isActive);
        roundedLeftRenderer.gameObject.SetActive(isActive);
        roundedRightRenderer.gameObject.SetActive(isActive);
        roundedTopLeftRenderer.gameObject.SetActive(isActive);
        roundedTopRightRenderer.gameObject.SetActive(isActive);
        roundedBottomLeftRenderer.gameObject.SetActive(isActive);
        roundedBottomRightRenderer.gameObject.SetActive(isActive);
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
