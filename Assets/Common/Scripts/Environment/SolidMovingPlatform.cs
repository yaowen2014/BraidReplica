using System;
using UnityEngine;

#if UNITY_EDITOR
using System.Linq;
using UnityEditor;
#endif

[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider2D), typeof(Rigidbody2D), typeof(SolidObstacleMarker))]
public sealed class SolidMovingPlatform : MonoBehaviour, IMovingSupportSurface2D, IRewindable
{
    public enum MovementAxis
    {
        Horizontal = 0,
        Vertical = 1
    }

    public enum HorizontalDirection
    {
        Left = -1,
        Right = 1
    }

    public enum VerticalDirection
    {
        Down = -1,
        Up = 1
    }

    public enum MovementDirection
    {
        Left = 0,
        Right = 1,
        Down = 2,
        Up = 3
    }

    private struct Snapshot
    {
        public Vector2 Position;
        public MovementDirection CurrentDirection;
        public Vector2 CurrentVelocity;
        public Vector2 BodyLinearVelocity;
        public float BodyAngularVelocity;
        public bool IsMoving;
        public bool BodySimulated;
        public bool ColliderEnabled;
    }

    private const float ObstacleCastPadding = 0.01f;
    private const string LegacyVisualName = "Visual";
    private const string HorizontalVisualRootName = "HorizontalVisualRoot";
    private const float TopRowEndCapOffset = 0.02f;
    private const float BottomRowEndCapOffset = -0.01f;
    private const float TopRowMiddleStartOffset = 0.825f;
    private const float BottomRowMiddleStartOffset = 0.925f;

#if UNITY_EDITOR
    private const string HorizontalAtlasPath = "Assets/Images/Environment/SolidMovingPlatform/SolidMovingPlatformSprite.png";
    private const string HorizontalTopLeftSpriteName = "SolidMovingPlatform_HorizontalTop_Left";
    private const string HorizontalTopMiddleSpriteName = "SolidMovingPlatform_HorizontalTop_Middle";
    private const string HorizontalTopRightSpriteName = "SolidMovingPlatform_HorizontalTop_Right";
    private const string HorizontalBottomLeftSpriteName = "SolidMovingPlatform_HorizontalBottom_Left";
    private const string HorizontalBottomMiddleSpriteName = "SolidMovingPlatform_HorizontalBottom_Middle";
    private const string HorizontalBottomRightSpriteName = "SolidMovingPlatform_HorizontalBottom_Right";
#endif

    [SerializeField] private MovementAxis movementAxis = MovementAxis.Horizontal;
    [SerializeField] private HorizontalDirection defaultHorizontalDirection = HorizontalDirection.Right;
    [SerializeField] private VerticalDirection defaultVerticalDirection = VerticalDirection.Up;
    [SerializeField, Min(0f)] private float moveSpeed = 2.5f;

    [Header("Horizontal Visuals")]
    [SerializeField, Min(0.01f)] private float horizontalMiddleWidth = 3.12f;
    [SerializeField, Min(0.01f)] private float horizontalColliderHeight = 0.5f;
    [SerializeField] private float horizontalTopRowY = 0.08f;
    [SerializeField] private float horizontalBottomRowY = -0.14f;
    [SerializeField] private Transform horizontalVisualRoot;
    [SerializeField] private SpriteRenderer legacyVisualRenderer;
    [SerializeField] private Sprite horizontalTopLeftSprite;
    [SerializeField] private Sprite horizontalTopMiddleSprite;
    [SerializeField] private Sprite horizontalTopRightSprite;
    [SerializeField] private Sprite horizontalBottomLeftSprite;
    [SerializeField] private Sprite horizontalBottomMiddleSprite;
    [SerializeField] private Sprite horizontalBottomRightSprite;

    private RewindBuffer<Snapshot> buffer;
    private Rigidbody2D body;
    private BoxCollider2D bodyCollider;
    private readonly RaycastHit2D[] obstacleHits = new RaycastHit2D[8];
    private bool referencesInitialized;
    private bool isMoving;
    private bool registeredWithManager;
    private bool rewindEndSimulatedState;
    private MovementDirection currentDirection;
    private Vector2 currentVelocity;

#if UNITY_EDITOR
    [NonSerialized] private bool editorRebuildQueued;
#endif

    public bool IsActiveSupportSurface => enabled && isActiveAndEnabled && bodyCollider != null && bodyCollider.enabled;
    public Vector2 CurrentVelocity => IsActiveSupportSurface ? currentVelocity : Vector2.zero;
    public MovementAxis Axis => movementAxis;
    public float MoveSpeed => moveSpeed;
    public bool IsMoving => isMoving;
    public HorizontalDirection DefaultHorizontalDirection => defaultHorizontalDirection;
    public VerticalDirection DefaultVerticalDirection => defaultVerticalDirection;
    public MovementDirection CurrentDirection => currentDirection;

    private void Awake()
    {
        TryInitializeRewind();
        EnsureReferences();
        RebuildVisuals();
        ResetToDefaultDirectionAndStart();
        SyncIgnoreTimeRewindBinding();
    }

    private void OnEnable()
    {
        TryInitializeRewind();
        RebuildVisuals();
        ResetToDefaultDirectionAndStart();
        SyncIgnoreTimeRewindBinding();
    }

    private void OnDisable()
    {
        if (registeredWithManager && TimeRewindManager.Instance != null)
        {
            TimeRewindManager.Instance.Unregister(this);
        }

        registeredWithManager = false;
    }

    private void Reset()
    {
        EnsureReferences();
        horizontalColliderHeight = bodyCollider != null ? bodyCollider.size.y : horizontalColliderHeight;
        TryResolveVisualReferences();
        TryAssignDefaultHorizontalSprites();
        RebuildVisuals();
        ResetToDefaultDirectionAndStart();
        SyncIgnoreTimeRewindBinding();
    }

    private void FixedUpdate()
    {
        TryInitializeRewind();
        EnsureReferences();
        var manager = TimeRewindManager.Instance;
        if (manager != null && !manager.ShouldAdvanceWorldSimulation(this))
        {
            ApplyTimeControlPauseState();
            return;
        }

        if (body != null && !body.simulated && rewindEndSimulatedState)
        {
            body.simulated = true;
        }

        if (!isMoving || body == null)
        {
            ApplyBodyStopState();
            return;
        }

        MoveInCurrentDirection();
    }

    public void SetDirection(MovementDirection direction)
    {
        EnsureReferences();
        currentDirection = NormalizeDirection(direction);
        isMoving = true;
    }

    public void ReverseDirection()
    {
        SetDirection(GetOppositeDirection(currentDirection));
    }

    [ContextMenu("Rebuild Visuals")]
    public void RebuildVisuals()
    {
        EnsureReferences();
        TryResolveVisualReferences();
        TryAssignDefaultHorizontalSprites();

#if UNITY_EDITOR
        if (!Application.isPlaying && !CanEditVisualHierarchyInEditor())
        {
            return;
        }
#endif

        if (movementAxis == MovementAxis.Horizontal && HasHorizontalSpritesConfigured())
        {
            EnsureHorizontalVisualRoot();
            RebuildHorizontalVisuals();
        }

        ApplyVisualMode();
    }

    private void EnsureReferences()
    {
        if (referencesInitialized)
        {
            return;
        }

        body = GetComponent<Rigidbody2D>();
        bodyCollider = GetComponent<BoxCollider2D>();
        if (body != null)
        {
            rewindEndSimulatedState = body.simulated;
        }

        referencesInitialized = true;
    }

    private void ResetToDefaultDirectionAndStart()
    {
        EnsureReferences();
        currentDirection = GetConfiguredDefaultDirection();
        isMoving = true;
        currentVelocity = Vector2.zero;
    }

    private void ApplyStoppedState()
    {
        isMoving = false;
        currentVelocity = Vector2.zero;
        ApplyBodyStopState();
    }

    private void ApplyBodyStopState()
    {
        if (body != null)
        {
            body.linearVelocity = Vector2.zero;
            body.angularVelocity = 0f;
        }
    }

    private void MoveInCurrentDirection()
    {
        var direction = GetDirectionVector(currentDirection);
        var stepDistance = moveSpeed * Time.fixedDeltaTime;
        if (stepDistance <= 0f)
        {
            ApplyStoppedState();
            return;
        }

        var moveDistance = GetAvailableMoveDistance(direction, stepDistance);
        var currentPosition = body.position;
        var nextPosition = currentPosition + direction * moveDistance;
        currentVelocity = (nextPosition - currentPosition) / Time.fixedDeltaTime;
        body.MovePosition(nextPosition);

        if (moveDistance < stepDistance - 0.0001f)
        {
            ApplyStoppedState();
        }
    }

    private float GetAvailableMoveDistance(Vector2 direction, float requestedDistance)
    {
        if (bodyCollider == null)
        {
            return 0f;
        }

        var filter = new ContactFilter2D
        {
            useTriggers = false
        };

        var hitCount = bodyCollider.Cast(direction, filter, obstacleHits, requestedDistance + ObstacleCastPadding);
        var nearestDistance = requestedDistance;
        for (var i = 0; i < hitCount; i++)
        {
            var hit = obstacleHits[i];
            if (!IsBlockingObstacle(hit.collider))
            {
                continue;
            }

            nearestDistance = Mathf.Min(nearestDistance, Mathf.Max(0f, hit.distance - ObstacleCastPadding));
        }

        return nearestDistance;
    }

    private bool IsBlockingObstacle(Collider2D hitCollider)
    {
        if (hitCollider == null)
        {
            return false;
        }

        if (hitCollider.transform == transform || hitCollider.transform.IsChildOf(transform))
        {
            return false;
        }

        return hitCollider.GetComponentInParent<SolidObstacleMarker>() != null;
    }

    private MovementDirection NormalizeDirection(MovementDirection direction)
    {
        return movementAxis == MovementAxis.Horizontal
            ? (direction == MovementDirection.Left ? MovementDirection.Left : MovementDirection.Right)
            : (direction == MovementDirection.Down ? MovementDirection.Down : MovementDirection.Up);
    }

    private MovementDirection GetConfiguredDefaultDirection()
    {
        return movementAxis == MovementAxis.Horizontal
            ? (defaultHorizontalDirection == HorizontalDirection.Left ? MovementDirection.Left : MovementDirection.Right)
            : (defaultVerticalDirection == VerticalDirection.Down ? MovementDirection.Down : MovementDirection.Up);
    }

    public void CaptureSnapshot()
    {
        TryInitializeRewind();
        EnsureReferences();
        if (buffer == null)
        {
            return;
        }

        buffer.Push(new Snapshot
        {
            Position = body != null ? body.position : (Vector2)transform.position,
            CurrentDirection = currentDirection,
            CurrentVelocity = currentVelocity,
            BodyLinearVelocity = body != null ? body.linearVelocity : Vector2.zero,
            BodyAngularVelocity = body != null ? body.angularVelocity : 0f,
            IsMoving = isMoving,
            BodySimulated = body != null && body.simulated,
            ColliderEnabled = bodyCollider != null && bodyCollider.enabled
        });
    }

    public void StepBackward()
    {
        EnsureReferences();
        if (buffer == null || !buffer.TryStepBackward(out var snapshot))
        {
            return;
        }

        ApplySnapshot(snapshot);
    }

    public void StepForward()
    {
        EnsureReferences();
        if (buffer == null || !buffer.TryStepForward(out var snapshot))
        {
            return;
        }

        ApplySnapshot(snapshot);
    }

    public void OnRewindStart()
    {
        EnsureReferences();
        ApplyTimeControlPauseState();
    }

    public void OnRewindEnd()
    {
        EnsureReferences();
        var manager = TimeRewindManager.Instance;
        if (body != null)
        {
            body.simulated = rewindEndSimulatedState &&
                bodyCollider != null &&
                bodyCollider.enabled &&
                (manager == null || manager.ShouldAdvanceWorldSimulation(this));
        }

        if (!isMoving)
        {
            ApplyBodyStopState();
        }
    }

    private void ApplySnapshot(in Snapshot snapshot)
    {
        var targetPosition = snapshot.Position;
        transform.position = targetPosition;
        currentDirection = NormalizeDirection(snapshot.CurrentDirection);
        currentVelocity = snapshot.CurrentVelocity;
        isMoving = snapshot.IsMoving;
        rewindEndSimulatedState = snapshot.BodySimulated;

        if (body != null)
        {
            body.position = targetPosition;
            body.linearVelocity = snapshot.BodyLinearVelocity;
            body.angularVelocity = snapshot.BodyAngularVelocity;
            body.simulated = false;
        }

        if (bodyCollider != null)
        {
            bodyCollider.enabled = snapshot.ColliderEnabled;
        }
    }

    private void ApplyTimeControlPauseState()
    {
        if (body == null)
        {
            return;
        }

        body.linearVelocity = Vector2.zero;
        body.angularVelocity = 0f;
        body.simulated = false;
    }

    private void EnsureBuffer()
    {
        if (buffer != null)
        {
            return;
        }

        var manager = TimeRewindManager.Instance;
        if (manager != null)
        {
            buffer = new RewindBuffer<Snapshot>(manager.BufferCapacity);
        }
    }

    private void TryInitializeRewind()
    {
        var manager = TimeRewindManager.Instance;
        if (manager == null)
        {
            return;
        }

        if (!registeredWithManager)
        {
            manager.Register(this);
            registeredWithManager = true;
        }

        EnsureBuffer();
    }

    private void SyncIgnoreTimeRewindBinding()
    {
        IgnoreTimeRewindInheritanceUtility.ApplyForMovingPlatform(this);
    }

    private void TryResolveVisualReferences()
    {
        if (legacyVisualRenderer == null)
        {
            var legacyVisual = transform.Find(LegacyVisualName);
            if (legacyVisual != null)
            {
                legacyVisualRenderer = legacyVisual.GetComponent<SpriteRenderer>();
            }
        }

        if (horizontalVisualRoot == null)
        {
            var existingRoot = transform.Find(HorizontalVisualRootName);
            if (existingRoot != null)
            {
                horizontalVisualRoot = existingRoot;
            }
        }
    }

    private void EnsureHorizontalVisualRoot()
    {
        if (horizontalVisualRoot != null)
        {
            return;
        }

        var root = new GameObject(HorizontalVisualRootName);
        horizontalVisualRoot = root.transform;
        horizontalVisualRoot.SetParent(transform, false);
    }

    private bool HasHorizontalSpritesConfigured()
    {
        return horizontalTopLeftSprite != null &&
               horizontalTopMiddleSprite != null &&
               horizontalTopRightSprite != null &&
               horizontalBottomLeftSprite != null &&
               horizontalBottomMiddleSprite != null &&
               horizontalBottomRightSprite != null;
    }

    private void RebuildHorizontalVisuals()
    {
        if (horizontalVisualRoot == null)
        {
            return;
        }

        if (!HasHorizontalSpritesConfigured())
        {
            ClearHorizontalVisuals();
            return;
        }

        ClearHorizontalVisuals();

        var targetMiddleWidth = GetResolvedHorizontalMiddleWidth();
        var sharedMiddleCount = GetSharedMiddleSegmentCount(targetMiddleWidth);

        BuildHorizontalRow(
            "TopRow",
            horizontalTopRowY,
            horizontalTopLeftSprite,
            horizontalTopMiddleSprite,
            horizontalTopRightSprite,
            sharedMiddleCount,
            targetMiddleWidth);
        BuildHorizontalRow(
            "BottomRow",
            horizontalBottomRowY,
            horizontalBottomLeftSprite,
            horizontalBottomMiddleSprite,
            horizontalBottomRightSprite,
            sharedMiddleCount,
            targetMiddleWidth);

        UpdateHorizontalColliderFromVisualBounds();
    }

    private void BuildHorizontalRow(
        string rowName,
        float rowY,
        Sprite leftSprite,
        Sprite middleSprite,
        Sprite rightSprite,
        int middleCount,
        float targetMiddleWidth)
    {
        var row = new GameObject(rowName);
        var rowTransform = row.transform;
        rowTransform.SetParent(horizontalVisualRoot, false);
        rowTransform.localPosition = new Vector3(0f, rowY, 0f);

        var middleWidth = middleSprite.bounds.size.x;
        var isTopRow = rowName == "TopRow";
        var leftCenterX = GetHorizontalLeftSegmentCenterX(isTopRow, targetMiddleWidth);
        var middleStartX = GetHorizontalFirstMiddleCenterX(isTopRow, targetMiddleWidth);
        var rightCenterX = GetHorizontalRightSegmentCenterX(isTopRow, targetMiddleWidth);

        CreateSegmentRenderer(rowTransform, "Left", leftSprite, leftCenterX);

        var overlapWidth = middleCount > 1
            ? (middleCount * middleWidth - targetMiddleWidth) / (middleCount - 1)
            : 0f;
        var middleStep = middleWidth - overlapWidth;
        for (var i = 0; i < middleCount; i++)
        {
            CreateSegmentRenderer(
                rowTransform,
                $"Middle_{i + 1}",
                middleSprite,
                middleStartX + i * middleStep);
        }

        CreateSegmentRenderer(rowTransform, "Right", rightSprite, rightCenterX);
    }

    private void CreateSegmentRenderer(Transform parent, string segmentName, Sprite sprite, float localX)
    {
        var segment = new GameObject(segmentName);
        var segmentTransform = segment.transform;
        segmentTransform.SetParent(parent, false);
        segmentTransform.localPosition = new Vector3(localX, 0f, 0f);

        var renderer = segment.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        ApplySorting(renderer);
    }

    private float GetHorizontalLeftSegmentCenterX(bool isTopRow, float targetMiddleWidth)
    {
        var endCapOffset = isTopRow ? TopRowEndCapOffset : BottomRowEndCapOffset;
        return -(targetMiddleWidth * 0.5f + endCapOffset);
    }

    private float GetHorizontalRightSegmentCenterX(bool isTopRow, float targetMiddleWidth)
    {
        return -GetHorizontalLeftSegmentCenterX(isTopRow, targetMiddleWidth);
    }

    private float GetHorizontalFirstMiddleCenterX(bool isTopRow, float targetMiddleWidth)
    {
        var startOffset = isTopRow ? TopRowMiddleStartOffset : BottomRowMiddleStartOffset;
        return -targetMiddleWidth * 0.5f + startOffset;
    }

    private void UpdateHorizontalColliderFromVisualBounds()
    {
        if (bodyCollider == null)
        {
            return;
        }

        if (!TryGetHorizontalVisualBounds(out var minX, out var maxX))
        {
            bodyCollider.size = new Vector2(0.01f, Mathf.Max(0.01f, horizontalColliderHeight));
            bodyCollider.offset = new Vector2(0f, bodyCollider.offset.y);
            return;
        }

        bodyCollider.size = new Vector2(
            Mathf.Max(0.01f, maxX - minX),
            Mathf.Max(0.01f, horizontalColliderHeight));
        bodyCollider.offset = new Vector2((minX + maxX) * 0.5f, bodyCollider.offset.y);
    }

    private bool TryGetHorizontalVisualBounds(out float minX, out float maxX)
    {
        minX = 0f;
        maxX = 0f;

        if (horizontalVisualRoot == null)
        {
            return false;
        }

        var renderers = horizontalVisualRoot.GetComponentsInChildren<SpriteRenderer>(true);
        if (renderers == null || renderers.Length == 0)
        {
            return false;
        }

        var foundRenderer = false;
        foreach (var renderer in renderers)
        {
            if (renderer == null || renderer.sprite == null)
            {
                continue;
            }

            var bounds = renderer.bounds;
            var corners = new[]
            {
                new Vector3(bounds.min.x, bounds.min.y, bounds.center.z),
                new Vector3(bounds.min.x, bounds.max.y, bounds.center.z),
                new Vector3(bounds.max.x, bounds.min.y, bounds.center.z),
                new Vector3(bounds.max.x, bounds.max.y, bounds.center.z)
            };

            foreach (var corner in corners)
            {
                var localCorner = transform.InverseTransformPoint(corner);
                if (!foundRenderer)
                {
                    minX = localCorner.x;
                    maxX = localCorner.x;
                    foundRenderer = true;
                    continue;
                }

                minX = Mathf.Min(minX, localCorner.x);
                maxX = Mathf.Max(maxX, localCorner.x);
            }
        }

        return foundRenderer;
    }

    private float GetResolvedHorizontalMiddleWidth()
    {
        var topMiddleWidth = horizontalTopMiddleSprite != null ? horizontalTopMiddleSprite.bounds.size.x : 0f;
        var bottomMiddleWidth = horizontalBottomMiddleSprite != null ? horizontalBottomMiddleSprite.bounds.size.x : 0f;
        return Mathf.Max(horizontalMiddleWidth, topMiddleWidth, bottomMiddleWidth, 0.01f);
    }

    private int GetSharedMiddleSegmentCount(float targetMiddleWidth)
    {
        var smallestMiddleWidth = Mathf.Min(
            horizontalTopMiddleSprite.bounds.size.x,
            horizontalBottomMiddleSprite.bounds.size.x);
        return Mathf.Max(1, Mathf.CeilToInt(targetMiddleWidth / Mathf.Max(0.01f, smallestMiddleWidth)));
    }

    private void ClearHorizontalVisuals()
    {
        if (horizontalVisualRoot == null)
        {
            return;
        }

        for (var i = horizontalVisualRoot.childCount - 1; i >= 0; i--)
        {
            var child = horizontalVisualRoot.GetChild(i).gameObject;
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

    private void ApplyVisualMode()
    {
        var useHorizontalVisuals = movementAxis == MovementAxis.Horizontal && HasHorizontalSpritesConfigured();
        if (legacyVisualRenderer != null)
        {
            legacyVisualRenderer.enabled = !useHorizontalVisuals;
        }

        if (horizontalVisualRoot != null)
        {
            horizontalVisualRoot.gameObject.SetActive(useHorizontalVisuals);
        }
    }

    private void ApplySorting(SpriteRenderer renderer)
    {
        if (renderer == null)
        {
            return;
        }

        if (legacyVisualRenderer != null)
        {
            renderer.sortingLayerID = legacyVisualRenderer.sortingLayerID;
            renderer.sortingOrder = legacyVisualRenderer.sortingOrder;
        }
        else
        {
            renderer.sortingLayerName = "Default";
            renderer.sortingOrder = 0;
        }
    }

    private static MovementDirection GetOppositeDirection(MovementDirection direction)
    {
        return direction switch
        {
            MovementDirection.Left => MovementDirection.Right,
            MovementDirection.Right => MovementDirection.Left,
            MovementDirection.Down => MovementDirection.Up,
            _ => MovementDirection.Down
        };
    }

    private static Vector2 GetDirectionVector(MovementDirection direction)
    {
        return direction switch
        {
            MovementDirection.Left => Vector2.left,
            MovementDirection.Right => Vector2.right,
            MovementDirection.Down => Vector2.down,
            _ => Vector2.up
        };
    }

    private void OnValidate()
    {
        moveSpeed = Mathf.Max(0f, moveSpeed);
        horizontalMiddleWidth = Mathf.Max(0.01f, horizontalMiddleWidth);
        horizontalColliderHeight = Mathf.Max(0.01f, horizontalColliderHeight);
        TryResolveVisualReferences();
        TryAssignDefaultHorizontalSprites();
        SyncIgnoreTimeRewindBinding();

        if (referencesInitialized)
        {
            currentDirection = NormalizeDirection(currentDirection);
        }

        if (Application.isPlaying)
        {
            RebuildVisuals();
            return;
        }

#if UNITY_EDITOR
        if (CanEditVisualHierarchyInEditor())
        {
            QueueEditorRebuild();
        }
#endif
    }

    private void TryAssignDefaultHorizontalSprites()
    {
#if UNITY_EDITOR
        var sprites = AssetDatabase.LoadAllAssetRepresentationsAtPath(HorizontalAtlasPath)
            .OfType<Sprite>()
            .ToDictionary(sprite => sprite.name, sprite => sprite);

        if (sprites.Count == 0)
        {
            return;
        }

        horizontalTopLeftSprite = horizontalTopLeftSprite != null
            ? horizontalTopLeftSprite
            : GetSpriteByName(sprites, HorizontalTopLeftSpriteName);
        horizontalTopMiddleSprite = horizontalTopMiddleSprite != null
            ? horizontalTopMiddleSprite
            : GetSpriteByName(sprites, HorizontalTopMiddleSpriteName);
        horizontalTopRightSprite = horizontalTopRightSprite != null
            ? horizontalTopRightSprite
            : GetSpriteByName(sprites, HorizontalTopRightSpriteName);
        horizontalBottomLeftSprite = horizontalBottomLeftSprite != null
            ? horizontalBottomLeftSprite
            : GetSpriteByName(sprites, HorizontalBottomLeftSpriteName);
        horizontalBottomMiddleSprite = horizontalBottomMiddleSprite != null
            ? horizontalBottomMiddleSprite
            : GetSpriteByName(sprites, HorizontalBottomMiddleSpriteName);
        horizontalBottomRightSprite = horizontalBottomRightSprite != null
            ? horizontalBottomRightSprite
            : GetSpriteByName(sprites, HorizontalBottomRightSpriteName);
#endif
    }

#if UNITY_EDITOR
    private static Sprite GetSpriteByName(
        System.Collections.Generic.IReadOnlyDictionary<string, Sprite> sprites,
        string spriteName)
    {
        return sprites.TryGetValue(spriteName, out var sprite) ? sprite : null;
    }

    private bool CanEditVisualHierarchyInEditor()
    {
        return !EditorUtility.IsPersistent(this) && !EditorUtility.IsPersistent(gameObject);
    }

    private void QueueEditorRebuild()
    {
        if (editorRebuildQueued)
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

        if (this == null)
        {
            return;
        }

        if (!CanEditVisualHierarchyInEditor())
        {
            return;
        }

        RebuildVisuals();
        EditorUtility.SetDirty(this);
        EditorUtility.SetDirty(gameObject);
    }
#endif
}
