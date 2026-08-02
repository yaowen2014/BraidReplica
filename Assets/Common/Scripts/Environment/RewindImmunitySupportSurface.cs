using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Marks a solid support surface that makes the player immune to time rewind
/// while the player is standing on its top face.
/// </summary>
[DisallowMultipleComponent]
public sealed class RewindImmunitySupportSurface : MonoBehaviour
{
    private const string WhiteParticleSystemName = "RewindImmunityWhiteSurfaceParticles";
    private const int MaxWhiteParticleCount = 256;
    private const int MaxWhiteParticleEmissionsPerFrame = 1;

    [Header("White Surface Particles")]
    [SerializeField] private bool enableWhiteSurfaceParticles = true;
    [SerializeField, Min(0f)] private float whiteParticleEmissionRate = 5f;
    [SerializeField] private Vector2 whiteParticleSizeRange = new(0.035f, 0.06f);
    [SerializeField, Min(0.01f)] private float whiteParticleFadeOutDuration = 0.75f;
    [SerializeField] private Vector2 whiteParticleUpwardSpeedRange = new(0.35f, 0.9f);
    [SerializeField] private int whiteParticleSortingOrderOffset = 1;

    private readonly List<Collider2D> surfaceColliders = new();
    private ParticleSystem whiteParticleSystem;
    private ParticleSystemRenderer whiteParticleRenderer;
    private float whiteParticleEmissionAccumulator;
    private bool particleAppearanceDirty = true;

    private void Awake()
    {
        CacheSurfaceColliders();
        ResetWhiteParticleEmissionTiming();
        RefreshWhiteSurfaceParticles();
    }

    private void OnEnable()
    {
        CacheSurfaceColliders();
        ResetWhiteParticleEmissionTiming();
        RefreshWhiteSurfaceParticles();
    }

    private void Update()
    {
        RefreshWhiteSurfaceParticles();
    }

    private void OnDisable()
    {
        StopWhiteSurfaceParticles();
    }

    private void OnTransformChildrenChanged()
    {
        CacheSurfaceColliders();
    }

    private void OnValidate()
    {
        whiteParticleEmissionRate = Mathf.Max(0f, whiteParticleEmissionRate);
        whiteParticleSizeRange.x = Mathf.Max(0.001f, whiteParticleSizeRange.x);
        whiteParticleSizeRange.y = Mathf.Max(whiteParticleSizeRange.x, whiteParticleSizeRange.y);
        whiteParticleFadeOutDuration = Mathf.Max(0.01f, whiteParticleFadeOutDuration);
        whiteParticleUpwardSpeedRange.x = Mathf.Max(0f, whiteParticleUpwardSpeedRange.x);
        whiteParticleUpwardSpeedRange.y = Mathf.Max(
            whiteParticleUpwardSpeedRange.x,
            whiteParticleUpwardSpeedRange.y);
        particleAppearanceDirty = true;

        if (Application.isPlaying)
        {
            RefreshWhiteSurfaceParticles();
        }
    }

    private void CacheSurfaceColliders()
    {
        surfaceColliders.Clear();
        var colliders = GetComponentsInChildren<Collider2D>(true);
        for (var i = 0; i < colliders.Length; i++)
        {
            var collider = colliders[i];
            if (collider != null && !collider.isTrigger)
            {
                surfaceColliders.Add(collider);
            }
        }
    }

    private void RefreshWhiteSurfaceParticles()
    {
        EnsureWhiteParticleSystem();
        if (whiteParticleSystem == null)
        {
            return;
        }

        if (particleAppearanceDirty)
        {
            ConfigureWhiteParticleAppearance();
            particleAppearanceDirty = false;
        }

        if (!enableWhiteSurfaceParticles || !TryGetTopSurfaceWidth(out var totalWidth))
        {
            StopWhiteSurfaceParticles();
            return;
        }

        var main = whiteParticleSystem.main;
        main.maxParticles = Mathf.Clamp(
            Mathf.CeilToInt(totalWidth * whiteParticleEmissionRate * whiteParticleFadeOutDuration * 1.5f) + 2,
            1,
            MaxWhiteParticleCount);
        SyncWhiteParticleSorting();
        if (!whiteParticleSystem.isPlaying)
        {
            whiteParticleSystem.Play(true);
        }

        EmitWhiteSurfaceParticles(totalWidth);
    }

    private void EnsureWhiteParticleSystem()
    {
        if (whiteParticleSystem != null)
        {
            return;
        }

        var existingTransform = transform.Find(WhiteParticleSystemName);
        if (existingTransform != null)
        {
            whiteParticleSystem = existingTransform.GetComponent<ParticleSystem>();
        }

        if (whiteParticleSystem == null)
        {
            var particleObject = new GameObject(WhiteParticleSystemName);
            particleObject.transform.SetParent(transform, false);
            whiteParticleSystem = particleObject.AddComponent<ParticleSystem>();
        }

        whiteParticleRenderer = whiteParticleSystem.GetComponent<ParticleSystemRenderer>();
        particleAppearanceDirty = true;
    }

    private void ConfigureWhiteParticleAppearance()
    {
        var main = whiteParticleSystem.main;
        main.playOnAwake = false;
        main.loop = true;
        main.startLifetime = whiteParticleFadeOutDuration;
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(whiteParticleSizeRange.x, whiteParticleSizeRange.y);
        main.startColor = Color.white;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        main.useUnscaledTime = true;

        var emission = whiteParticleSystem.emission;
        emission.enabled = false;
        var shape = whiteParticleSystem.shape;
        shape.enabled = false;
        var velocityOverLifetime = whiteParticleSystem.velocityOverLifetime;
        velocityOverLifetime.enabled = false;
        var colorOverLifetime = whiteParticleSystem.colorOverLifetime;
        colorOverLifetime.enabled = true;
        colorOverLifetime.color = CreateWhiteParticleFadeGradient();

        if (whiteParticleRenderer == null)
        {
            whiteParticleRenderer = whiteParticleSystem.GetComponent<ParticleSystemRenderer>();
        }

        if (whiteParticleRenderer != null)
        {
            whiteParticleRenderer.renderMode = ParticleSystemRenderMode.Billboard;
            whiteParticleRenderer.sharedMaterial = IgnoreTimeRewindVisual.ResolveSharedParticleMaterial();
        }
    }

    private Gradient CreateWhiteParticleFadeGradient()
    {
        var gradient = new Gradient();
        gradient.SetKeys(
            new[]
            {
                new GradientColorKey(Color.white, 0f),
                new GradientColorKey(Color.white, 1f)
            },
            new[]
            {
                new GradientAlphaKey(1f, 0f),
                new GradientAlphaKey(0f, 1f)
            });
        return gradient;
    }

    private bool TryGetTopSurfaceWidth(out float totalWidth)
    {
        totalWidth = 0f;
        for (var i = 0; i < surfaceColliders.Count; i++)
        {
            var collider = surfaceColliders[i];
            if (collider == null || !collider.enabled || !collider.gameObject.activeInHierarchy)
            {
                continue;
            }

            totalWidth += collider.bounds.size.x;
        }

        return totalWidth > 0.001f;
    }

    private void EmitWhiteSurfaceParticles(float totalWidth)
    {
        // Do not replay emissions missed during a long editor frame, pause, or full particle pool.
        // Replaying that debt creates a visibly synchronized burst.
        whiteParticleEmissionAccumulator = Mathf.Min(
            MaxWhiteParticleEmissionsPerFrame,
            whiteParticleEmissionAccumulator + whiteParticleEmissionRate * totalWidth * Time.unscaledDeltaTime);
        if (whiteParticleEmissionAccumulator < 1f)
        {
            return;
        }

        whiteParticleEmissionAccumulator -= 1f;
        var main = whiteParticleSystem.main;
        var availableParticleSlots = Mathf.Max(0, main.maxParticles - whiteParticleSystem.particleCount);
        if (availableParticleSlots <= 0)
        {
            return;
        }

        var particleTransform = whiteParticleSystem.transform;
        var emitParams = new ParticleSystem.EmitParams
        {
            startLifetime = whiteParticleFadeOutDuration
        };

        for (var i = 0; i < MaxWhiteParticleEmissionsPerFrame; i++)
        {
            var collider = SelectTopSurfaceCollider(totalWidth);
            if (collider == null)
            {
                continue;
            }

            var bounds = collider.bounds;
            var worldPosition = new Vector3(
                Random.Range(bounds.min.x, bounds.max.x),
                bounds.max.y,
                bounds.center.z);
            emitParams.position = particleTransform.InverseTransformPoint(worldPosition);
            emitParams.startSize = Random.Range(whiteParticleSizeRange.x, whiteParticleSizeRange.y);
            emitParams.velocity = Vector3.up * Random.Range(
                whiteParticleUpwardSpeedRange.x,
                whiteParticleUpwardSpeedRange.y);
            whiteParticleSystem.Emit(emitParams, 1);
        }
    }

    private Collider2D SelectTopSurfaceCollider(float totalWidth)
    {
        var selection = Random.value * totalWidth;
        for (var i = 0; i < surfaceColliders.Count; i++)
        {
            var collider = surfaceColliders[i];
            if (collider == null || !collider.enabled || !collider.gameObject.activeInHierarchy)
            {
                continue;
            }

            selection -= collider.bounds.size.x;
            if (selection <= 0f)
            {
                return collider;
            }
        }

        return null;
    }

    private void SyncWhiteParticleSorting()
    {
        if (whiteParticleRenderer == null)
        {
            return;
        }

        var spriteRenderers = GetComponentsInChildren<SpriteRenderer>(true);
        SpriteRenderer topRenderer = null;
        for (var i = 0; i < spriteRenderers.Length; i++)
        {
            var spriteRenderer = spriteRenderers[i];
            if (spriteRenderer != null && spriteRenderer.enabled &&
                (topRenderer == null || spriteRenderer.sortingOrder > topRenderer.sortingOrder))
            {
                topRenderer = spriteRenderer;
            }
        }

        if (topRenderer != null)
        {
            whiteParticleRenderer.sortingLayerID = topRenderer.sortingLayerID;
            whiteParticleRenderer.sortingOrder = topRenderer.sortingOrder + whiteParticleSortingOrderOffset;
        }
    }

    private void StopWhiteSurfaceParticles()
    {
        ResetWhiteParticleEmissionTiming();
        if (whiteParticleSystem != null)
        {
            whiteParticleSystem.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
    }

    private void ResetWhiteParticleEmissionTiming()
    {
        whiteParticleEmissionAccumulator = 0f;
    }
}
