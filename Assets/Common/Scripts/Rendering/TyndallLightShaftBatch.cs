using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Maintains a pooled set of parallel Tyndall light shafts. Each shaft starts inside a
/// rectangular emission area, varies in length by local X position, and follows a
/// Fade In -> Fade Out intensity lifecycle.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider2D))]
public sealed class TyndallLightShaftBatch : MonoBehaviour
{
    [Header("Template")]
    [SerializeField] private TyndallLightShaft beamTemplate;
    [SerializeField] private BoxCollider2D emissionArea;

    [Header("Population")]
    [SerializeField, Range(1, 100)] private int maxActiveBeams = 10;
    [SerializeField, Min(0f)] private float spawnInterval = 0.25f;
    [SerializeField] private int randomSeed = 1;

    [Header("Shape")]
    [SerializeField, Min(0.01f)] private float minLength = 3f;
    [SerializeField, Min(0.01f)] private float maxLength = 10f;
    [SerializeField, Range(0.1f, 4f)] private float centerLengthFalloff = 1f;
    [SerializeField, Range(0f, 1f)] private float lengthRandomness;
    [SerializeField] private float beamAngleZ = -17f;
    [SerializeField, Min(0.01f)] private float beamWidth = 2.65f;

    [Header("Lifecycle")]
    [SerializeField, Min(0.01f)] private float minLifetime = 5f;
    [SerializeField, Min(0.01f)] private float maxLifetime = 8f;
    [SerializeField, Range(0f, 1f)] private float fadeInRatio = 0.15f;
    [SerializeField, Min(0f)] private float targetIntensity = 1f;

    private sealed class BeamState
    {
        public TyndallLightShaft Shaft;
        public Transform Transform;
        public bool Active;
        public float Age;
        public float Lifetime;
    }

    private readonly List<BeamState> beamStates = new();
    private System.Random random;
    private float spawnTimer;
    private int activeBeamCount;
    private bool initialized;
    private float sourceSpriteWidth = 1f;
    private float sourceSpriteHeight = 1f;

    public int ActiveBeamCount => activeBeamCount;
    public int PoolCapacity => beamStates.Count;
    public BoxCollider2D EmissionArea => emissionArea;

    private void Reset()
    {
        emissionArea = GetComponent<BoxCollider2D>();
        emissionArea.isTrigger = true;
    }

    private void Awake()
    {
        ResolveEmissionArea();
    }

    private void Start()
    {
        if (beamTemplate == null)
        {
            Debug.LogError("TyndallLightShaftBatch requires a TyndallLightShaft template.", this);
            enabled = false;
            return;
        }

        InitializeRandom();
        CacheTemplateSpriteSize();
        EnsurePoolCapacity();
        FillImmediately();
        initialized = true;
    }

    private void Update()
    {
        if (!initialized)
        {
            return;
        }

        var deltaTime = Time.deltaTime;
        for (var index = 0; index < beamStates.Count; index++)
        {
            var state = beamStates[index];
            if (!state.Active)
            {
                continue;
            }

            state.Age += deltaTime;
            if (state.Age >= state.Lifetime)
            {
                Recycle(state);
                continue;
            }

            ApplyLifecycleIntensity(state);
        }

        EnsurePoolCapacity();
        RefillPopulation(deltaTime);
    }

    private void OnValidate()
    {
        maxActiveBeams = Mathf.Clamp(maxActiveBeams, 1, 100);
        spawnInterval = Mathf.Max(0f, spawnInterval);
        minLength = Mathf.Max(0.01f, minLength);
        maxLength = Mathf.Max(minLength, maxLength);
        minLifetime = Mathf.Max(0.01f, minLifetime);
        maxLifetime = Mathf.Max(minLifetime, maxLifetime);
        beamWidth = Mathf.Max(0.01f, beamWidth);
        targetIntensity = Mathf.Max(0f, targetIntensity);
        ResolveEmissionArea();
        if (emissionArea != null)
        {
            emissionArea.isTrigger = true;
        }
    }

    private void OnDrawGizmosSelected()
    {
        ResolveEmissionArea();
        if (emissionArea == null)
        {
            return;
        }

        var previousMatrix = Gizmos.matrix;
        var previousColor = Gizmos.color;
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = new Color(1f, 0.81f, 0.3f, 0.9f);
        Gizmos.DrawWireCube(emissionArea.offset, emissionArea.size);
        Gizmos.DrawSphere(emissionArea.offset, 0.08f);
        Gizmos.matrix = previousMatrix;
        Gizmos.color = previousColor;
    }

    /// <summary>Pure X-axis length distribution used by runtime code and automated tests.</summary>
    public static float CalculateLength(float normalizedX, float minimum, float maximum, float falloff)
    {
        var min = Mathf.Max(0.01f, minimum);
        var max = Mathf.Max(min, maximum);
        var edge = Mathf.Clamp01(Mathf.Abs(normalizedX));
        return Mathf.Lerp(max, min, Mathf.Pow(edge, Mathf.Clamp(falloff, 0.1f, 4f)));
    }

    private void ResolveEmissionArea()
    {
        if (emissionArea == null)
        {
            emissionArea = GetComponent<BoxCollider2D>();
        }
    }

    private void InitializeRandom()
    {
        random = randomSeed == 0
            ? new System.Random(Environment.TickCount ^ GetInstanceID())
            : new System.Random(randomSeed);
    }

    private void CacheTemplateSpriteSize()
    {
        var sprite = beamTemplate.TargetRenderer != null ? beamTemplate.TargetRenderer.sprite : null;
        if (sprite == null)
        {
            sourceSpriteWidth = 1f;
            sourceSpriteHeight = 1f;
            return;
        }

        sourceSpriteWidth = Mathf.Max(0.0001f, sprite.bounds.size.x);
        sourceSpriteHeight = Mathf.Max(0.0001f, sprite.bounds.size.y);
    }

    private void EnsurePoolCapacity()
    {
        while (beamStates.Count < maxActiveBeams)
        {
            var instance = Instantiate(beamTemplate, transform);
            instance.name = $"Batch Light Shaft {beamStates.Count + 1}";
            instance.gameObject.SetActive(false);
            beamStates.Add(new BeamState { Shaft = instance, Transform = instance.transform });
        }
    }

    private void FillImmediately()
    {
        while (activeBeamCount < maxActiveBeams)
        {
            var state = FindInactiveState();
            if (state == null)
            {
                return;
            }

            Activate(state, true);
        }
    }

    private void RefillPopulation(float deltaTime)
    {
        if (activeBeamCount >= maxActiveBeams)
        {
            return;
        }

        if (spawnInterval <= 0f)
        {
            FillImmediately();
            return;
        }

        spawnTimer -= deltaTime;
        while (activeBeamCount < maxActiveBeams && spawnTimer <= 0f)
        {
            var state = FindInactiveState();
            if (state == null)
            {
                return;
            }

            Activate(state, false);
            spawnTimer += spawnInterval;
        }
    }

    private BeamState FindInactiveState()
    {
        for (var index = 0; index < beamStates.Count; index++)
        {
            if (!beamStates[index].Active)
            {
                return beamStates[index];
            }
        }

        return null;
    }

    private void Activate(BeamState state, bool randomizeLifecycleProgress)
    {
        var origin = SampleOrigin();
        var normalizedX = GetNormalizedX(origin.x);
        var length = CalculateLength(normalizedX, minLength, maxLength, centerLengthFalloff);
        var variation = (float)(random.NextDouble() * 2d - 1d) * (maxLength - minLength) * lengthRandomness;
        length = Mathf.Clamp(length + variation, minLength, maxLength);

        var rotation = Quaternion.Euler(0f, 0f, beamAngleZ);
        var localDirectionToTop = rotation * Vector3.up;
        state.Transform.localRotation = rotation;
        state.Transform.localScale = new Vector3(beamWidth / sourceSpriteWidth, length / sourceSpriteHeight, 1f);
        state.Transform.localPosition = new Vector3(origin.x, origin.y, 0f) - localDirectionToTop * (length * 0.5f);
        state.Transform.SetSiblingIndex(activeBeamCount);
        state.Lifetime = Mathf.Lerp(minLifetime, maxLifetime, (float)random.NextDouble());
        state.Age = randomizeLifecycleProgress ? state.Lifetime * (float)random.NextDouble() : 0f;
        state.Active = true;
        activeBeamCount++;

        state.Shaft.CaptureRestPose();
        state.Shaft.ConfigureBatchRuntime(random.Next(), targetIntensity * GetLifecycleMultiplier(state));
        state.Shaft.gameObject.SetActive(true);
    }

    private void Recycle(BeamState state)
    {
        state.Active = false;
        activeBeamCount--;
        state.Shaft.SetRuntimeIntensityMultiplier(0f);
        state.Shaft.gameObject.SetActive(false);
        spawnTimer = Mathf.Max(spawnTimer, spawnInterval);
    }

    private void ApplyLifecycleIntensity(BeamState state)
    {
        state.Shaft.SetRuntimeIntensityMultiplier(targetIntensity * GetLifecycleMultiplier(state));
    }

    private float GetLifecycleMultiplier(BeamState state)
    {
        var progress = Mathf.Clamp01(state.Age / state.Lifetime);
        if (fadeInRatio <= 0f)
        {
            return 1f - progress;
        }

        if (progress < fadeInRatio)
        {
            return progress / fadeInRatio;
        }

        var fadeOutProgress = (progress - fadeInRatio) / Mathf.Max(0.0001f, 1f - fadeInRatio);
        return 1f - fadeOutProgress;
    }

    private Vector2 SampleOrigin()
    {
        ResolveEmissionArea();
        var halfSize = emissionArea.size * 0.5f;
        return emissionArea.offset + new Vector2(
            Mathf.Lerp(-halfSize.x, halfSize.x, (float)random.NextDouble()),
            Mathf.Lerp(-halfSize.y, halfSize.y, (float)random.NextDouble()));
    }

    private float GetNormalizedX(float localX)
    {
        ResolveEmissionArea();
        var halfWidth = emissionArea.size.x * 0.5f;
        if (halfWidth <= 0.0001f)
        {
            return 0f;
        }

        return Mathf.Clamp((localX - emissionArea.offset.x) / halfWidth, -1f, 1f);
    }
}
