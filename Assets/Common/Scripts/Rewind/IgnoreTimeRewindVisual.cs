using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
#if UNITY_EDITOR
using UnityEditor;
#endif

[DisallowMultipleComponent]
public sealed class IgnoreTimeRewindVisual : MonoBehaviour
{
    private struct RendererState
    {
        public SpriteRenderer Renderer;
        public Material OriginalSharedMaterial;
    }

    private struct ParticleRange
    {
        public SpriteRenderer Renderer;
        public Bounds WorldBounds;
        public float WorldArea;
    }

    private const string GlowMaterialAssetPath = "Assets/Common/Materials/Sprites/IgnoreTimeRewindGlowSpriteLit.mat";
    private const string GlowShaderName = "Custom/2D/IgnoreTimeRewindGlowSpriteLit";
    private const string GreenParticleSystemName = "IgnoreTimeRewindGreenParticles";
    private const float PulseFrequency = 0.5f;
    private const float PulseMinTintStrength = 0f;
    private const float PulseMaxTintStrength = 0.15f;
    private const float PulseMinEmissionStrength = 0.08f;
    private const float PulseMaxEmissionStrength = 0.75f;
    private const int MaxGreenParticleCount = 512;

    private static readonly int GlowTintColorId = Shader.PropertyToID("_GlowTintColor");
    private static readonly int GlowTintStrengthId = Shader.PropertyToID("_GlowTintStrength");
    private static readonly int GlowEmissionColorId = Shader.PropertyToID("_GlowEmissionColor");
    private static readonly int GlowEmissionStrengthId = Shader.PropertyToID("_GlowEmissionStrength");
    private static readonly int GlowMaskPowerId = Shader.PropertyToID("_GlowMaskPower");
    private static Material runtimeGlowMaterial;
    private static Material runtimeParticleMaterial;

    [SerializeField] private Material glowMaterial;
    [SerializeField] private Color glowTintColor = new(0.65f, 1f, 0.7f, 1f);
    [SerializeField] [ColorUsage(true, true)] private Color glowEmissionColor = new(0.35f, 0.85f, 0.45f, 1f);
    [SerializeField] [Min(0.01f)] private float glowMaskPower = 1f;
    [Header("Green Particles")]
    [SerializeField] [Min(0f)] private float greenParticleDensity = 2.5f;
    [SerializeField] [Min(0f)] private float greenParticleMinSpeed = 0.2f;
    [SerializeField] [Min(0f)] private float greenParticleMaxSpeed = 0.4f;
    [SerializeField] [Min(0.01f)] private float greenParticleFadeInDuration = 0.2f;
    [SerializeField] [Min(0f)] private float greenParticleHoldDuration = 0.4f;
    [SerializeField] [Min(0.01f)] private float greenParticleFadeOutDuration = 0.2f;
    [SerializeField] private Vector2 greenParticleSizeRange = new(0.04f, 0.04f);
    [SerializeField] [ColorUsage(true, true)] private Color greenParticleColor = new( 0.22f, 0.79f, 0.15f, 1f);
    [SerializeField] private int greenParticleSortingOrderOffset = 1;
    [Header("Green Particle Range")]
    [SerializeField] private Transform particleVisualRoot;
    [SerializeField] private List<SpriteRenderer> particleRangeRenderers = new();

    private readonly List<RendererState> rendererStates = new();
    private readonly HashSet<SpriteRenderer> currentRenderers = new();
    private readonly List<ParticleRange> particleRanges = new();
    private readonly List<ParticleRange> previousParticleRanges = new();
    private MaterialPropertyBlock propertyBlock;
    private ParticleSystem greenParticleSystem;
    private ParticleSystemRenderer greenParticleRenderer;
    private bool visualStateRestored = true;
    private bool missingShaderLogged;
    private bool particleAppearanceDirty = true;
    private float particleEmissionAccumulator;
    private bool externallyActivated;

    private void Awake()
    {
        CacheRenderers();
        ApplyPulse(Time.unscaledTime);
        RefreshGreenParticles();
    }

    private void OnEnable()
    {
        CacheRenderers();
        ApplyPulse(Time.unscaledTime);
        RefreshGreenParticles();
    }

    private void Update()
    {
        if (!IsVisualActive())
        {
            RestoreOriginalVisualState();
            StopGreenParticles();
            enabled = false;
            return;
        }

        if (HasRendererSetChanged())
        {
            CacheRenderers();
        }

        ApplyPulse(Time.unscaledTime);
        RefreshGreenParticles();
    }

    private void OnDisable()
    {
        RestoreOriginalVisualState();
        StopGreenParticles();
    }

    private void OnDestroy()
    {
        RestoreOriginalVisualState();
        StopGreenParticles();
    }

    private void OnValidate()
    {
        greenParticleMinSpeed = Mathf.Max(0f, greenParticleMinSpeed);
        greenParticleMaxSpeed = Mathf.Max(greenParticleMinSpeed, greenParticleMaxSpeed);
        greenParticleFadeInDuration = Mathf.Max(0.01f, greenParticleFadeInDuration);
        greenParticleHoldDuration = Mathf.Max(0f, greenParticleHoldDuration);
        greenParticleFadeOutDuration = Mathf.Max(0.01f, greenParticleFadeOutDuration);
        greenParticleSizeRange.x = Mathf.Max(0.001f, greenParticleSizeRange.x);
        greenParticleSizeRange.y = Mathf.Max(greenParticleSizeRange.x, greenParticleSizeRange.y);
        particleAppearanceDirty = true;

        if (Application.isPlaying)
        {
            RefreshGreenParticles();
            return;
        }

        CacheRenderers();
        RestoreOriginalVisualState();
    }

    private void CacheRenderers()
    {
        var preservedOriginalMaterials = new Dictionary<SpriteRenderer, Material>(rendererStates.Count);
        for (var i = 0; i < rendererStates.Count; i++)
        {
            var rendererState = rendererStates[i];
            if (rendererState.Renderer == null)
            {
                continue;
            }

            preservedOriginalMaterials[rendererState.Renderer] = rendererState.OriginalSharedMaterial;
        }

        RestoreOriginalVisualState();
        rendererStates.Clear();

        var spriteRenderers = GetComponentsInChildren<SpriteRenderer>(true);
        for (var i = 0; i < spriteRenderers.Length; i++)
        {
            var spriteRenderer = spriteRenderers[i];
            if (spriteRenderer == null)
            {
                continue;
            }

            rendererStates.Add(new RendererState
            {
                Renderer = spriteRenderer,
                OriginalSharedMaterial = preservedOriginalMaterials.TryGetValue(spriteRenderer, out var originalSharedMaterial)
                    ? originalSharedMaterial
                    : spriteRenderer.sharedMaterial
            });
        }

        visualStateRestored = true;
    }

    private bool HasRendererSetChanged()
    {
        currentRenderers.Clear();
        var spriteRenderers = GetComponentsInChildren<SpriteRenderer>(true);
        for (var i = 0; i < spriteRenderers.Length; i++)
        {
            var spriteRenderer = spriteRenderers[i];
            if (spriteRenderer != null)
            {
                currentRenderers.Add(spriteRenderer);
            }
        }

        if (currentRenderers.Count != rendererStates.Count)
        {
            return true;
        }

        for (var i = 0; i < rendererStates.Count; i++)
        {
            var renderer = rendererStates[i].Renderer;
            if (renderer == null || !currentRenderers.Contains(renderer))
            {
                return true;
            }
        }

        return false;
    }

    private void ApplyPulse(float time)
    {
        if (rendererStates.Count == 0)
        {
            return;
        }

        var resolvedGlowMaterial = ResolveGlowMaterial();
        if (resolvedGlowMaterial == null)
        {
            RestoreOriginalVisualState();
            return;
        }

        var pulse = 0.5f + 0.5f * Mathf.Sin(time * PulseFrequency * Mathf.PI * 2f);
        var tintStrength = Mathf.Lerp(PulseMinTintStrength, PulseMaxTintStrength, pulse);
        var emissionStrength = Mathf.Lerp(PulseMinEmissionStrength, PulseMaxEmissionStrength, pulse);
        var block = GetPropertyBlockBuffer();
        for (var i = 0; i < rendererStates.Count; i++)
        {
            var rendererState = rendererStates[i];
            var spriteRenderer = rendererState.Renderer;
            if (spriteRenderer == null)
            {
                continue;
            }

            if (spriteRenderer.sharedMaterial != resolvedGlowMaterial)
            {
                spriteRenderer.sharedMaterial = resolvedGlowMaterial;
            }

            block.Clear();
            spriteRenderer.GetPropertyBlock(block);
            block.SetColor(GlowTintColorId, glowTintColor);
            block.SetFloat(GlowTintStrengthId, tintStrength);
            block.SetColor(GlowEmissionColorId, glowEmissionColor);
            block.SetFloat(GlowEmissionStrengthId, emissionStrength);
            block.SetFloat(GlowMaskPowerId, glowMaskPower);
            spriteRenderer.SetPropertyBlock(block);
        }

        block.Clear();
        visualStateRestored = false;
    }

    private void RestoreOriginalVisualState()
    {
        if (visualStateRestored)
        {
            return;
        }

        for (var i = 0; i < rendererStates.Count; i++)
        {
            var rendererState = rendererStates[i];
            var spriteRenderer = rendererState.Renderer;
            if (spriteRenderer == null)
            {
                continue;
            }

            var block = GetPropertyBlockBuffer();
            block.Clear();
            spriteRenderer.SetPropertyBlock(block);
            spriteRenderer.sharedMaterial = rendererState.OriginalSharedMaterial;
        }

        GetPropertyBlockBuffer().Clear();
        visualStateRestored = true;
    }

    public void RestoreOriginalColorsImmediate()
    {
        RestoreOriginalVisualState();
        StopGreenParticles();
    }

    public void SetExternalActivation(bool active)
    {
        if (externallyActivated == active)
        {
            return;
        }

        externallyActivated = active;
        if (!active && GetComponent<IgnoreTimeRewind>() == null)
        {
            RestoreOriginalVisualState();
            StopGreenParticles();
            enabled = false;
            return;
        }

        enabled = true;
        CacheRenderers();
        ApplyPulse(Time.unscaledTime);
        RefreshGreenParticles();
    }

    public void SetGreenParticleSpeedRange(float minimumSpeed, float maximumSpeed)
    {
        greenParticleMinSpeed = Mathf.Max(0f, minimumSpeed);
        greenParticleMaxSpeed = Mathf.Max(greenParticleMinSpeed, maximumSpeed);
        particleAppearanceDirty = true;
        if (IsVisualActive())
        {
            RefreshGreenParticles();
        }
    }

    private void RefreshGreenParticles()
    {
        EnsureGreenParticleSystem();
        if (greenParticleSystem == null)
        {
            return;
        }

        if (particleAppearanceDirty)
        {
            ConfigureGreenParticleAppearance();
            particleAppearanceDirty = false;
        }

        if (!BuildParticleRanges(out var totalWorldArea) || greenParticleDensity <= 0f)
        {
            StopGreenParticles();
            previousParticleRanges.Clear();
            return;
        }

        var targetParticleCount = Mathf.Min(totalWorldArea * greenParticleDensity, MaxGreenParticleCount);
        if (targetParticleCount <= 0f)
        {
            StopGreenParticles();
            return;
        }

        var shape = greenParticleSystem.shape;
        shape.enabled = false;

        var main = greenParticleSystem.main;
        main.maxParticles = Mathf.Clamp(Mathf.CeilToInt(targetParticleCount * 1.5f) + 2, 1, MaxGreenParticleCount);

        var emission = greenParticleSystem.emission;
        emission.enabled = false;

        SyncGreenParticleSorting();
        if (!greenParticleSystem.isPlaying)
        {
            greenParticleSystem.Play(true);
        }

        if (HaveParticleRangesChanged())
        {
            greenParticleSystem.Clear(true);
            particleEmissionAccumulator = targetParticleCount;
            CacheParticleRanges();
        }

        EmitGreenParticles(targetParticleCount, totalWorldArea);
    }

    private void EnsureGreenParticleSystem()
    {
        if (greenParticleSystem != null)
        {
            return;
        }

        var existingTransform = transform.Find(GreenParticleSystemName);
        if (existingTransform != null)
        {
            greenParticleSystem = existingTransform.GetComponent<ParticleSystem>();
        }

        if (greenParticleSystem == null)
        {
            var particleObject = new GameObject(GreenParticleSystemName);
            particleObject.transform.SetParent(transform, false);
            greenParticleSystem = particleObject.AddComponent<ParticleSystem>();
        }

        greenParticleRenderer = greenParticleSystem.GetComponent<ParticleSystemRenderer>();
        particleAppearanceDirty = true;
    }

    private void ConfigureGreenParticleAppearance()
    {
        if (greenParticleSystem == null)
        {
            return;
        }

        var main = greenParticleSystem.main;
        main.playOnAwake = false;
        main.loop = true;
        main.startLifetime = GetGreenParticleLifetime();
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(greenParticleSizeRange.x, greenParticleSizeRange.y);
        main.startColor = greenParticleColor;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        main.useUnscaledTime = true;

        var velocityOverLifetime = greenParticleSystem.velocityOverLifetime;
        velocityOverLifetime.enabled = false;

        var noise = greenParticleSystem.noise;
        noise.enabled = false;

        var colorOverLifetime = greenParticleSystem.colorOverLifetime;
        colorOverLifetime.enabled = true;
        colorOverLifetime.color = CreateGreenParticleFadeGradient();

        if (greenParticleRenderer == null)
        {
            greenParticleRenderer = greenParticleSystem.GetComponent<ParticleSystemRenderer>();
        }

        if (greenParticleRenderer != null)
        {
            greenParticleRenderer.renderMode = ParticleSystemRenderMode.Billboard;
            greenParticleRenderer.sharedMaterial = ResolveParticleMaterial();
        }
    }

    private Gradient CreateGreenParticleFadeGradient()
    {
        var particleLifetime = GetGreenParticleLifetime();
        var fadeInEnd = greenParticleFadeInDuration / particleLifetime;
        var holdEnd = (greenParticleFadeInDuration + greenParticleHoldDuration) / particleLifetime;
        var alphaKeys = new List<GradientAlphaKey>
        {
            new(0f, 0f),
            new(1f, fadeInEnd)
        };

        if (greenParticleHoldDuration > 0f)
        {
            alphaKeys.Add(new GradientAlphaKey(1f, holdEnd));
        }

        alphaKeys.Add(new GradientAlphaKey(0f, 1f));

        var gradient = new Gradient();
        gradient.SetKeys(
            new[]
            {
                new GradientColorKey(Color.white, 0f),
                new GradientColorKey(Color.white, 0.65f),
                new GradientColorKey(Color.white, 1f)
            },
            alphaKeys.ToArray());
        return gradient;
    }

    private bool BuildParticleRanges(out float totalWorldArea)
    {
        particleRanges.Clear();
        totalWorldArea = 0f;

        if (particleRangeRenderers != null && particleRangeRenderers.Count > 0)
        {
            for (var i = 0; i < particleRangeRenderers.Count; i++)
            {
                AddParticleRange(particleRangeRenderers[i], ref totalWorldArea);
            }

            return particleRanges.Count > 0;
        }

        if (particleVisualRoot == null || particleVisualRoot == transform)
        {
            for (var i = 0; i < rendererStates.Count; i++)
            {
                AddParticleRange(rendererStates[i].Renderer, ref totalWorldArea);
            }

            return particleRanges.Count > 0;
        }

        var visualRootRenderers = particleVisualRoot.GetComponentsInChildren<SpriteRenderer>(true);
        for (var i = 0; i < visualRootRenderers.Length; i++)
        {
            AddParticleRange(visualRootRenderers[i], ref totalWorldArea);
        }

        return particleRanges.Count > 0;
    }

    private void AddParticleRange(SpriteRenderer spriteRenderer, ref float totalWorldArea)
    {
        if (spriteRenderer == null ||
            !spriteRenderer.gameObject.activeInHierarchy ||
            !spriteRenderer.enabled ||
            spriteRenderer.sprite == null)
        {
            return;
        }

        var worldBounds = spriteRenderer.bounds;
        var worldArea = worldBounds.size.x * worldBounds.size.y;
        if (worldArea <= Mathf.Epsilon)
        {
            return;
        }

        particleRanges.Add(new ParticleRange
        {
            Renderer = spriteRenderer,
            WorldBounds = worldBounds,
            WorldArea = worldArea
        });
        totalWorldArea += worldArea;
    }

    private bool HaveParticleRangesChanged()
    {
        if (particleRanges.Count != previousParticleRanges.Count)
        {
            return true;
        }

        for (var i = 0; i < particleRanges.Count; i++)
        {
            var current = particleRanges[i];
            var previous = previousParticleRanges[i];
            if (current.Renderer != previous.Renderer)
            {
                return true;
            }
        }

        return false;
    }

    private void CacheParticleRanges()
    {
        previousParticleRanges.Clear();
        previousParticleRanges.AddRange(particleRanges);
    }

    private void EmitGreenParticles(float targetParticleCount, float totalWorldArea)
    {
        particleEmissionAccumulator = Mathf.Min(
            targetParticleCount,
            particleEmissionAccumulator + targetParticleCount / GetGreenParticleLifetime() * Time.unscaledDeltaTime);

        var main = greenParticleSystem.main;
        var availableParticleSlots = Mathf.Max(0, main.maxParticles - greenParticleSystem.particleCount);
        var particlesToEmit = Mathf.Min(Mathf.FloorToInt(particleEmissionAccumulator), availableParticleSlots);
        if (particlesToEmit <= 0)
        {
            return;
        }

        particleEmissionAccumulator -= particlesToEmit;
        var particleTransform = greenParticleSystem.transform;
        var emitParams = new ParticleSystem.EmitParams
        {
            startLifetime = GetGreenParticleLifetime()
        };

        for (var i = 0; i < particlesToEmit; i++)
        {
            var particleRange = SelectParticleRange(totalWorldArea);
            var bounds = particleRange.WorldBounds;
            var worldPosition = new Vector3(
                Random.Range(bounds.min.x, bounds.max.x),
                Random.Range(bounds.min.y, bounds.max.y),
                bounds.center.z);
            emitParams.position = particleTransform.InverseTransformPoint(worldPosition);

            var directionAngle = Random.value * Mathf.PI * 2f;
            var speed = Random.Range(greenParticleMinSpeed, greenParticleMaxSpeed);
            emitParams.velocity = new Vector3(
                Mathf.Cos(directionAngle) * speed,
                Mathf.Sin(directionAngle) * speed,
                0f);

            greenParticleSystem.Emit(emitParams, 1);
        }
    }

    private ParticleRange SelectParticleRange(float totalWorldArea)
    {
        var selection = Random.value * totalWorldArea;
        for (var i = 0; i < particleRanges.Count; i++)
        {
            var range = particleRanges[i];
            selection -= range.WorldArea;
            if (selection <= 0f)
            {
                return range;
            }
        }

        return particleRanges[particleRanges.Count - 1];
    }

    private void SyncGreenParticleSorting()
    {
        if (greenParticleRenderer == null)
        {
            return;
        }

        SpriteRenderer topRenderer = null;
        for (var i = 0; i < particleRanges.Count; i++)
        {
            var spriteRenderer = particleRanges[i].Renderer;
            if (spriteRenderer == null || !spriteRenderer.enabled)
            {
                continue;
            }

            if (topRenderer == null || spriteRenderer.sortingOrder > topRenderer.sortingOrder)
            {
                topRenderer = spriteRenderer;
            }
        }

        if (topRenderer == null)
        {
            return;
        }

        greenParticleRenderer.sortingLayerID = topRenderer.sortingLayerID;
        greenParticleRenderer.sortingOrder = topRenderer.sortingOrder + greenParticleSortingOrderOffset;
    }

    private void StopGreenParticles()
    {
        particleEmissionAccumulator = 0f;
        if (greenParticleSystem == null)
        {
            return;
        }

        greenParticleSystem.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    private bool IsVisualActive()
    {
        return externallyActivated || GetComponent<IgnoreTimeRewind>() != null;
    }

    private Material ResolveGlowMaterial()
    {
        if (glowMaterial != null)
        {
            return glowMaterial;
        }

#if UNITY_EDITOR
        var editorGlowMaterial = AssetDatabase.LoadAssetAtPath<Material>(GlowMaterialAssetPath);
        if (editorGlowMaterial != null)
        {
            return editorGlowMaterial;
        }
#endif

        var shader = Shader.Find(GlowShaderName);
        if (shader == null)
        {
            if (!missingShaderLogged)
            {
                Debug.LogWarning($"IgnoreTimeRewindVisual could not find shader '{GlowShaderName}'.");
                missingShaderLogged = true;
            }

            return null;
        }

        missingShaderLogged = false;
        if (runtimeGlowMaterial != null && runtimeGlowMaterial.shader == shader)
        {
            return runtimeGlowMaterial;
        }

        runtimeGlowMaterial = new Material(shader)
        {
            name = "IgnoreTimeRewindGlowSpriteLit (Runtime)",
            hideFlags = HideFlags.HideAndDontSave
        };
        return runtimeGlowMaterial;
    }

    private static Material ResolveParticleMaterial()
    {
        if (runtimeParticleMaterial != null)
        {
            ConfigureParticleMaterialTransparency(runtimeParticleMaterial);
            return runtimeParticleMaterial;
        }

        var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ??
            Shader.Find("Particles/Standard Unlit") ??
            Shader.Find("Sprites/Default");
        if (shader == null)
        {
            Debug.LogWarning("IgnoreTimeRewindVisual could not find a compatible particle shader.");
            return null;
        }

        runtimeParticleMaterial = new Material(shader)
        {
            name = "IgnoreTimeRewindGreenParticles (Runtime)",
            hideFlags = HideFlags.HideAndDontSave
        };

        if (runtimeParticleMaterial.HasProperty("_BaseColor"))
        {
            runtimeParticleMaterial.SetColor("_BaseColor", Color.white);
        }

        if (runtimeParticleMaterial.HasProperty("_Color"))
        {
            runtimeParticleMaterial.SetColor("_Color", Color.white);
        }

        ConfigureParticleMaterialTransparency(runtimeParticleMaterial);
        return runtimeParticleMaterial;
    }

    public static Material ResolveSharedParticleMaterial()
    {
        return ResolveParticleMaterial();
    }

    private static void ConfigureParticleMaterialTransparency(Material material)
    {
        if (material == null || material.shader == null ||
            material.shader.name != "Universal Render Pipeline/Particles/Unlit")
        {
            return;
        }

        material.SetFloat("_Surface", 1f);
        material.SetFloat("_Blend", 0f);
        material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
        material.SetFloat("_ZWrite", 0f);
        material.SetFloat("_AlphaClip", 0f);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.DisableKeyword("_ALPHATEST_ON");
        material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        material.DisableKeyword("_ALPHAMODULATE_ON");
        material.SetOverrideTag("RenderType", "Transparent");
        material.renderQueue = (int)RenderQueue.Transparent;
    }

    private MaterialPropertyBlock GetPropertyBlockBuffer()
    {
        propertyBlock ??= new MaterialPropertyBlock();
        return propertyBlock;
    }

    private float GetGreenParticleLifetime()
    {
        return greenParticleFadeInDuration + greenParticleHoldDuration + greenParticleFadeOutDuration;
    }
}
