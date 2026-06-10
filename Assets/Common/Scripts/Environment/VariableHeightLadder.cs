using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif

[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider2D), typeof(ClimbableZone))]
public sealed class VariableHeightLadder : MonoBehaviour
{
    private const string VisualRootName = "VisualRoot";

    [SerializeField, Min(2)] private int height = 2;
    [SerializeField] private Transform visualRoot;
    [SerializeField] private Sprite bottomSprite;
    [SerializeField] private Sprite middleSprite;
    [SerializeField] private Sprite topSprite;
    [SerializeField, Min(0.1f)] private float climbZoneWidth = 1f;
    [SerializeField] private Vector2 climbZoneOffset;
    [SerializeField, Min(0f)] private float extraClimbZoneHeight;
    [SerializeField] private string sortingLayerName = "Default";
    [SerializeField] private int sortingOrder;

#if UNITY_EDITOR
    [System.NonSerialized] private bool editorRebuildQueued;
#endif

    public int Height
    {
        get => height;
        set
        {
            height = Mathf.Max(2, value);
            Rebuild();
        }
    }

    private void Reset()
    {
        height = Mathf.Max(2, height);
        EnsureVisualRoot();
        TryAssignDefaultSprites();
        Rebuild();
    }

    private void Awake()
    {
        if (!Application.isPlaying)
        {
            return;
        }

        EnsureVisualRoot();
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
        height = Mathf.Max(2, height);
        TryResolveVisualRoot();
        TryAssignDefaultSprites();

        if (Application.isPlaying)
        {
            Rebuild();
            return;
        }

#if UNITY_EDITOR
        QueueEditorRebuild();
#endif
    }

    [ContextMenu("Rebuild Ladder")]
    public void Rebuild()
    {
#if UNITY_EDITOR
        if (!Application.isPlaying && EditorUtility.IsPersistent(this))
        {
            return;
        }
#endif

        EnsureVisualRoot();

        if (!HasRequiredSprites())
        {
            return;
        }

        var totalVisualHeight = RebuildVisuals();
        UpdateClimbZone(totalVisualHeight);
    }

    private bool HasRequiredSprites()
    {
        if (bottomSprite == null || topSprite == null)
        {
            return false;
        }

        return height <= 2 || middleSprite != null;
    }

    private float RebuildVisuals()
    {
        ClearVisuals();

        var currentY = 0f;
        currentY += CreateSegment("Bottom", bottomSprite, currentY);

        var middleCount = Mathf.Max(0, height - 2);
        for (var i = 0; i < middleCount; i++)
        {
            currentY += CreateSegment($"Middle_{i + 1}", middleSprite, currentY);
        }

        currentY += CreateSegment("Top", topSprite, currentY);
        return currentY;
    }

    private float CreateSegment(string segmentName, Sprite sprite, float startY)
    {
        var segment = new GameObject(segmentName);
        var segmentTransform = segment.transform;
        segmentTransform.SetParent(visualRoot, false);

        var renderer = segment.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.sortingLayerName = sortingLayerName;
        renderer.sortingOrder = sortingOrder;

        var segmentHeight = sprite.bounds.size.y;
        segmentTransform.localPosition = new Vector3(0f, startY + segmentHeight * 0.5f, 0f);
        return segmentHeight;
    }

    private void UpdateClimbZone(float totalVisualHeight)
    {
        var collider = GetComponent<BoxCollider2D>();
        collider.isTrigger = true;

        var visualHeightScale = visualRoot != null ? Mathf.Abs(visualRoot.localScale.y) : 1f;
        var scaledVisualHeight = totalVisualHeight * visualHeightScale;
        var colliderHeight = scaledVisualHeight + extraClimbZoneHeight;
        collider.size = new Vector2(climbZoneWidth, colliderHeight);
        collider.offset = climbZoneOffset + new Vector2(0f, colliderHeight * 0.5f);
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
        bottomSprite ??= AssetDatabase.LoadAssetAtPath<Sprite>(
            "Assets/Images/Environment/Ladders/Sliced/ladder_bottom.png");
        middleSprite ??= AssetDatabase.LoadAssetAtPath<Sprite>(
            "Assets/Images/Environment/Ladders/Sliced/ladder_middle.png");
        topSprite ??= AssetDatabase.LoadAssetAtPath<Sprite>(
            "Assets/Images/Environment/Ladders/Sliced/ladder_top.png");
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
