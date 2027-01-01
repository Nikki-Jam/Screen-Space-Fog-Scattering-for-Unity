using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.Scripting;
using UnityEngine.Scripting.APIUpdating;

namespace NikkiJam.SSVLS
{
    public enum ScatteringResolution { Full, Half, Quarter }
    public enum ScatteringView { Final, VolumetricLight, ScatteredLight, Difference }
    [Serializable] public sealed class ResolutionParameter : VolumeParameter<ScatteringResolution>
    { public ResolutionParameter(ScatteringResolution value) : base(value) { } }
    [Serializable] public sealed class ViewParameter : VolumeParameter<ScatteringView>
    { public ViewParameter(ScatteringView value) : base(value) { } }

    [Serializable, Preserve, VolumeComponentMenu("Nikki Jam/Screen Space Volumetric Light Scattering")]
    [SupportedOnRenderPipeline(typeof(HDRenderPipelineAsset))]
    [MovedFrom(true, "NikkiJam.SSFS", "NikkiJam.SSFS.Runtime", "ScreenSpaceFogScattering")]
    public sealed class ScreenSpaceVolumetricLightScattering : CustomPostProcessVolumeComponent, IPostProcessComponent
    {
        public const string ShaderResource = "NikkiJam/ScreenSpaceVolumetricLightScattering";
        public static readonly string[] PassNames = { "Extract", "Scatter", "Composite", "Preview", "Denoise" };
        [Header("Volumetric Light")]
        [Tooltip("0-1 blends into scattered HDRP volumetric lighting; above 1 boosts the scattered layer without removing the original light more than once. Zero bypasses the effect, including previews.")]
        public ClampedFloatParameter intensity = new ClampedFloatParameter(0f, 0f, 4f);
        [Tooltip("Halo support radius in full-resolution camera pixels. The original beam core retains its brightness as this radius grows. Zero is an exact bypass in Final view.")]
        public ClampedFloatParameter spread = new ClampedFloatParameter(16f, 0f, 128f);
        [Tooltip("1 replaces the original volumetric segment with the core-preserving scattered result; 0 adds that result. The beam core is retained in both modes. This is an artistic effect, not energy-conserving redistribution.")]
        public ClampedFloatParameter redistribution = new ClampedFloatParameter(1f, 0f, 1f);
        [Tooltip("Colors only the scattered volumetric light.")]
        public ColorParameter tint = new ColorParameter(Color.white, false, false, true);
        [Tooltip("Exclude integrated volumetric light between the camera and this distance, in meters.")]
        public MinFloatParameter startDistance = new MinFloatParameter(0f, 0f);
        [Tooltip("Limit the sampled light segment, in meters. Also limited by the surface depth and HDRP volumetric buffer range.")]
        public MinFloatParameter maxDistance = new MinFloatParameter(128f, 0.1f);
        [Tooltip("Include volumetric light in front of sky pixels. This does not sample sky color.")]
        public BoolParameter affectSky = new BoolParameter(true);
        [Header("Occlusion")]
        [Tooltip("Suppress halo transfer across foreground blockers visible in camera depth. Dark beam edges are not treated as occluders. The original beam core is retained. Hidden blockers need HDRP's own volumetric shadows.")]
        public ClampedFloatParameter shadowPreservation = new ClampedFloatParameter(0.85f, 0f, 1f);
        [Tooltip("Depth difference in meters at which cross-surface scattering is strongly rejected. Smaller values preserve silhouettes more strictly.")]
        public ClampedFloatParameter depthTolerance = new ClampedFloatParameter(0.5f, 0.01f, 10f);
        [Tooltip("Check three points along each sample path against the original camera depth. Reduces cross-obstacle leakage; thin obstacles can still be missed.")]
        public BoolParameter obstacleChecks = new BoolParameter(true);
        [Header("Quality")]
        public ResolutionParameter resolution = new ResolutionParameter(ScatteringResolution.Half);
        [Tooltip("Circular volumetric sampling quality. Together with Iterations, selects 32-96 samples per working pixel.")]
        public NoInterpClampedIntParameter samples = new NoInterpClampedIntParameter(8, 4, 16);
        [Tooltip("Sampling refinement level. Each level above 1 adds 16 circular samples, up to 96 total; it does not repeatedly blur the beam core.")]
        public NoInterpClampedIntParameter iterations = new NoInterpClampedIntParameter(2, 1, 3);
        [Tooltip("Maximum width or height of each working buffer, in pixels. Caps GPU memory and filtering work.")]
        public NoInterpClampedIntParameter maxBufferSize = new NoInterpClampedIntParameter(768, 256, 2048);
        [Header("Preview")]
        public ViewParameter debugView = new ViewParameter(ScatteringView.Final);
        public BoolParameter showInSceneView = new BoolParameter(true);

        public override CustomPostProcessInjectionPoint injectionPoint => CustomPostProcessInjectionPoint.BeforePostProcess;
        public override bool visibleInSceneView => showInSceneView.value;
        const GraphicsFormat Format = GraphicsFormat.R16G16B16A16_SFloat;
        public static bool SupportsRGBA16F => SystemInfo.IsFormatSupported(Format,
            GraphicsFormatUsage.Render | GraphicsFormatUsage.Sample | GraphicsFormatUsage.Linear);
        static readonly int Scene = Shader.PropertyToID("_NJVLScene");
        static readonly int Input = Shader.PropertyToID("_NJVLInput");
        static readonly int A = Shader.PropertyToID("_NJVLBufferA");
        static readonly int B = Shader.PropertyToID("_NJVLBufferB");
        static readonly int Light = Shader.PropertyToID("_NJVLLight");
        static readonly int Filter = Shader.PropertyToID("_NJVLFilter");
        static readonly int Axis = Shader.PropertyToID("_NJVLAxis");
        static readonly int Size = Shader.PropertyToID("_NJVLSize");
        static readonly int Tint = Shader.PropertyToID("_NJVLTint");
        static readonly int Shadow = Shader.PropertyToID("_NJVLShadow");
        Material material;
        MaterialPropertyBlock block;
        public bool IsActive() => material != null && intensity.value > 0f &&
            (spread.value > 0f || debugView.value != ScatteringView.Final);
        public override void Setup()
        {
            CoreUtils.Destroy(material);
            material = null;
            var shader = Resources.Load<Shader>(ShaderResource);
            if (!shader || !shader.isSupported || !SupportsRGBA16F)
            {
                Debug.LogWarning("Nikki Jam SSVLS: shader or RGBA16F filtering unavailable.");
                return;
            }
            material = CoreUtils.CreateEngineMaterial(shader);
            block = new MaterialPropertyBlock();
        }
        public override void Cleanup()
        {
            CoreUtils.Destroy(material);
            material = null;
            block = null;
        }
        static void Allocate(CommandBuffer cmd, int id, int w, int h)
        {
            var desc = new RenderTextureDescriptor(w, h, Format, GraphicsFormat.None)
            {
                dimension = TextureXR.dimension, volumeDepth = TextureXR.slices,
                msaaSamples = 1, useMipMap = false, autoGenerateMips = false,
                useDynamicScale = false, enableRandomWrite = false
            };
            cmd.GetTemporaryRT(id, desc, FilterMode.Point);
        }
        void Draw(CommandBuffer cmd, int id, int w, int h, int pass)
            => HDUtils.DrawFullScreen(cmd, new Rect(0, 0, w, h), material,
                new RenderTargetIdentifier(id), block, pass);
        public override void Render(CommandBuffer cmd, HDCamera camera, RTHandle source, RTHandle destination)
        {
            var fog = camera.volumeStack.GetComponent<Fog>();
            bool available = camera.frameSettings.IsEnabled(FrameSettingsField.AtmosphericScattering) &&
                camera.frameSettings.IsEnabled(FrameSettingsField.Volumetrics) &&
                fog != null && fog.enabled.value && fog.enableVolumetricFog.value;
            // Never read a stale VBuffer when volumetrics are disabled on this camera.
            if (!IsActive() || !available || maxDistance.value <= startDistance.value)
            {
                HDUtils.BlitCameraTexture(cmd, source, destination);
                return;
            }
            var viewport = source.rtHandleProperties.currentViewportSize;
            int count = Mathf.Clamp(iterations.value, 1, 3);
            float radius = spread.value;
            // Honor the requested resolution independently of halo radius.
            float divisor = 1 << Mathf.Clamp((int)resolution.value, 0, 2);
            int w = Mathf.Max(1, Mathf.CeilToInt(viewport.x / divisor));
            int h = Mathf.Max(1, Mathf.CeilToInt(viewport.y / divisor));
            float budgetScale = Mathf.Min(1f, (float)maxBufferSize.value / Mathf.Max(w, h));
            w = Mathf.Max(1, Mathf.FloorToInt(w * budgetScale));
            h = Mathf.Max(1, Mathf.FloorToInt(h * budgetScale));
            int filterSamples = Mathf.Clamp(samples.value * 4 + (count - 1) * 16, 32, 96);
            block.Clear();
            block.SetTexture(Scene, source.rt);
            block.SetVector(Light, new Vector4(intensity.value, startDistance.value, maxDistance.value, affectSky.value ? 1f : 0f));
            block.SetVector(Filter, new Vector4(depthTolerance.value, filterSamples, obstacleChecks.value ? 1f : 0f, redistribution.value));
            block.SetVector(Size, new Vector4(w, h, 1f / w, 1f / h));
            block.SetVector(Shadow, new Vector4(shadowPreservation.value, Mathf.SmoothStep(0f, 1f, spread.value / 2f), 1, 0));
            Color color = tint.value;
            block.SetVector(Tint, new Vector4(color.r, color.g, color.b, (float)debugView.value));
            if (debugView.value == ScatteringView.VolumetricLight)
            {
                HDUtils.DrawFullScreen(cmd, material, destination, block, 3);
                return;
            }
            Allocate(cmd, A, w, h);
            Allocate(cmd, B, w, h);
            block.SetVector(Axis, new Vector4(radius / Mathf.Max(1, viewport.x), radius / Mathf.Max(1, viewport.y), 0, 0));
            Draw(cmd, A, w, h, 1);
            cmd.SetGlobalTexture(Input, new RenderTargetIdentifier(A));
            float smoothing = Mathf.Max(1f, radius / Mathf.Sqrt(filterSamples) * 0.65f);
            block.SetVector(Axis, new Vector4(smoothing / Mathf.Max(1, viewport.x), 0, 0, 0));
            Draw(cmd, B, w, h, 4);
            cmd.SetGlobalTexture(Input, new RenderTargetIdentifier(B));
            block.SetVector(Axis, new Vector4(0, smoothing / Mathf.Max(1, viewport.y), 0, 0));
            Draw(cmd, A, w, h, 4);
            cmd.SetGlobalTexture(Input, new RenderTargetIdentifier(A));
            HDUtils.DrawFullScreen(cmd, material, destination, block, 2);
            cmd.ReleaseTemporaryRT(B);
            cmd.ReleaseTemporaryRT(A);
        }
    }
}
