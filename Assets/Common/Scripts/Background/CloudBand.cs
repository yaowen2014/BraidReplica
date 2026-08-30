using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class CloudBand : MonoBehaviour
{
    [Serializable]
    public struct FloatRange
    {
        [Min(0f)] public float min;
        [Min(0f)] public float max;

        public FloatRange(float min, float max)
        {
            this.min = min;
            this.max = max;
        }
    }

    private sealed class CloudEvent
    {
        public Transform root;
        public SpriteRenderer[] pieces;
        public Vector2[] pieceBasePositions;
        public float[] pieceAlphaMultipliers;
        public float[] pieceWobblePhases;
        public float age;
        public float lifetime;
        public float peakAlpha;
        public float eventScale;
        public float phase;
        public Vector2 startPosition;
        public Vector2 drift;
    }

    public string bandName = "CloudBand";
    public CloudSkin skin;
    [SerializeField] private int baseRandomSeed = 32031;
    [SerializeField] private bool deriveSeedFromInstance = true;
    [Min(1)] public int eventCount = 1;
    [Min(1)] public int piecesPerEvent = 3;
    public Vector2 spawnMin;
    public Vector2 spawnMax;
    public FloatRange lifetimeRange = new FloatRange(4f, 6f);
    public FloatRange eventScaleRange = new FloatRange(1f, 1.4f);
    [Tooltip("Multiplier applied to the whole cloud event at the start of its lifetime.")]
    [Min(0f)] public float startScaleMultiplier = 0.72f;
    [Tooltip("Multiplier applied to the whole cloud event at the end of its lifetime.")]
    [Min(0f)] public float endScaleMultiplier = 1.18f;
    public FloatRange peakAlphaRange = new FloatRange(0.3f, 0.5f);
    [Min(0f)] public float driftDistance = 0.25f;
    [Min(0f)] public float wobbleAmplitude = 0.06f;
    [Min(0f)] public float pieceSpreadX = 0.9f;
    [Min(0f)] public float pieceSpreadY = 0.45f;
    public int sortingOrder = -86;

    private readonly List<CloudEvent> events = new List<CloudEvent>();
    private System.Random random;
    private Transform runtimeRoot;

    public int SpriteCount => skin == null ? 0 : skin.SpriteCount;

    private void OnEnable()
    {
        if (Application.isPlaying)
        {
            BuildEventPool();
        }
    }

    private void OnDisable()
    {
        DisposeEventPool();
    }

    private void OnDestroy()
    {
        DisposeEventPool();
    }

    private void Update()
    {
        var deltaTime = Time.deltaTime;
        for (var index = 0; index < events.Count; index++)
        {
            var cloudEvent = events[index];
            cloudEvent.age += deltaTime;
            if (cloudEvent.age >= cloudEvent.lifetime)
            {
                ResetEvent(cloudEvent, 0f);
            }

            ApplyEvent(cloudEvent);
        }
    }

    private void BuildEventPool()
    {
        DisposeEventPool();

        var sprites = skin == null ? Array.Empty<Sprite>() : skin.Sprites;
        if (sprites.Length == 0)
        {
            Debug.LogWarning($"[{nameof(CloudBand)}] Cloud Band '{GetDisplayName()}' has no valid Cloud Skin and will be skipped.", this);
            return;
        }

        random = new System.Random(GetEffectiveRandomSeed());
        runtimeRoot = new GameObject("Runtime Events").transform;
        runtimeRoot.SetParent(transform, false);

        var safeEventCount = Mathf.Max(1, eventCount);
        var safePieceCount = Mathf.Max(1, piecesPerEvent);
        for (var eventIndex = 0; eventIndex < safeEventCount; eventIndex++)
        {
            var root = new GameObject($"{GetDisplayName()}_Event_{eventIndex + 1:00}").transform;
            root.SetParent(runtimeRoot, false);

            var cloudEvent = new CloudEvent
            {
                root = root,
                pieces = new SpriteRenderer[safePieceCount],
                pieceBasePositions = new Vector2[safePieceCount],
                pieceAlphaMultipliers = new float[safePieceCount],
                pieceWobblePhases = new float[safePieceCount]
            };

            for (var pieceIndex = 0; pieceIndex < safePieceCount; pieceIndex++)
            {
                var piece = new GameObject($"Piece_{pieceIndex + 1:00}");
                piece.transform.SetParent(root, false);
                var renderer = piece.AddComponent<SpriteRenderer>();
                renderer.sortingOrder = sortingOrder;
                cloudEvent.pieces[pieceIndex] = renderer;
            }

            ResetEvent(cloudEvent, NextFloat(0f, 1f));
            events.Add(cloudEvent);
        }
    }

    private void DisposeEventPool()
    {
        events.Clear();
        random = null;

        if (runtimeRoot == null)
        {
            return;
        }

        var runtimeRootObject = runtimeRoot.gameObject;
        runtimeRoot = null;
        if (Application.isPlaying)
        {
            Destroy(runtimeRootObject);
        }
        else
        {
            DestroyImmediate(runtimeRootObject);
        }
    }

    private void ResetEvent(CloudEvent cloudEvent, float initialNormalizedAge)
    {
        var sprites = skin.Sprites;
        cloudEvent.lifetime = NextRange(lifetimeRange, 4f);
        cloudEvent.age = Mathf.Clamp01(initialNormalizedAge) * cloudEvent.lifetime;
        cloudEvent.peakAlpha = Mathf.Clamp01(NextRange(peakAlphaRange, 0.4f));
        cloudEvent.eventScale = Mathf.Max(0.01f, NextRange(eventScaleRange, 1f));
        cloudEvent.phase = NextFloat(0f, 100f);
        cloudEvent.startPosition = new Vector2(
            NextFloat(Mathf.Min(spawnMin.x, spawnMax.x), Mathf.Max(spawnMin.x, spawnMax.x)),
            NextFloat(Mathf.Min(spawnMin.y, spawnMax.y), Mathf.Max(spawnMin.y, spawnMax.y)));

        var driftAngle = NextFloat(-0.45f, 0.45f);
        cloudEvent.drift = new Vector2(Mathf.Sin(driftAngle), Mathf.Cos(driftAngle) * 0.35f) * driftDistance;

        for (var pieceIndex = 0; pieceIndex < cloudEvent.pieces.Length; pieceIndex++)
        {
            var renderer = cloudEvent.pieces[pieceIndex];
            renderer.sprite = sprites[random.Next(sprites.Length)];
            renderer.flipX = random.Next(0, 2) == 0;
            renderer.sortingOrder = sortingOrder;

            cloudEvent.pieceBasePositions[pieceIndex] = new Vector2(
                NextFloat(-pieceSpreadX, pieceSpreadX),
                NextFloat(-pieceSpreadY, pieceSpreadY));
            cloudEvent.pieceAlphaMultipliers[pieceIndex] = NextFloat(0.72f, 1f);
            cloudEvent.pieceWobblePhases[pieceIndex] = NextFloat(0f, 100f);
            renderer.transform.localScale = Vector3.one * NextFloat(0.72f, 1.15f);
        }
    }

    private void ApplyEvent(CloudEvent cloudEvent)
    {
        var normalizedAge = Mathf.Clamp01(cloudEvent.age / cloudEvent.lifetime);
        var fadeIn = Smooth01(normalizedAge / 0.17f);
        var fadeOut = 1f - Smooth01((normalizedAge - 0.74f) / 0.26f);
        var envelope = fadeIn * Mathf.Clamp01(fadeOut);
        var time = Time.time;
        var growthMultiplier = Mathf.Lerp(
            Mathf.Max(0f, startScaleMultiplier),
            Mathf.Max(0f, endScaleMultiplier),
            normalizedAge);
        var rootWobble = new Vector2(
            (Mathf.PerlinNoise(cloudEvent.phase, time * 0.12f) - 0.5f) * 2f,
            (Mathf.PerlinNoise(cloudEvent.phase + 17f, time * 0.12f) - 0.5f) * 2f) * wobbleAmplitude;

        cloudEvent.root.localPosition = cloudEvent.startPosition + (cloudEvent.drift * normalizedAge) + rootWobble;
        cloudEvent.root.localScale = Vector3.one * (cloudEvent.eventScale * growthMultiplier);

        for (var pieceIndex = 0; pieceIndex < cloudEvent.pieces.Length; pieceIndex++)
        {
            var phase = cloudEvent.pieceWobblePhases[pieceIndex];
            var pieceWobble = new Vector2(
                (Mathf.PerlinNoise(phase, time * 0.2f) - 0.5f) * 2f,
                (Mathf.PerlinNoise(phase + 31f, time * 0.2f) - 0.5f) * 2f) * (wobbleAmplitude * 0.65f);
            var renderer = cloudEvent.pieces[pieceIndex];
            renderer.transform.localPosition = cloudEvent.pieceBasePositions[pieceIndex] + pieceWobble;
            renderer.color = new Color(1f, 1f, 1f, cloudEvent.peakAlpha * cloudEvent.pieceAlphaMultipliers[pieceIndex] * envelope);
        }
    }

    private int GetEffectiveRandomSeed()
    {
        return deriveSeedFromInstance ? CombineHash(baseRandomSeed, GetStableInstancePathHash()) : baseRandomSeed;
    }

    private int GetStableInstancePathHash()
    {
        var value = gameObject.scene.path;
        for (var current = transform; current != null; current = current.parent)
        {
            value = current.GetSiblingIndex() + "/" + current.name + "/" + value;
        }

        var hash = 17;
        for (var index = 0; index < value.Length; index++)
        {
            hash = CombineHash(hash, value[index]);
        }

        return hash;
    }

    private static int CombineHash(int first, int second)
    {
        unchecked
        {
            return (first * 486187739) + second;
        }
    }

    private string GetDisplayName()
    {
        return string.IsNullOrWhiteSpace(bandName) ? name : bandName;
    }

    private static float Smooth01(float value)
    {
        value = Mathf.Clamp01(value);
        return value * value * (3f - (2f * value));
    }

    private float NextRange(FloatRange range, float fallback)
    {
        var minimum = Mathf.Min(range.min, range.max);
        var maximum = Mathf.Max(range.min, range.max);
        return maximum > minimum ? NextFloat(minimum, maximum) : (minimum > 0f ? minimum : fallback);
    }

    private float NextFloat(float minimum, float maximum)
    {
        return minimum + ((maximum - minimum) * (float)random.NextDouble());
    }
}
