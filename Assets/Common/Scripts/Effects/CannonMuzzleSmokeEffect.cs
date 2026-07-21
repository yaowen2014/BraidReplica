using UnityEngine;

[DisallowMultipleComponent]
public sealed class CannonMuzzleSmokeEffect : MonoBehaviour
{
    private struct SmokePiece
    {
        public Transform Transform;
        public SpriteRenderer Renderer;
        public Vector3 StartLocalPosition;
        public Vector3 TravelOffset;
        public float StartRotation;
        public float RotationDelta;
        public float StartScale;
        public float EndScale;
        public float StartAlpha;
    }

    [SerializeField] private Sprite[] smokeSprites;
    [SerializeField, Min(1)] private int pieceCount = 6;
    [SerializeField, Min(0.01f)] private float duration = 0.45f;
    [SerializeField, Min(0f)] private float spawnRadius = 0.12f;
    [SerializeField] private Vector2 outwardDistanceRange = new Vector2(0.2f, 0.75f);
    [SerializeField] private Vector2 lateralDistanceRange = new Vector2(-0.18f, 0.18f);
    [SerializeField] private Vector2 riseDistanceRange = new Vector2(0.08f, 0.4f);
    [SerializeField] private Vector2 startScaleRange = new Vector2(0.55f, 0.9f);
    [SerializeField] private Vector2 endScaleMultiplierRange = new Vector2(1.2f, 1.75f);
    [SerializeField] private Vector2 startAlphaRange = new Vector2(0.65f, 0.9f);
    [SerializeField] private Vector2 rotationDeltaRange = new Vector2(-18f, 18f);
    [SerializeField] private string sortingLayerName = "Default";
    [SerializeField] private int sortingOrder = 6;

    private SmokePiece[] smokePieces = System.Array.Empty<SmokePiece>();
    private bool isPlaying;
    private float elapsedTime;

    private void Awake()
    {
        EnsurePieceObjects();
        HideAllPieces();
    }

    private void OnValidate()
    {
        pieceCount = Mathf.Max(1, pieceCount);
        duration = Mathf.Max(0.01f, duration);
        spawnRadius = Mathf.Max(0f, spawnRadius);
        outwardDistanceRange = NormalizeRange(outwardDistanceRange);
        lateralDistanceRange = NormalizeRange(lateralDistanceRange);
        riseDistanceRange = NormalizeRange(riseDistanceRange);
        startScaleRange = NormalizePositiveRange(startScaleRange, 0.01f);
        endScaleMultiplierRange = NormalizePositiveRange(endScaleMultiplierRange, 0.01f);
        startAlphaRange = NormalizeClampedRange(startAlphaRange, 0f, 1f);
        rotationDeltaRange = NormalizeRange(rotationDeltaRange);
    }

    private void Update()
    {
        if (!Application.isPlaying || !isPlaying)
        {
            return;
        }

        var manager = TimeRewindManager.Instance;
        if (manager != null && !manager.ShouldAdvanceWorldSimulation(this))
        {
            return;
        }

        elapsedTime += Time.deltaTime;
        var normalizedTime = Mathf.Clamp01(elapsedTime / duration);
        ApplyVisualState(normalizedTime);

        if (normalizedTime >= 1f)
        {
            Destroy(gameObject);
        }
    }

    public void PlayFrom(Transform muzzleTransform, Vector3 localOffset)
    {
        if (muzzleTransform == null || smokeSprites == null || smokeSprites.Length == 0)
        {
            Destroy(gameObject);
            return;
        }

        transform.SetPositionAndRotation(muzzleTransform.TransformPoint(localOffset), Quaternion.identity);
        transform.localScale = Vector3.one;

        EnsurePieceObjects();
        GeneratePieceLayout(CannonFacingUtility.GetWorldRight(muzzleTransform));

        elapsedTime = 0f;
        isPlaying = true;
        ApplyVisualState(0f);
    }

    private void EnsurePieceObjects()
    {
        if (smokePieces.Length == pieceCount)
        {
            var allPiecesValid = true;
            for (var i = 0; i < smokePieces.Length; i++)
            {
                if (smokePieces[i].Transform == null || smokePieces[i].Renderer == null)
                {
                    allPiecesValid = false;
                    break;
                }
            }

            if (allPiecesValid)
            {
                return;
            }
        }

        for (var i = transform.childCount - 1; i >= 0; i--)
        {
            var child = transform.GetChild(i);
            if (Application.isPlaying)
            {
                Destroy(child.gameObject);
            }
            else
            {
                DestroyImmediate(child.gameObject);
            }
        }

        smokePieces = new SmokePiece[pieceCount];
        for (var i = 0; i < pieceCount; i++)
        {
            var pieceObject = new GameObject($"SmokePiece_{i + 1}");
            pieceObject.transform.SetParent(transform, false);

            var renderer = pieceObject.AddComponent<SpriteRenderer>();
            renderer.sortingLayerName = sortingLayerName;
            renderer.sortingOrder = sortingOrder;

            smokePieces[i] = new SmokePiece
            {
                Transform = pieceObject.transform,
                Renderer = renderer
            };
        }
    }

    private void GeneratePieceLayout(Vector2 forwardDirection)
    {
        if (forwardDirection.sqrMagnitude <= 0.0001f)
        {
            forwardDirection = Vector2.right;
        }

        forwardDirection.Normalize();
        var perpendicular = new Vector2(-forwardDirection.y, forwardDirection.x);

        for (var i = 0; i < smokePieces.Length; i++)
        {
            var piece = smokePieces[i];
            var startOffset = (Vector2)Random.insideUnitCircle * spawnRadius;
            var travelOffset =
                forwardDirection * Random.Range(outwardDistanceRange.x, outwardDistanceRange.y) +
                perpendicular * Random.Range(lateralDistanceRange.x, lateralDistanceRange.y) +
                Vector2.up * Random.Range(riseDistanceRange.x, riseDistanceRange.y);

            var startScale = Random.Range(startScaleRange.x, startScaleRange.y);
            var endScale = startScale * Random.Range(endScaleMultiplierRange.x, endScaleMultiplierRange.y);

            piece.StartLocalPosition = startOffset;
            piece.TravelOffset = travelOffset;
            piece.StartRotation = Random.Range(0f, 360f);
            piece.RotationDelta = Random.Range(rotationDeltaRange.x, rotationDeltaRange.y);
            piece.StartScale = startScale;
            piece.EndScale = endScale;
            piece.StartAlpha = Random.Range(startAlphaRange.x, startAlphaRange.y);
            piece.Renderer.sprite = smokeSprites[Random.Range(0, smokeSprites.Length)];
            piece.Renderer.sortingLayerName = sortingLayerName;
            piece.Renderer.sortingOrder = sortingOrder;
            smokePieces[i] = piece;
        }
    }

    private void ApplyVisualState(float normalizedTime)
    {
        var easedTime = 1f - Mathf.Pow(1f - normalizedTime, 2f);
        for (var i = 0; i < smokePieces.Length; i++)
        {
            var piece = smokePieces[i];
            if (piece.Transform == null || piece.Renderer == null)
            {
                continue;
            }

            piece.Transform.localPosition = Vector3.Lerp(piece.StartLocalPosition, piece.StartLocalPosition + piece.TravelOffset, easedTime);

            var rotation = piece.StartRotation + piece.RotationDelta * easedTime;
            piece.Transform.localRotation = Quaternion.Euler(0f, 0f, rotation);

            var scale = Mathf.Lerp(piece.StartScale, piece.EndScale, easedTime);
            piece.Transform.localScale = new Vector3(scale, scale, 1f);

            var color = Color.white;
            color.a = Mathf.Lerp(piece.StartAlpha, 0f, easedTime);
            piece.Renderer.color = color;
            piece.Renderer.enabled = color.a > 0.001f;
        }
    }

    private void HideAllPieces()
    {
        for (var i = 0; i < smokePieces.Length; i++)
        {
            var piece = smokePieces[i];
            if (piece.Renderer != null)
            {
                piece.Renderer.enabled = false;
            }
        }
    }

    private static Vector2 NormalizeRange(Vector2 range)
    {
        return range.x <= range.y ? range : new Vector2(range.y, range.x);
    }

    private static Vector2 NormalizePositiveRange(Vector2 range, float minimumValue)
    {
        range = NormalizeRange(range);
        range.x = Mathf.Max(minimumValue, range.x);
        range.y = Mathf.Max(range.x, range.y);
        return range;
    }

    private static Vector2 NormalizeClampedRange(Vector2 range, float minimumValue, float maximumValue)
    {
        range = NormalizeRange(range);
        range.x = Mathf.Clamp(range.x, minimumValue, maximumValue);
        range.y = Mathf.Clamp(range.y, range.x, maximumValue);
        return range;
    }
}
