using UnityEngine;

[DisallowMultipleComponent]
public sealed class ParallaxLayer : MonoBehaviour, IRewindable
{
    private struct Snapshot
    {
        public Vector3 LocalPosition;
        public Vector3[] TileLocalPositions;
        public bool HasCapturedState;
        public bool HasActivatedParallax;
        public float ActivationCameraDeltaX;
    }

    private enum ParallaxActivationMode
    {
        Immediate,
        ActivateNearViewport
    }

    [SerializeField] private bool layerEnabled = true;
    [SerializeField, Min(0f)] private float parallaxFactor = 0.25f;
    [SerializeField] private ParallaxActivationMode activationMode;
    [SerializeField, Min(0f)] private float activationBuffer = 2f;
    [SerializeField] private bool loopHorizontally = true;
    [SerializeField, Min(0f)] private float tileWidth = 16f;
    [SerializeField] private bool autoCalculateTileWidthFromRenderer = true;
    [SerializeField] private float startOffsetX;
    [SerializeField, Min(0f)] private float horizontalLoopBuffer = 2f;
    [SerializeField] private bool autoPopulateTilesFromChildren = true;
    [SerializeField] private Transform[] tiles = System.Array.Empty<Transform>();

    private Vector3 initialLocalPosition;
    private Vector3[] initialTileLocalPositions = System.Array.Empty<Vector3>();
    private float resolvedTileWidth;
    private bool hasCapturedState;
    private bool loggedInvalidLoopConfiguration;
    private bool hasActivatedParallax;
    private float activationCameraDeltaX;
    private RewindBuffer<Snapshot> rewindBuffer;

    public bool IsActivated => hasActivatedParallax;
    public float ActivationCameraDeltaX => activationCameraDeltaX;

    private void Reset()
    {
        RefreshTilesFromChildren();
    }

    private void Awake()
    {
        EnsureRewindBuffer();
    }

    private void OnEnable()
    {
        var manager = TimeRewindManager.Instance;
        if (manager != null)
        {
            manager.Register(this);
            EnsureRewindBuffer();
        }
    }

    private void OnDisable()
    {
        if (TimeRewindManager.Instance != null)
        {
            TimeRewindManager.Instance.Unregister(this);
        }
    }

    private void OnValidate()
    {
        parallaxFactor = Mathf.Max(0f, parallaxFactor);
        activationBuffer = Mathf.Max(0f, activationBuffer);
        tileWidth = Mathf.Max(0f, tileWidth);
        horizontalLoopBuffer = Mathf.Max(0f, horizontalLoopBuffer);

        if (autoPopulateTilesFromChildren)
        {
            RefreshTilesFromChildren();
        }
    }

    [ContextMenu("Refresh Tiles From Children")]
    public void RefreshTilesFromChildren()
    {
        var childCount = transform.childCount;
        if (childCount == 0)
        {
            tiles = System.Array.Empty<Transform>();
            return;
        }

        var refreshedTiles = new Transform[childCount];
        for (var i = 0; i < childCount; i++)
        {
            refreshedTiles[i] = transform.GetChild(i);
        }

        tiles = refreshedTiles;
    }

    public void CaptureInitialState()
    {
        if (autoPopulateTilesFromChildren)
        {
            RefreshTilesFromChildren();
        }

        initialLocalPosition = transform.localPosition;
        initialTileLocalPositions = new Vector3[tiles.Length];
        for (var i = 0; i < tiles.Length; i++)
        {
            initialTileLocalPositions[i] = tiles[i] != null ? tiles[i].localPosition : Vector3.zero;
        }

        resolvedTileWidth = ResolveTileWidth();
        hasCapturedState = true;
        loggedInvalidLoopConfiguration = false;
        hasActivatedParallax = activationMode == ParallaxActivationMode.Immediate;
        activationCameraDeltaX = 0f;
    }

    public void CaptureSnapshot()
    {
        if (!hasCapturedState)
        {
            CaptureInitialState();
        }

        EnsureRewindBuffer();
        if (rewindBuffer == null)
        {
            return;
        }

        rewindBuffer.Push(new Snapshot
        {
            LocalPosition = transform.localPosition,
            TileLocalPositions = CaptureTileLocalPositions(),
            HasCapturedState = hasCapturedState,
            HasActivatedParallax = hasActivatedParallax,
            ActivationCameraDeltaX = activationCameraDeltaX
        });
    }

    public void StepBackward()
    {
        RestoreSnapshot(stepBackward: true);
    }

    public void StepForward()
    {
        RestoreSnapshot(stepBackward: false);
    }

    public void OnRewindStart()
    {
    }

    public void OnRewindEnd()
    {
    }

    public void Apply(float cameraDeltaX, Camera targetCamera)
    {
        if (!hasCapturedState)
        {
            CaptureInitialState();
        }

        var nextLocalPosition = GetBaseLocalPosition();
        if (layerEnabled && activationMode == ParallaxActivationMode.ActivateNearViewport)
        {
            if (!hasActivatedParallax)
            {
                // Keep the editor-authored position until the layer is close enough
                // to be seen. This avoids consuming camera travel off-screen.
                transform.localPosition = nextLocalPosition;
                RestoreTileLocalPositions();
                if (!IsWithinActivationRange(targetCamera))
                {
                    return;
                }

                hasActivatedParallax = true;
                activationCameraDeltaX = cameraDeltaX;
            }

            nextLocalPosition.x += (cameraDeltaX - activationCameraDeltaX) * parallaxFactor;
        }
        else if (layerEnabled)
        {
            nextLocalPosition.x += cameraDeltaX * parallaxFactor;
        }

        transform.localPosition = nextLocalPosition;

        if (!layerEnabled || !loopHorizontally)
        {
            RestoreTileLocalPositions();
            return;
        }

        if (!HasValidLoopConfiguration())
        {
            return;
        }

        RepositionTiles(targetCamera);
    }

    private void RestoreTileLocalPositions()
    {
        for (var i = 0; i < tiles.Length && i < initialTileLocalPositions.Length; i++)
        {
            if (tiles[i] == null)
            {
                continue;
            }

            tiles[i].localPosition = initialTileLocalPositions[i];
        }
    }

    private Vector3[] CaptureTileLocalPositions()
    {
        var positions = new Vector3[tiles.Length];
        for (var i = 0; i < tiles.Length; i++)
        {
            positions[i] = tiles[i] != null ? tiles[i].localPosition : Vector3.zero;
        }

        return positions;
    }

    private void RestoreSnapshot(bool stepBackward)
    {
        if (rewindBuffer == null)
        {
            return;
        }

        Snapshot snapshot;
        var restored = stepBackward
            ? rewindBuffer.TryStepBackward(out snapshot)
            : rewindBuffer.TryStepForward(out snapshot);
        if (!restored)
        {
            return;
        }

        transform.localPosition = snapshot.LocalPosition;
        hasCapturedState = snapshot.HasCapturedState;
        hasActivatedParallax = snapshot.HasActivatedParallax;
        activationCameraDeltaX = snapshot.ActivationCameraDeltaX;

        for (var i = 0; i < tiles.Length && i < snapshot.TileLocalPositions.Length; i++)
        {
            if (tiles[i] != null)
            {
                tiles[i].localPosition = snapshot.TileLocalPositions[i];
            }
        }
    }

    private void EnsureRewindBuffer()
    {
        if (rewindBuffer != null)
        {
            return;
        }

        var manager = TimeRewindManager.Instance;
        if (manager != null)
        {
            rewindBuffer = new RewindBuffer<Snapshot>(manager.BufferCapacity);
        }
    }

    private Vector3 GetBaseLocalPosition()
    {
        var baseLocalPosition = initialLocalPosition;
        baseLocalPosition.x += startOffsetX;
        return baseLocalPosition;
    }

    private bool IsWithinActivationRange(Camera targetCamera)
    {
        if (targetCamera == null)
        {
            return false;
        }

        var layerBounds = GetWorldBounds();
        var halfViewWidth = targetCamera.orthographic
            ? targetCamera.orthographicSize * targetCamera.aspect
            : 0f;
        var activationMinX = targetCamera.transform.position.x - halfViewWidth - activationBuffer;
        var activationMaxX = targetCamera.transform.position.x + halfViewWidth + activationBuffer;
        return layerBounds.max.x >= activationMinX && layerBounds.min.x <= activationMaxX;
    }

    private Bounds GetWorldBounds()
    {
        var renderers = GetComponentsInChildren<Renderer>(true);
        var hasBounds = false;
        var worldBounds = new Bounds(transform.position, Vector3.zero);
        for (var i = 0; i < renderers.Length; i++)
        {
            var renderer = renderers[i];
            if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy)
            {
                continue;
            }

            if (!hasBounds)
            {
                worldBounds = renderer.bounds;
                hasBounds = true;
                continue;
            }

            worldBounds.Encapsulate(renderer.bounds.min);
            worldBounds.Encapsulate(renderer.bounds.max);
        }

        return worldBounds;
    }

    private bool HasValidLoopConfiguration()
    {
        if (tiles.Length < 2)
        {
            LogInvalidLoopConfiguration("Loop Horizontally requires at least two tile children.");
            return false;
        }

        if (resolvedTileWidth <= 0f)
        {
            LogInvalidLoopConfiguration("Tile Width must be greater than zero.");
            return false;
        }

        return true;
    }

    private void LogInvalidLoopConfiguration(string message)
    {
        if (loggedInvalidLoopConfiguration)
        {
            return;
        }

        Debug.LogWarning($"[{nameof(ParallaxLayer)}] {message}", this);
        loggedInvalidLoopConfiguration = true;
    }

    private float ResolveTileWidth()
    {
        if (!autoCalculateTileWidthFromRenderer)
        {
            return tileWidth;
        }

        var scaleX = Mathf.Abs(transform.lossyScale.x);
        if (scaleX <= Mathf.Epsilon)
        {
            return tileWidth;
        }

        for (var i = 0; i < tiles.Length; i++)
        {
            if (tiles[i] == null)
            {
                continue;
            }

            var renderer = tiles[i].GetComponentInChildren<Renderer>();
            if (renderer == null)
            {
                continue;
            }

            var rendererWidthInLocalSpace = renderer.bounds.size.x / scaleX;
            if (rendererWidthInLocalSpace > 0f)
            {
                return rendererWidthInLocalSpace;
            }
        }

        return tileWidth;
    }

    private void RepositionTiles(Camera targetCamera)
    {
        if (targetCamera == null)
        {
            return;
        }

        var scaleX = Mathf.Abs(transform.lossyScale.x);
        if (scaleX <= Mathf.Epsilon)
        {
            return;
        }

        var cameraLocalX = transform.InverseTransformPoint(targetCamera.transform.position).x;
        var halfViewWidthLocal = targetCamera.orthographic
            ? targetCamera.orthographicSize * targetCamera.aspect / scaleX
            : 0f;
        var loopBufferLocal = horizontalLoopBuffer / scaleX;
        var safeLeftX = cameraLocalX - halfViewWidthLocal - loopBufferLocal;
        var safeRightX = cameraLocalX + halfViewWidthLocal + loopBufferLocal;

        RepositionLeftToRight(safeLeftX);
        RepositionRightToLeft(safeRightX);
    }

    private void RepositionLeftToRight(float safeLeftX)
    {
        for (var iteration = 0; iteration < tiles.Length * 2; iteration++)
        {
            var leftmostTileIndex = FindLeftmostTileIndex();
            var rightmostTileIndex = FindRightmostTileIndex();
            if (leftmostTileIndex < 0 || rightmostTileIndex < 0)
            {
                return;
            }

            var leftmostTile = tiles[leftmostTileIndex];
            var rightmostTile = tiles[rightmostTileIndex];
            var leftmostRightEdge = leftmostTile.localPosition.x + resolvedTileWidth * 0.5f;
            if (leftmostRightEdge >= safeLeftX)
            {
                return;
            }

            var repositionedLocalPosition = leftmostTile.localPosition;
            repositionedLocalPosition.x = rightmostTile.localPosition.x + resolvedTileWidth;
            leftmostTile.localPosition = repositionedLocalPosition;
        }
    }

    private void RepositionRightToLeft(float safeRightX)
    {
        for (var iteration = 0; iteration < tiles.Length * 2; iteration++)
        {
            var leftmostTileIndex = FindLeftmostTileIndex();
            var rightmostTileIndex = FindRightmostTileIndex();
            if (leftmostTileIndex < 0 || rightmostTileIndex < 0)
            {
                return;
            }

            var leftmostTile = tiles[leftmostTileIndex];
            var rightmostTile = tiles[rightmostTileIndex];
            var rightmostLeftEdge = rightmostTile.localPosition.x - resolvedTileWidth * 0.5f;
            if (rightmostLeftEdge <= safeRightX)
            {
                return;
            }

            var repositionedLocalPosition = rightmostTile.localPosition;
            repositionedLocalPosition.x = leftmostTile.localPosition.x - resolvedTileWidth;
            rightmostTile.localPosition = repositionedLocalPosition;
        }
    }

    private int FindLeftmostTileIndex()
    {
        var foundIndex = -1;
        var minX = float.PositiveInfinity;
        for (var i = 0; i < tiles.Length; i++)
        {
            if (tiles[i] == null)
            {
                continue;
            }

            var x = tiles[i].localPosition.x;
            if (x >= minX)
            {
                continue;
            }

            minX = x;
            foundIndex = i;
        }

        return foundIndex;
    }

    private int FindRightmostTileIndex()
    {
        var foundIndex = -1;
        var maxX = float.NegativeInfinity;
        for (var i = 0; i < tiles.Length; i++)
        {
            if (tiles[i] == null)
            {
                continue;
            }

            var x = tiles[i].localPosition.x;
            if (x <= maxX)
            {
                continue;
            }

            maxX = x;
            foundIndex = i;
        }

        return foundIndex;
    }
}
