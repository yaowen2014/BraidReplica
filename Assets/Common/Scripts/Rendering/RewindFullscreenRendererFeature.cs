using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Shared runtime state written by <see cref="TimeRewindManager"/> and consumed by the rewind post-process.
/// </summary>
public static class RewindFullscreenVisualState
{
    public static float OverlayIntensity { get; private set; }
    public static float DistortionIntensity { get; private set; }
    public static float SpeedMagnitude { get; private set; }
    public static float UnscaledTime { get; private set; }
    public static bool IsVisible => OverlayIntensity > 0.0001f || DistortionIntensity > 0.0001f;

    public static void Set(float overlayIntensity, float distortionIntensity, float speedMagnitude, float unscaledTime)
    {
        OverlayIntensity = Mathf.Clamp01(overlayIntensity);
        DistortionIntensity = Mathf.Clamp01(distortionIntensity);
        SpeedMagnitude = Mathf.Max(0f, speedMagnitude);
        UnscaledTime = unscaledTime;
    }

    public static void Reset()
    {
        OverlayIntensity = 0f;
        DistortionIntensity = 0f;
        SpeedMagnitude = 0f;
        UnscaledTime = 0f;
    }
}

/// <summary>
/// Applies the time-rewind distortion to the final world camera color target.
/// Screen Space Overlay UI is rendered later by Unity and remains unaffected.
/// </summary>
public sealed class RewindFullscreenRendererFeature : ScriptableRendererFeature
{
    [Serializable]
    public sealed class SpeedProfile
    {
        [Min(0f)] public float horizontalAmplitude = 0.009f;
        [Min(0f)] public float verticalAmplitude = 0.0015f;
        [Min(0f)] public float waveSpeed = 1.1f;
        [Range(0f, 1f)] public float desaturation = 0.62f;
        [Range(0f, 1f)] public float coldTintStrength = 0.26f;
    }

    private static readonly int OverlayIntensityId = Shader.PropertyToID("_OverlayIntensity");
    private static readonly int DistortionIntensityId = Shader.PropertyToID("_EffectIntensity");
    private static readonly int RewindTimeId = Shader.PropertyToID("_RewindTime");
    private static readonly int HorizontalAmplitudeId = Shader.PropertyToID("_HorizontalAmplitude");
    private static readonly int VerticalAmplitudeId = Shader.PropertyToID("_VerticalAmplitude");
    private static readonly int WaveFrequencyId = Shader.PropertyToID("_WaveFrequency");
    private static readonly int NoiseFrequencyId = Shader.PropertyToID("_NoiseFrequency");
    private static readonly int WaveSpeedId = Shader.PropertyToID("_WaveSpeed");
    private static readonly int DesaturationId = Shader.PropertyToID("_Desaturation");
    private static readonly int ColdTintId = Shader.PropertyToID("_ColdTint");
    private static readonly int ColdTintStrengthId = Shader.PropertyToID("_ColdTintStrength");
    private static readonly int VignetteStrengthId = Shader.PropertyToID("_VignetteStrength");

    [SerializeField] private Material material;
    [SerializeField] private RenderPassEvent injectionPoint = RenderPassEvent.AfterRenderingPostProcessing;
    [SerializeField, Min(0.1f)] private float waveFrequency = 5.5f;
    [SerializeField, Min(0.1f)] private float noiseFrequency = 14f;
    [SerializeField] private Color coldTint = new(0.72f, 0.82f, 0.9f, 1f);
    [SerializeField, Range(0f, 1f)] private float vignetteStrength = 0.16f;
    [SerializeField, Min(0.01f)] private float speedProfileTransitionDuration = 0.12f;
    [SerializeField] private SpeedProfile speed1 = new();
    [SerializeField] private SpeedProfile speed2 = new()
    {
        horizontalAmplitude = 0.021f,
        verticalAmplitude = 0.0035f,
        waveSpeed = 2f,
        desaturation = 0.8f,
        coldTintStrength = 0.42f
    };
    [SerializeField] private SpeedProfile speed4 = new()
    {
        horizontalAmplitude = 0.035f,
        verticalAmplitude = 0.006f,
        waveSpeed = 3.25f,
        desaturation = 0.88f,
        coldTintStrength = 0.56f
    };
    [SerializeField] private SpeedProfile speed8 = new()
    {
        horizontalAmplitude = 0.055f,
        verticalAmplitude = 0.009f,
        waveSpeed = 5f,
        desaturation = 0.95f,
        coldTintStrength = 0.7f
    };

    private RewindFullscreenPass pass;
    private Material runtimeMaterial;
    private Material runtimeMaterialSource;
    private float smoothedSpeedMagnitude = 1f;
    private float lastVisualStateTime = -1f;

    public override void Create()
    {
        pass = new RewindFullscreenPass(name)
        {
            renderPassEvent = injectionPoint
        };

        // 声明本 pass 会读取相机颜色：URP 2D Renderer 因此为该相机创建中间颜色纹理
        // （requiresColorTexture），活动颜色目标不会是系统 backbuffer。backbuffer 句柄没有
        // 完整描述符，RenderGraph 的 AddBlitPass 会直接取源描述符并抛 ArgumentException。
        pass.ConfigureInput(ScriptableRenderPassInput.Color);
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        if (material == null || renderingData.cameraData.cameraType != CameraType.Game)
        {
            return;
        }

        if (!RewindFullscreenVisualState.IsVisible)
        {
            lastVisualStateTime = -1f;
            return;
        }

        var activeMaterial = GetRuntimeMaterial();
        if (activeMaterial == null)
        {
            return;
        }

        UpdateSpeedProfileMagnitude();
        ApplyVisualStateToMaterial(activeMaterial, GetSpeedProfile(smoothedSpeedMagnitude));
        pass.renderPassEvent = injectionPoint;
        pass.Setup(activeMaterial);
        renderer.EnqueuePass(pass);
    }

    protected override void Dispose(bool disposing)
    {
        ReleaseRuntimeMaterial();
        pass?.Dispose();
        pass = null;
    }

    private Material GetRuntimeMaterial()
    {
        if (material == null)
        {
            ReleaseRuntimeMaterial();
            return null;
        }

        if (runtimeMaterial != null && runtimeMaterialSource == material)
        {
            return runtimeMaterial;
        }

        ReleaseRuntimeMaterial();
        runtimeMaterial = new Material(material)
        {
            name = $"{material.name} (Runtime)",
            hideFlags = HideFlags.HideAndDontSave
        };
        runtimeMaterialSource = material;
        return runtimeMaterial;
    }

    private void ReleaseRuntimeMaterial()
    {
        if (runtimeMaterial != null)
        {
            if (Application.isPlaying)
            {
                UnityEngine.Object.Destroy(runtimeMaterial);
            }
            else
            {
                UnityEngine.Object.DestroyImmediate(runtimeMaterial);
            }
        }

        runtimeMaterial = null;
        runtimeMaterialSource = null;
    }

    private void UpdateSpeedProfileMagnitude()
    {
        var targetMagnitude = Mathf.Clamp(RewindFullscreenVisualState.SpeedMagnitude, 1f, 8f);
        if (lastVisualStateTime < 0f)
        {
            smoothedSpeedMagnitude = targetMagnitude;
        }
        else
        {
            var deltaTime = Mathf.Max(0f, RewindFullscreenVisualState.UnscaledTime - lastVisualStateTime);
            var step = speedProfileTransitionDuration <= 0.0001f ? 7f : deltaTime * 7f / speedProfileTransitionDuration;
            smoothedSpeedMagnitude = Mathf.MoveTowards(smoothedSpeedMagnitude, targetMagnitude, step);
        }

        lastVisualStateTime = RewindFullscreenVisualState.UnscaledTime;
    }

    private void ApplyVisualStateToMaterial(Material targetMaterial, SpeedProfile profile)
    {
        targetMaterial.SetFloat(OverlayIntensityId, RewindFullscreenVisualState.OverlayIntensity);
        targetMaterial.SetFloat(DistortionIntensityId, RewindFullscreenVisualState.DistortionIntensity);
        targetMaterial.SetFloat(RewindTimeId, RewindFullscreenVisualState.UnscaledTime);
        targetMaterial.SetFloat(HorizontalAmplitudeId, profile.horizontalAmplitude);
        targetMaterial.SetFloat(VerticalAmplitudeId, profile.verticalAmplitude);
        targetMaterial.SetFloat(WaveFrequencyId, waveFrequency);
        targetMaterial.SetFloat(NoiseFrequencyId, noiseFrequency);
        targetMaterial.SetFloat(WaveSpeedId, profile.waveSpeed);
        targetMaterial.SetFloat(DesaturationId, profile.desaturation);
        targetMaterial.SetColor(ColdTintId, coldTint);
        targetMaterial.SetFloat(ColdTintStrengthId, profile.coldTintStrength);
        targetMaterial.SetFloat(VignetteStrengthId, vignetteStrength);
    }

    private SpeedProfile GetSpeedProfile(float speedMagnitude)
    {
        if (speedMagnitude <= 2f)
        {
            return InterpolateProfile(speed1, speed2, Mathf.InverseLerp(1f, 2f, speedMagnitude));
        }

        if (speedMagnitude <= 4f)
        {
            return InterpolateProfile(speed2, speed4, Mathf.InverseLerp(2f, 4f, speedMagnitude));
        }

        return InterpolateProfile(speed4, speed8, Mathf.InverseLerp(4f, 8f, speedMagnitude));
    }

    private static SpeedProfile InterpolateProfile(SpeedProfile first, SpeedProfile second, float blend)
    {
        return new SpeedProfile
        {
            horizontalAmplitude = Mathf.Lerp(first.horizontalAmplitude, second.horizontalAmplitude, blend),
            verticalAmplitude = Mathf.Lerp(first.verticalAmplitude, second.verticalAmplitude, blend),
            waveSpeed = Mathf.Lerp(first.waveSpeed, second.waveSpeed, blend),
            desaturation = Mathf.Lerp(first.desaturation, second.desaturation, blend),
            coldTintStrength = Mathf.Lerp(first.coldTintStrength, second.coldTintStrength, blend)
        };
    }

    private sealed class RewindFullscreenPass : ScriptableRenderPass
    {
        private Material material;

#if URP_COMPATIBILITY_MODE
        private RTHandle copiedColor;
#endif

        public RewindFullscreenPass(string featureName)
        {
            profilingSampler = new ProfilingSampler($"{featureName} Rewind Fullscreen Pass");
        }

        public void Setup(Material passMaterial)
        {
            material = passMaterial;
        }

#if URP_COMPATIBILITY_MODE
#pragma warning disable CS0618
        public override void OnCameraSetup(CommandBuffer cmd, ref RenderingData renderingData)
        {
            var descriptor = renderingData.cameraData.cameraTargetDescriptor;
            descriptor.msaaSamples = 1;
            descriptor.depthStencilFormat = GraphicsFormat.None;
            RenderingUtils.ReAllocateHandleIfNeeded(
                ref copiedColor,
                descriptor,
                FilterMode.Bilinear,
                TextureWrapMode.Clamp,
                name: "_RewindFullscreenColorCopy");
        }

        public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
        {
            if (material == null || copiedColor == null)
            {
                return;
            }

            var commandBuffer = CommandBufferPool.Get("Rewind Fullscreen Distortion");
            using (new ProfilingScope(commandBuffer, profilingSampler))
            {
                var cameraColor = renderingData.cameraData.renderer.cameraColorTargetHandle;
                Blitter.BlitCameraTexture(commandBuffer, cameraColor, copiedColor);
                Blitter.BlitCameraTexture(commandBuffer, copiedColor, cameraColor, material, 0);
            }

            context.ExecuteCommandBuffer(commandBuffer);
            CommandBufferPool.Release(commandBuffer);
        }
#pragma warning restore CS0618
#endif

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            if (material == null)
            {
                return;
            }

            var resources = frameData.Get<UniversalResourceData>();
            var cameraData = frameData.Get<UniversalCameraData>();
            if (cameraData.camera.cameraType != CameraType.Game || !resources.activeColorTexture.IsValid())
            {
                return;
            }

            // 防御：正常路径下 ConfigureInput(ScriptableRenderPassInput.Color) 已保证活动目标是
            // 中间颜色纹理；若其它 Renderer Feature 提前把活动目标切到 backbuffer（无完整描述符），
            // 这里跳过而不是抛出，避免整帧 render graph 被丢弃。
            if (resources.isActiveTargetBackBuffer)
            {
                return;
            }

            var temporaryDescriptor = renderGraph.GetTextureDesc(resources.activeColorTexture);
            temporaryDescriptor.name = "_RewindFullscreenColorCopy";
            temporaryDescriptor.clearBuffer = false;

            var colorCopy = renderGraph.CreateTexture(temporaryDescriptor);
            renderGraph.AddBlitPass(
                resources.activeColorTexture,
                colorCopy,
                Vector2.one,
                Vector2.zero,
                passName: "Copy Color For Rewind Distortion");

            var parameters = new RenderGraphUtils.BlitMaterialParameters(
                colorCopy,
                resources.activeColorTexture,
                material,
                0);
            renderGraph.AddBlitPass(parameters, "Rewind Fullscreen Distortion");
        }

        public void Dispose()
        {
#if URP_COMPATIBILITY_MODE
            copiedColor?.Release();
#endif
        }
    }
}
