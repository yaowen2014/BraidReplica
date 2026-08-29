using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class CloudBackdropAnimator : MonoBehaviour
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

    [Serializable]
    public sealed class CloudBand
    {
        public string bandName = "CloudBand";
        public CloudSkin skin;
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

        public Sprite[] Sprites => skin == null ? Array.Empty<Sprite>() : skin.Sprites;
    }

    private sealed class CloudEvent
    {
        public CloudBand band;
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

    [SerializeField] private int randomSeed = 32031;
    [SerializeField] private CloudBand[] bands = Array.Empty<CloudBand>();

    private readonly List<CloudEvent> events = new List<CloudEvent>();
    private System.Random random;

    public int BandCount => bands == null ? 0 : bands.Length;

    public CloudBand GetBand(int index)
    {
        return index >= 0 && index < BandCount ? bands[index] : null;
    }

    private void Awake()
    {
        BuildEventPool();
    }

    private void OnDestroy()
    {
        events.Clear();
    }

    private void Update()
    {
        var deltaTime = Time.deltaTime;
        for (var i = 0; i < events.Count; i++)
        {
            var cloudEvent = events[i];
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
        events.Clear();
        random = new System.Random(randomSeed);

        for (var bandIndex = 0; bandIndex < bands.Length; bandIndex++)
        {
            var band = bands[bandIndex];
            if (band == null || band.Sprites.Length == 0)
            {
                if (band != null)
                {
                    Debug.LogWarning($"[{nameof(CloudBackdropAnimator)}] Cloud Band '{band.bandName}' has no valid Cloud Skin and will be skipped.", this);
                }

                continue;
            }

            var eventCount = Mathf.Max(1, band.eventCount);
            var pieceCount = Mathf.Max(1, band.piecesPerEvent);
            for (var eventIndex = 0; eventIndex < eventCount; eventIndex++)
            {
                var root = new GameObject($"{band.bandName}_Event_{eventIndex + 1:00}").transform;
                root.SetParent(transform, false);

                var cloudEvent = new CloudEvent
                {
                    band = band,
                    root = root,
                    pieces = new SpriteRenderer[pieceCount],
                    pieceBasePositions = new Vector2[pieceCount],
                    pieceAlphaMultipliers = new float[pieceCount],
                    pieceWobblePhases = new float[pieceCount]
                };

                for (var pieceIndex = 0; pieceIndex < pieceCount; pieceIndex++)
                {
                    var piece = new GameObject($"Piece_{pieceIndex + 1:00}");
                    piece.transform.SetParent(root, false);
                    var renderer = piece.AddComponent<SpriteRenderer>();
                    renderer.sortingOrder = band.sortingOrder;
                    cloudEvent.pieces[pieceIndex] = renderer;
                }

                ResetEvent(cloudEvent, NextFloat(0f, 1f));
                events.Add(cloudEvent);
            }
        }
    }

    private void ResetEvent(CloudEvent cloudEvent, float initialNormalizedAge)
    {
        var band = cloudEvent.band;
        var sprites = band.Sprites;
        cloudEvent.lifetime = NextRange(band.lifetimeRange, 4f);
        cloudEvent.age = Mathf.Clamp01(initialNormalizedAge) * cloudEvent.lifetime;
        cloudEvent.peakAlpha = Mathf.Clamp01(NextRange(band.peakAlphaRange, 0.4f));
        cloudEvent.eventScale = Mathf.Max(0.01f, NextRange(band.eventScaleRange, 1f));
        cloudEvent.phase = NextFloat(0f, 100f);
        cloudEvent.startPosition = new Vector2(
            NextFloat(Mathf.Min(band.spawnMin.x, band.spawnMax.x), Mathf.Max(band.spawnMin.x, band.spawnMax.x)),
            NextFloat(Mathf.Min(band.spawnMin.y, band.spawnMax.y), Mathf.Max(band.spawnMin.y, band.spawnMax.y)));

        var driftAngle = NextFloat(-0.45f, 0.45f);
        cloudEvent.drift = new Vector2(Mathf.Sin(driftAngle), Mathf.Cos(driftAngle) * 0.35f) * band.driftDistance;

        for (var pieceIndex = 0; pieceIndex < cloudEvent.pieces.Length; pieceIndex++)
        {
            var renderer = cloudEvent.pieces[pieceIndex];
            renderer.sprite = sprites[random.Next(sprites.Length)];
            renderer.flipX = random.Next(0, 2) == 0;
            renderer.sortingOrder = band.sortingOrder;

            cloudEvent.pieceBasePositions[pieceIndex] = new Vector2(
                NextFloat(-band.pieceSpreadX, band.pieceSpreadX),
                NextFloat(-band.pieceSpreadY, band.pieceSpreadY));
            cloudEvent.pieceAlphaMultipliers[pieceIndex] = NextFloat(0.72f, 1f);
            cloudEvent.pieceWobblePhases[pieceIndex] = NextFloat(0f, 100f);
            renderer.transform.localScale = Vector3.one * NextFloat(0.72f, 1.15f);
        }
    }

    private static float Smooth01(float value)
    {
        value = Mathf.Clamp01(value);
        return value * value * (3f - (2f * value));
    }

    private void ApplyEvent(CloudEvent cloudEvent)
    {
        var normalizedAge = Mathf.Clamp01(cloudEvent.age / cloudEvent.lifetime);
        var fadeIn = Smooth01(normalizedAge / 0.17f);
        var fadeOut = 1f - Smooth01((normalizedAge - 0.74f) / 0.26f);
        var envelope = fadeIn * Mathf.Clamp01(fadeOut);
        var time = Time.time;
        var band = cloudEvent.band;
        var growthMultiplier = Mathf.Lerp(
            Mathf.Max(0f, band.startScaleMultiplier),
            Mathf.Max(0f, band.endScaleMultiplier),
            normalizedAge);
        var rootWobble = new Vector2(
            (Mathf.PerlinNoise(cloudEvent.phase, time * 0.12f) - 0.5f) * 2f,
            (Mathf.PerlinNoise(cloudEvent.phase + 17f, time * 0.12f) - 0.5f) * 2f) * band.wobbleAmplitude;

        cloudEvent.root.localPosition = cloudEvent.startPosition + (cloudEvent.drift * normalizedAge) + rootWobble;
        cloudEvent.root.localScale = Vector3.one * (cloudEvent.eventScale * growthMultiplier);

        for (var pieceIndex = 0; pieceIndex < cloudEvent.pieces.Length; pieceIndex++)
        {
            var phase = cloudEvent.pieceWobblePhases[pieceIndex];
            var pieceWobble = new Vector2(
                (Mathf.PerlinNoise(phase, time * 0.2f) - 0.5f) * 2f,
                (Mathf.PerlinNoise(phase + 31f, time * 0.2f) - 0.5f) * 2f) * (band.wobbleAmplitude * 0.65f);
            var renderer = cloudEvent.pieces[pieceIndex];
            renderer.transform.localPosition = cloudEvent.pieceBasePositions[pieceIndex] + pieceWobble;
            renderer.color = new Color(1f, 1f, 1f, cloudEvent.peakAlpha * cloudEvent.pieceAlphaMultipliers[pieceIndex] * envelope);
        }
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
