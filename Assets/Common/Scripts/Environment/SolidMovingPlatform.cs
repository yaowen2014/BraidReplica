using System;
using UnityEngine;

#if UNITY_EDITOR
using System.Linq;
using UnityEditor;
#endif

[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider2D), typeof(Rigidbody2D), typeof(SolidObstacleMarker))]
[SelectionBase]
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

    public enum VerticalHeightPreset
    {
        Short = 0,
        Normal = 1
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
    private sealed class SnapshotCodec : IRewindStateCodec<Snapshot>
    { public string CodecId=>"solid-moving-platform/v1"; public int Version=>1; public int KeyframeInterval=>300; public bool StatesEqual(in Snapshot a,in Snapshot b)=>a.Position==b.Position&&a.CurrentDirection==b.CurrentDirection&&a.CurrentVelocity==b.CurrentVelocity&&a.BodyLinearVelocity==b.BodyLinearVelocity&&a.BodyAngularVelocity==b.BodyAngularVelocity&&a.IsMoving==b.IsMoving&&a.BodySimulated==b.BodySimulated&&a.ColliderEnabled==b.ColliderEnabled; public void WriteKeyframe(in Snapshot a,in Snapshot b,RewindStateWriter w){W(in a,w);W(in b,w);} public void WriteDifference(in Snapshot a,in Snapshot b,RewindStateWriter w)=>WriteKeyframe(in a,in b,w); public void ApplyKeyframe(ref Snapshot s,ref RewindStateReader r,bool f){var a=R(ref r);var b=R(ref r);s=f?b:a;} public void ApplyDifference(ref Snapshot s,ref RewindStateReader r,bool f)=>ApplyKeyframe(ref s,ref r,f); private static void W(in Snapshot s,RewindStateWriter w){w.WriteVector2(s.Position);w.WriteInt32((int)s.CurrentDirection);w.WriteVector2(s.CurrentVelocity);w.WriteVector2(s.BodyLinearVelocity);w.WriteSingle(s.BodyAngularVelocity);w.WriteBool(s.IsMoving);w.WriteBool(s.BodySimulated);w.WriteBool(s.ColliderEnabled);} private static Snapshot R(ref RewindStateReader r)=>new(){Position=r.ReadVector2(),CurrentDirection=(MovementDirection)r.ReadInt32(),CurrentVelocity=r.ReadVector2(),BodyLinearVelocity=r.ReadVector2(),BodyAngularVelocity=r.ReadSingle(),IsMoving=r.ReadBool(),BodySimulated=r.ReadBool(),ColliderEnabled=r.ReadBool()}; }

    private struct VerticalVisualLayout
    {
        public readonly float MiddleCenterY;
        public readonly float BottomCenterY;
        public readonly float MetalStripCenterY;
        public readonly float MetalStripHeight;

        public VerticalVisualLayout(
            float middleCenterY,
            float bottomCenterY,
            float metalStripCenterY,
            float metalStripHeight)
        {
            MiddleCenterY = middleCenterY;
            BottomCenterY = bottomCenterY;
            MetalStripCenterY = metalStripCenterY;
            MetalStripHeight = metalStripHeight;
        }
    }

    private const float ObstacleCastPadding = 0.01f;
    private const string LegacyVisualName = "Visual";
    private const string HorizontalVisualRootName = "HorizontalVisualRoot";
    private const string VerticalVisualRootName = "VerticalVisualRoot";
    private const float TopRowEndCapOffset = 0.02f;
    private const float BottomRowEndCapOffset = -0.01f;
    private const float TopRowMiddleStartOffset = 0.825f;
    private const float BottomRowMiddleStartOffset = 0.925f;
    private const float VerticalMetalSortingOffset = -1f;

#if UNITY_EDITOR
    private const string HorizontalAtlasPath = "Assets/Images/Environment/SolidMovingPlatform/SolidMovingPlatformSprite.png";
    private const string HorizontalTopLeftSpriteName = "SolidMovingPlatform_HorizontalTop_Left";
    private const string HorizontalTopMiddleSpriteName = "SolidMovingPlatform_HorizontalTop_Middle";
    private const string HorizontalTopRightSpriteName = "SolidMovingPlatform_HorizontalTop_Right";
    private const string HorizontalBottomLeftSpriteName = "SolidMovingPlatform_HorizontalBottom_Left";
    private const string HorizontalBottomMiddleSpriteName = "SolidMovingPlatform_HorizontalBottom_Middle";
    private const string HorizontalBottomRightSpriteName = "SolidMovingPlatform_HorizontalBottom_Right";
    private const string VerticalTopLeftSpriteName = "SolidMovingPlatform_VerticalTop_Left";
    private const string VerticalTopRightSpriteName = "SolidMovingPlatform_VerticalTop_Right";
    private const string VerticalMiddleLeftSpriteName = "SolidMovingPlatform_VerticalMiddle_Left";
    private const string VerticalMiddleRightSpriteName = "SolidMovingPlatform_VerticalMiddle_Right";
    private const string VerticalBottomLeftSpriteName = "SolidMovingPlatform_VerticalBottom_Left";
    private const string VerticalBottomRightSpriteName = "SolidMovingPlatform_VerticalBottom_Right";
    private const string VerticalMetalMaskPath = "Assets/Images/Environment/SolidMovingPlatform/VerticalPlatformMetalMask.png";
    private const string VerticalMetalMaterialPath = "Assets/Common/Materials/Sprites/VerticalPlatformAgedMetal.mat";
#endif

    [SerializeField] private MovementAxis movementAxis = MovementAxis.Horizontal;
    [SerializeField, HideInInspector] private bool useVerticalVisualLayout;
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

    [Header("Vertical Visuals")]
    [SerializeField] private VerticalHeightPreset verticalHeightPreset = VerticalHeightPreset.Normal;
    [SerializeField, Min(0.01f)] private float verticalMiddleWidth = 0.76f;
    [SerializeField] private Transform verticalVisualRoot;
    [SerializeField] private Sprite verticalTopLeftSprite;
    [SerializeField] private Sprite verticalTopRightSprite;
    [SerializeField] private Sprite verticalMiddleLeftSprite;
    [SerializeField] private Sprite verticalMiddleRightSprite;
    [SerializeField] private Sprite verticalBottomLeftSprite;
    [SerializeField] private Sprite verticalBottomRightSprite;
    [SerializeField] private Sprite verticalMetalMaskSprite;
    [SerializeField] private Material verticalMetalMaterial;
    [SerializeField] private int verticalAppearanceSeed = 101;

    private RewindStateTimeline<Snapshot> history;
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
    public bool UsesVerticalVisualLayout => useVerticalVisualLayout;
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
        TryAssignDefaultVerticalAssets();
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
        TryAssignDefaultVerticalAssets();

#if UNITY_EDITOR
        if (!Application.isPlaying && !CanEditVisualHierarchyInEditor())
        {
            return;
        }
#endif

        if (useVerticalVisualLayout && HasVerticalSpritesConfigured())
        {
            EnsureVerticalVisualRoot();
            RebuildVerticalVisuals();
        }
        else if (HasHorizontalSpritesConfigured())
        {
            RemoveVerticalVisualRootForHorizontalLayout();
            EnsureHorizontalVisualRoot();
            RebuildHorizontalVisuals();
        }
        else if (!useVerticalVisualLayout)
        {
            RemoveVerticalVisualRootForHorizontalLayout();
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
        if (history == null)
        {
            return;
        }

        history.Capture(CreateSnapshot());
    }

    public void StepBackward()
    {
        EnsureReferences();
        var snapshot=CreateSnapshot(); if (history == null || !history.Restore(true,ref snapshot))
        {
            return;
        }

        ApplySnapshot(snapshot);
    }

    public void StepForward()
    {
        EnsureReferences();
        var snapshot=CreateSnapshot(); if (history == null || !history.Restore(false,ref snapshot))
        {
            return;
        }

        ApplySnapshot(snapshot);
    }

    public void OnRewindStart()
    {
        history?.BeginRestore(TimeRewindManager.Instance != null ? TimeRewindManager.Instance.CurrentTimelineFrameId : -1);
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

    private Snapshot CreateSnapshot()=>new(){Position=body!=null?body.position:(Vector2)transform.position,CurrentDirection=currentDirection,CurrentVelocity=currentVelocity,BodyLinearVelocity=body!=null?body.linearVelocity:Vector2.zero,BodyAngularVelocity=body!=null?body.angularVelocity:0f,IsMoving=isMoving,BodySimulated=body!=null&&body.simulated,ColliderEnabled=bodyCollider!=null&&bodyCollider.enabled};
    private void EnsureBuffer()
    {
        if (history != null)
        {
            return;
        }

        var manager = TimeRewindManager.Instance;
        if (manager != null)
        {
            history = new RewindStateTimeline<Snapshot>(this, manager.HistoryStore, new SnapshotCodec());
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

        if (verticalVisualRoot == null)
        {
            var existingRoot = transform.Find(VerticalVisualRootName);
            if (existingRoot != null)
            {
                verticalVisualRoot = existingRoot;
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

    private void EnsureVerticalVisualRoot()
    {
        if (verticalVisualRoot != null)
        {
            return;
        }

        var root = new GameObject(VerticalVisualRootName);
        verticalVisualRoot = root.transform;
        verticalVisualRoot.SetParent(transform, false);
    }

    private void RemoveVerticalVisualRootForHorizontalLayout()
    {
        if (verticalVisualRoot == null)
        {
            return;
        }

        var root = verticalVisualRoot.gameObject;
        verticalVisualRoot = null;
        if (Application.isPlaying)
        {
            Destroy(root);
        }
        else
        {
            DestroyImmediate(root);
        }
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

    private bool HasVerticalSpritesConfigured()
    {
        return verticalTopLeftSprite != null &&
               verticalTopRightSprite != null &&
               verticalBottomLeftSprite != null &&
               verticalBottomRightSprite != null &&
               verticalMetalMaskSprite != null &&
               verticalMetalMaterial != null &&
               (verticalHeightPreset == VerticalHeightPreset.Short ||
                (verticalMiddleLeftSprite != null && verticalMiddleRightSprite != null));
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

    private void RebuildVerticalVisuals()
    {
        if (verticalVisualRoot == null)
        {
            return;
        }

        if (!HasVerticalSpritesConfigured())
        {
            ClearVerticalVisuals();
            return;
        }

        ClearVerticalVisuals();

        var totalHeight = GetVerticalVisualHeight();
        var topCenterY = totalHeight * 0.5f - verticalTopLeftSprite.bounds.extents.y;
        var layout = GetVerticalVisualLayout();
        var leftX = -(verticalMiddleWidth * 0.5f + verticalTopLeftSprite.bounds.extents.x);
        var rightX = verticalMiddleWidth * 0.5f + verticalTopRightSprite.bounds.extents.x;

        CreateVerticalMetalStrip(layout.MetalStripCenterY, layout.MetalStripHeight);
        CreateVerticalSide("Left", leftX, topCenterY, layout.MiddleCenterY, layout.BottomCenterY,
            verticalTopLeftSprite, verticalMiddleLeftSprite, verticalBottomLeftSprite);
        CreateVerticalSide("Right", rightX, topCenterY, layout.MiddleCenterY, layout.BottomCenterY,
            verticalTopRightSprite, verticalMiddleRightSprite, verticalBottomRightSprite);

        UpdateVerticalColliderFromVisualBounds();
    }

    private VerticalVisualLayout GetVerticalVisualLayout()
    {
        return verticalHeightPreset == VerticalHeightPreset.Short
            ? new VerticalVisualLayout(
                middleCenterY: 0f,
                bottomCenterY: -0.007f,
                metalStripCenterY: 0.123f,
                metalStripHeight: 0.6f)
            : new VerticalVisualLayout(
                middleCenterY: 0.211f,
                bottomCenterY: -0.729f,
                metalStripCenterY: 0.212f,
                metalStripHeight: 2.23f);
    }

    private void CreateVerticalMetalStrip(float centerY, float height)
    {
        var strip = new GameObject("MetalStrip");
        var stripTransform = strip.transform;
        stripTransform.SetParent(verticalVisualRoot, false);
        stripTransform.localPosition = new Vector3(0f, centerY, 0f);

        var renderer = strip.AddComponent<SpriteRenderer>();
        renderer.sprite = verticalMetalMaskSprite;
        renderer.sharedMaterial = verticalMetalMaterial;
        renderer.drawMode = SpriteDrawMode.Tiled;
        renderer.size = new Vector2(verticalMiddleWidth, height);
        ApplySorting(renderer, VerticalMetalSortingOffset);

        var properties = new MaterialPropertyBlock();
        renderer.GetPropertyBlock(properties);
        properties.SetFloat("_WearSeed", verticalAppearanceSeed);
        properties.SetFloat("_StripHalfWidth", verticalMiddleWidth * 0.5f);
        properties.SetVector("_WearTiling", new Vector4(
            0.35f,
            0.35f,
            0f,
            0f));
        renderer.SetPropertyBlock(properties);
    }

    private void CreateVerticalSide(
        string sideName,
        float localX,
        float topCenterY,
        float middleCenterY,
        float bottomCenterY,
        Sprite topSprite,
        Sprite middleSprite,
        Sprite bottomSprite)
    {
        var side = new GameObject(sideName);
        var sideTransform = side.transform;
        sideTransform.SetParent(verticalVisualRoot, false);
        sideTransform.localPosition = new Vector3(localX, 0f, 0f);

        CreateVerticalSegmentRenderer(sideTransform, "Top", topSprite, topCenterY);
        if (verticalHeightPreset == VerticalHeightPreset.Normal)
        {
            CreateVerticalSegmentRenderer(sideTransform, "Middle", middleSprite, middleCenterY);
        }

        CreateVerticalSegmentRenderer(sideTransform, "Bottom", bottomSprite, bottomCenterY);
    }

    private void CreateVerticalSegmentRenderer(Transform parent, string segmentName, Sprite sprite, float localY)
    {
        var segment = new GameObject(segmentName);
        var segmentTransform = segment.transform;
        segmentTransform.SetParent(parent, false);
        segmentTransform.localPosition = new Vector3(0f, localY, 0f);

        var renderer = segment.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        ApplySorting(renderer);
    }

    private float GetVerticalVisualHeight()
    {
        var topHeight = Mathf.Max(verticalTopLeftSprite.bounds.size.y, verticalTopRightSprite.bounds.size.y);
        var bottomHeight = Mathf.Max(verticalBottomLeftSprite.bounds.size.y, verticalBottomRightSprite.bounds.size.y);
        if (verticalHeightPreset == VerticalHeightPreset.Short)
        {
            return topHeight + bottomHeight;
        }

        var middleHeight = Mathf.Max(verticalMiddleLeftSprite.bounds.size.y, verticalMiddleRightSprite.bounds.size.y);
        return topHeight + middleHeight + bottomHeight;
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

    private void UpdateVerticalColliderFromVisualBounds()
    {
        if (bodyCollider == null)
        {
            return;
        }

        if (!TryGetVisualBounds(verticalVisualRoot, out var min, out var max))
        {
            bodyCollider.size = Vector2.one * 0.01f;
            bodyCollider.offset = Vector2.zero;
            return;
        }

        bodyCollider.size = new Vector2(
            Mathf.Max(0.01f, max.x - min.x),
            Mathf.Max(0.01f, max.y - min.y));
        bodyCollider.offset = (min + max) * 0.5f;
    }

    private bool TryGetVisualBounds(Transform visualRoot, out Vector2 min, out Vector2 max)
    {
        min = Vector2.zero;
        max = Vector2.zero;
        if (visualRoot == null)
        {
            return false;
        }

        var renderers = visualRoot.GetComponentsInChildren<SpriteRenderer>(true);
        var foundRenderer = false;
        foreach (var renderer in renderers)
        {
            if (renderer == null || renderer.sprite == null)
            {
                continue;
            }

            var bounds = renderer.bounds;
            var localMin = transform.InverseTransformPoint(bounds.min);
            var localMax = transform.InverseTransformPoint(bounds.max);
            if (!foundRenderer)
            {
                min = localMin;
                max = localMax;
                foundRenderer = true;
                continue;
            }

            min = Vector2.Min(min, localMin);
            max = Vector2.Max(max, localMax);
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

    private void ClearVerticalVisuals()
    {
        if (verticalVisualRoot == null)
        {
            return;
        }

        for (var i = verticalVisualRoot.childCount - 1; i >= 0; i--)
        {
            var child = verticalVisualRoot.GetChild(i).gameObject;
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
        var useVerticalVisuals = useVerticalVisualLayout && HasVerticalSpritesConfigured();
        var useHorizontalVisuals = !useVerticalVisualLayout && HasHorizontalSpritesConfigured();
        if (legacyVisualRenderer != null)
        {
            legacyVisualRenderer.enabled = !useHorizontalVisuals && !useVerticalVisuals;
        }

        if (horizontalVisualRoot != null)
        {
            horizontalVisualRoot.gameObject.SetActive(useHorizontalVisuals);
        }

        if (verticalVisualRoot != null)
        {
            verticalVisualRoot.gameObject.SetActive(useVerticalVisuals);
        }
    }

    private void ApplySorting(SpriteRenderer renderer, float sortingOffset = 0f)
    {
        if (renderer == null)
        {
            return;
        }

        if (legacyVisualRenderer != null)
        {
            renderer.sortingLayerID = legacyVisualRenderer.sortingLayerID;
            renderer.sortingOrder = legacyVisualRenderer.sortingOrder + Mathf.RoundToInt(sortingOffset);
        }
        else
        {
            renderer.sortingLayerName = "Default";
            renderer.sortingOrder = Mathf.RoundToInt(sortingOffset);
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
        verticalMiddleWidth = Mathf.Max(0.01f, verticalMiddleWidth);
        TryResolveVisualReferences();
        TryAssignDefaultHorizontalSprites();
        TryAssignDefaultVerticalAssets();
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

    private void TryAssignDefaultVerticalAssets()
    {
#if UNITY_EDITOR
        var sprites = AssetDatabase.LoadAllAssetRepresentationsAtPath(HorizontalAtlasPath)
            .OfType<Sprite>()
            .ToDictionary(sprite => sprite.name, sprite => sprite);
        if (sprites.Count == 0)
        {
            return;
        }

        verticalTopLeftSprite = verticalTopLeftSprite != null
            ? verticalTopLeftSprite
            : GetSpriteByName(sprites, VerticalTopLeftSpriteName);
        verticalTopRightSprite = verticalTopRightSprite != null
            ? verticalTopRightSprite
            : GetSpriteByName(sprites, VerticalTopRightSpriteName);
        verticalMiddleLeftSprite = verticalMiddleLeftSprite != null
            ? verticalMiddleLeftSprite
            : GetSpriteByName(sprites, VerticalMiddleLeftSpriteName);
        verticalMiddleRightSprite = verticalMiddleRightSprite != null
            ? verticalMiddleRightSprite
            : GetSpriteByName(sprites, VerticalMiddleRightSpriteName);
        verticalBottomLeftSprite = verticalBottomLeftSprite != null
            ? verticalBottomLeftSprite
            : GetSpriteByName(sprites, VerticalBottomLeftSpriteName);
        verticalBottomRightSprite = verticalBottomRightSprite != null
            ? verticalBottomRightSprite
            : GetSpriteByName(sprites, VerticalBottomRightSpriteName);
        verticalMetalMaskSprite = verticalMetalMaskSprite != null
            ? verticalMetalMaskSprite
            : AssetDatabase.LoadAssetAtPath<Sprite>(VerticalMetalMaskPath);
        verticalMetalMaterial = verticalMetalMaterial != null
            ? verticalMetalMaterial
            : AssetDatabase.LoadAssetAtPath<Material>(VerticalMetalMaterialPath);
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
