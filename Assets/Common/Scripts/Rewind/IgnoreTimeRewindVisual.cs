using System.Collections.Generic;
using UnityEngine;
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

    private const string GlowMaterialAssetPath = "Assets/Common/Materials/Sprites/IgnoreTimeRewindGlowSpriteLit.mat";
    private const string GlowShaderName = "Custom/2D/IgnoreTimeRewindGlowSpriteLit";
    private const float PulseFrequency = 1.6f;
    private const float PulseMinTintStrength = 0.18f;
    private const float PulseMaxTintStrength = 0.48f;
    private const float PulseMinEmissionStrength = 0.08f;
    private const float PulseMaxEmissionStrength = 0.75f;

    private static readonly int GlowTintColorId = Shader.PropertyToID("_GlowTintColor");
    private static readonly int GlowTintStrengthId = Shader.PropertyToID("_GlowTintStrength");
    private static readonly int GlowEmissionColorId = Shader.PropertyToID("_GlowEmissionColor");
    private static readonly int GlowEmissionStrengthId = Shader.PropertyToID("_GlowEmissionStrength");
    private static readonly int GlowMaskPowerId = Shader.PropertyToID("_GlowMaskPower");
    private static Material runtimeGlowMaterial;

    [SerializeField] private Material glowMaterial;
    [SerializeField] private Color glowTintColor = new(0.65f, 1f, 0.7f, 1f);
    [SerializeField] [ColorUsage(true, true)] private Color glowEmissionColor = new(0.35f, 0.85f, 0.45f, 1f);
    [SerializeField] [Min(0.01f)] private float glowMaskPower = 1f;

    private readonly List<RendererState> rendererStates = new();
    private readonly HashSet<SpriteRenderer> currentRenderers = new();
    private MaterialPropertyBlock propertyBlock;
    private bool visualStateRestored = true;
    private bool missingShaderLogged;

    private void Awake()
    {
        CacheRenderers();
        ApplyPulse(Time.unscaledTime);
    }

    private void OnEnable()
    {
        CacheRenderers();
        ApplyPulse(Time.unscaledTime);
    }

    private void Update()
    {
        if (GetComponent<IgnoreTimeRewind>() == null)
        {
            RestoreOriginalVisualState();
            enabled = false;
            return;
        }

        if (HasRendererSetChanged())
        {
            CacheRenderers();
        }

        ApplyPulse(Time.unscaledTime);
    }

    private void OnDisable()
    {
        RestoreOriginalVisualState();
    }

    private void OnDestroy()
    {
        RestoreOriginalVisualState();
    }

    private void OnValidate()
    {
        if (Application.isPlaying)
        {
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

    private MaterialPropertyBlock GetPropertyBlockBuffer()
    {
        propertyBlock ??= new MaterialPropertyBlock();
        return propertyBlock;
    }
}
