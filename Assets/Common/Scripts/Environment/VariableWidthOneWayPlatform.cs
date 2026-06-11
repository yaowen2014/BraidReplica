using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif

[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody2D), typeof(PlatformEffector2D), typeof(EdgeCollider2D))]
public sealed class VariableWidthOneWayPlatform : MonoBehaviour
{
    private const string VisualRootName = "VisualRoot";
    private const string LeftSpritePath = "Assets/Images/Environment/OneWayPlatforms/Sliced/one_way_platform_left.png";
    private const string MiddleSpritePath = "Assets/Images/Environment/OneWayPlatforms/Sliced/one_way_platform_middle.png";
    private const string RightSpritePath = "Assets/Images/Environment/OneWayPlatforms/Sliced/one_way_platform_right.png";

    [SerializeField, Min(2)] private int width = 2;
    [SerializeField] private Transform visualRoot;
    [SerializeField] private Sprite leftSprite;
    [SerializeField] private Sprite middleSprite;
    [SerializeField] private Sprite rightSprite;
    [SerializeField] private string sortingLayerName = "Default";
    [SerializeField] private int sortingOrder;
    [SerializeField] private float surfaceY = 0.92f;
    [SerializeField, Min(0f)] private float leftSurfaceStartX = 0.18f;
    [SerializeField, Min(0f)] private float leftSurfaceEndX = 4.42f;
    [SerializeField, Min(0f)] private float middleSurfaceStartX = 0.06f;
    [SerializeField, Min(0f)] private float middleSurfaceEndX = 5.50f;
    [SerializeField, Min(0f)] private float rightSurfaceStartX = 0.08f;
    [SerializeField, Min(0f)] private float rightSurfaceEndX = 3.98f;
    [SerializeField, Min(0f)] private float edgeBevelWidth = 0.45f;
    [SerializeField, Min(0f)] private float edgeBevelDrop = 0.35f;

#if UNITY_EDITOR
    [System.NonSerialized] private bool editorRebuildQueued;
#endif

    public int Width
    {
        get => width;
        set
        {
            width = Mathf.Max(2, value);
            Rebuild();
        }
    }

    private void Reset()
    {
        width = Mathf.Max(2, width);
        EnsureVisualRoot();
        TryAssignDefaultSprites();
        ConfigureRequiredComponents();
        Rebuild();
    }

    private void Awake()
    {
        if (!Application.isPlaying)
        {
            return;
        }

        EnsureVisualRoot();
        ConfigureRequiredComponents();
        Rebuild();
    }

    private void OnEnable()
    {
        if (Application.isPlaying)
        {
            return;
        }

#if UNITY_EDITOR
        QueueEditorRebuild();
#endif
    }

    private void OnValidate()
    {
        width = Mathf.Max(2, width);
        TryResolveVisualRoot();
        TryAssignDefaultSprites();
        ClampSurfaceRanges();
        ClampEdgeSettings();
        ConfigureRequiredComponents();

        if (Application.isPlaying)
        {
            Rebuild();
            return;
        }

#if UNITY_EDITOR
        QueueEditorRebuild();
#endif
    }

    [ContextMenu("Rebuild Platform")]
    public void Rebuild()
    {
#if UNITY_EDITOR
        if (!Application.isPlaying && EditorUtility.IsPersistent(this))
        {
            return;
        }
#endif

        EnsureVisualRoot();
        ConfigureRequiredComponents();

        if (!HasRequiredSprites())
        {
            return;
        }

        RebuildVisualsAndCollider();
    }

    private bool HasRequiredSprites()
    {
        if (leftSprite == null || rightSprite == null)
        {
            return false;
        }

        return width <= 2 || middleSprite != null;
    }

    private void RebuildVisualsAndCollider()
    {
        ClearVisuals();

        var totalSurfaceWidth = GetSurfaceWidth(leftSprite, leftSurfaceStartX, leftSurfaceEndX) +
                                GetSurfaceWidth(rightSprite, rightSurfaceStartX, rightSurfaceEndX) +
                                Mathf.Max(0, width - 2) * GetSurfaceWidth(middleSprite, middleSurfaceStartX, middleSurfaceEndX);

        var surfaceCursor = -totalSurfaceWidth * 0.5f;
        surfaceCursor = CreateSegment("Left", leftSprite, leftSurfaceStartX, leftSurfaceEndX, surfaceCursor);

        var middleCount = Mathf.Max(0, width - 2);
        for (var i = 0; i < middleCount; i++)
        {
            surfaceCursor = CreateSegment($"Middle_{i + 1}", middleSprite, middleSurfaceStartX, middleSurfaceEndX, surfaceCursor);
        }

        CreateSegment("Right", rightSprite, rightSurfaceStartX, rightSurfaceEndX, surfaceCursor);
        UpdateEdgeCollider(totalSurfaceWidth);
    }

    private float CreateSegment(string segmentName, Sprite sprite, float surfaceStartX, float surfaceEndX, float surfaceCursor)
    {
        var segment = new GameObject(segmentName);
        var segmentTransform = segment.transform;
        segmentTransform.SetParent(visualRoot, false);

        var renderer = segment.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.sortingLayerName = sortingLayerName;
        renderer.sortingOrder = sortingOrder;

        var spriteWidth = sprite.bounds.size.x;
        var clampedSurfaceStart = Mathf.Clamp(surfaceStartX, 0f, spriteWidth);
        var clampedSurfaceEnd = Mathf.Clamp(surfaceEndX, clampedSurfaceStart, spriteWidth);
        if (Mathf.Approximately(clampedSurfaceStart, clampedSurfaceEnd))
        {
            clampedSurfaceEnd = spriteWidth;
        }

        var spriteLeft = surfaceCursor - clampedSurfaceStart;
        segmentTransform.localPosition = new Vector3(spriteLeft + spriteWidth * 0.5f, 0f, 0f);
        return surfaceCursor + (clampedSurfaceEnd - clampedSurfaceStart);
    }

    private float GetSurfaceWidth(Sprite sprite, float surfaceStartX, float surfaceEndX)
    {
        if (sprite == null)
        {
            return 0f;
        }

        var spriteWidth = sprite.bounds.size.x;
        var clampedSurfaceStart = Mathf.Clamp(surfaceStartX, 0f, spriteWidth);
        var clampedSurfaceEnd = Mathf.Clamp(surfaceEndX, clampedSurfaceStart, spriteWidth);
        return Mathf.Approximately(clampedSurfaceStart, clampedSurfaceEnd)
            ? spriteWidth
            : clampedSurfaceEnd - clampedSurfaceStart;
    }

    private void UpdateEdgeCollider(float totalSurfaceWidth)
    {
        var edgeCollider = GetComponent<EdgeCollider2D>();
        edgeCollider.usedByEffector = true;
        var halfWidth = totalSurfaceWidth * 0.5f;
        var clampedBevelWidth = Mathf.Min(edgeBevelWidth, halfWidth);

        if (clampedBevelWidth <= 0f || edgeBevelDrop <= 0f)
        {
            edgeCollider.points = new[]
            {
                new Vector2(-halfWidth, surfaceY),
                new Vector2(halfWidth, surfaceY)
            };
            return;
        }

        edgeCollider.points = new[]
        {
            new Vector2(-halfWidth, surfaceY - edgeBevelDrop),
            new Vector2(-halfWidth + clampedBevelWidth, surfaceY),
            new Vector2(halfWidth - clampedBevelWidth, surfaceY),
            new Vector2(halfWidth, surfaceY - edgeBevelDrop)
        };
    }

    private void ConfigureRequiredComponents()
    {
        var rigidbody2D = GetComponent<Rigidbody2D>();
        rigidbody2D.bodyType = RigidbodyType2D.Kinematic;
        rigidbody2D.gravityScale = 0f;

        var platformEffector = GetComponent<PlatformEffector2D>();
        platformEffector.useOneWay = true;
        platformEffector.useOneWayGrouping = false;
        platformEffector.surfaceArc = 150f;
        platformEffector.useSideFriction = false;
        platformEffector.useSideBounce = false;
        platformEffector.sideArc = 1f;

        var edgeCollider = GetComponent<EdgeCollider2D>();
        edgeCollider.usedByEffector = true;
    }

    private void ClampSurfaceRanges()
    {
        leftSurfaceEndX = Mathf.Max(leftSurfaceStartX, leftSurfaceEndX);
        middleSurfaceEndX = Mathf.Max(middleSurfaceStartX, middleSurfaceEndX);
        rightSurfaceEndX = Mathf.Max(rightSurfaceStartX, rightSurfaceEndX);
    }

    private void ClampEdgeSettings()
    {
        edgeBevelWidth = Mathf.Max(0f, edgeBevelWidth);
        edgeBevelDrop = Mathf.Max(0f, edgeBevelDrop);
    }

    private void ClearVisuals()
    {
        if (visualRoot == null)
        {
            return;
        }

        for (var i = visualRoot.childCount - 1; i >= 0; i--)
        {
            var child = visualRoot.GetChild(i).gameObject;
            if (Application.isPlaying)
            {
                Destroy(child);
            }
            else
            {
                DestroyImmediate(child);
            }
        }
    }

    private void EnsureVisualRoot()
    {
        if (visualRoot != null)
        {
            return;
        }

        if (TryResolveVisualRoot())
        {
            return;
        }

        var root = new GameObject(VisualRootName);
        visualRoot = root.transform;
        visualRoot.SetParent(transform, false);
    }

    private bool TryResolveVisualRoot()
    {
        if (visualRoot != null)
        {
            return true;
        }

        var existingRoot = transform.Find(VisualRootName);
        if (existingRoot == null)
        {
            return false;
        }

        visualRoot = existingRoot;
        return true;
    }

    private void TryAssignDefaultSprites()
    {
#if UNITY_EDITOR
        leftSprite ??= AssetDatabase.LoadAssetAtPath<Sprite>(LeftSpritePath);
        middleSprite ??= AssetDatabase.LoadAssetAtPath<Sprite>(MiddleSpritePath);
        rightSprite ??= AssetDatabase.LoadAssetAtPath<Sprite>(RightSpritePath);
#endif
    }

#if UNITY_EDITOR
    private void QueueEditorRebuild()
    {
        if (editorRebuildQueued || EditorUtility.IsPersistent(this))
        {
            return;
        }

        editorRebuildQueued = true;
        EditorApplication.delayCall += PerformQueuedEditorRebuild;
    }

    private void PerformQueuedEditorRebuild()
    {
        EditorApplication.delayCall -= PerformQueuedEditorRebuild;
        editorRebuildQueued = false;

        if (this == null || Application.isPlaying || EditorUtility.IsPersistent(this))
        {
            return;
        }

        EnsureVisualRoot();
        Rebuild();
    }
#endif
}
