using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

public class FxBuffersFeature : ScriptableRendererFeature
{
    [System.Serializable]
    public class Settings
    {
        public RenderPassEvent passEvent = RenderPassEvent.AfterRenderingTransparents;
        [Min(1f)] public float pixelsPerUnit = 32f;

        [Header("Density")]
        public bool density = true;
        [Range(0f, 1f)] public float threshold = 0.12f;
        [Range(0f, 1f)] public float softness = 0.1f;
        [Range(0, 16)] public int steps = 3;
        public Color tint = Color.white;
        public bool useOcclusion;
        public string occludeAboveSortingLayer = "Default";

        [Header("Union")]
        public bool union = true;
        [Tooltip("1 = плотности складываются, 4 = мягкий максимум, 16 = почти чистый максимум")]
        [Range(1f, 16f)] public float unionSharpness = 4f;

        [Header("Dust")]
        [Tooltip("Маска твёрдого для пыли на верхних гранях (материалы Eliza/Sprite Lit с галочкой Dust)")]
        public bool dust = true;

        [Header("Distortion")]
        public bool distortion = true;
        public bool snapToPixels = true;
        [Range(0.25f, 1f)] public float distortionScale = 0.5f;
    }

    [SerializeField] private Shader shader;
    [SerializeField] private Settings settings = new();

    private Material _material;
    private FxPass _pass;
    private UnionPass _unionPass;
    private SolidPass _solidPass;

    public override void Create()
    {
        _solidPass?.Release();
        _solidPass = new SolidPass
        {
            renderPassEvent = RenderPassEvent.BeforeRenderingOpaques,
            requiresIntermediateTexture = true
        };

        _unionPass?.Release();
        _unionPass = new UnionPass
        {
            renderPassEvent = RenderPassEvent.BeforeRenderingOpaques,
            settings = settings,
            requiresIntermediateTexture = true
        };

        if (!shader)
            shader = Shader.Find("Hidden/Eliza/FxComposite");
        if (!shader)
        {
            _pass = null;
            return;
        }

        CoreUtils.Destroy(_material);
        _material = CoreUtils.CreateEngineMaterial(shader);
        _pass = new FxPass
        {
            renderPassEvent = settings.passEvent,
            settings = settings,
            material = _material,
            requiresIntermediateTexture = true
        };
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        if (settings.dust)
            renderer.EnqueuePass(_solidPass);
        else
            Shader.SetGlobalVector(SolidPass.ParamsId, Vector4.zero);
        if (settings.union)
            renderer.EnqueuePass(_unionPass);
        else
            Shader.SetGlobalVector(UnionPass.ParamsId, Vector4.zero);
        if (_pass != null)
            renderer.EnqueuePass(_pass);
    }

    protected override void Dispose(bool disposing)
    {
        CoreUtils.Destroy(_material);
        _unionPass?.Release();
        _solidPass?.Release();
        Shader.SetGlobalVector(UnionPass.ParamsId, Vector4.zero);
        Shader.SetGlobalVector(SolidPass.ParamsId, Vector4.zero);
    }

    private class SolidPass : ScriptableRenderPass
    {
        public static readonly int ParamsId = Shader.PropertyToID("_FxSolidParams");
        private static readonly int TexId = Shader.PropertyToID("_FxSolidTex");
        private static readonly List<ShaderTagId> Tags = new() { new ShaderTagId("FxSolid") };

        private readonly Dictionary<Camera, RTHandle> _handles = new();

        private class PassData
        {
            public RendererListHandle list;
        }

        public void Release()
        {
            foreach (var handle in _handles.Values)
                handle?.Release();
            _handles.Clear();
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            var cameraData = frameData.Get<UniversalCameraData>();
            var renderingData = frameData.Get<UniversalRenderingData>();
            var lightData = frameData.Get<UniversalLightData>();

            var camera = cameraData.camera;
            var desc = cameraData.cameraTargetDescriptor;
            var rtDesc = new RenderTextureDescriptor(desc.width, desc.height, GraphicsFormat.R8_UNorm, 0);
            _handles.TryGetValue(camera, out var handle);
            RenderingUtils.ReAllocateHandleIfNeeded(ref handle, rtDesc, FilterMode.Point, TextureWrapMode.Clamp, name: "_FxSolid");
            _handles[camera] = handle;
            var target = renderGraph.ImportTexture(handle);

            var drawing = RenderingUtils.CreateDrawingSettings(Tags, renderingData, cameraData, lightData, SortingCriteria.CommonTransparent);
            var list = renderGraph.CreateRendererList(new RendererListParams(renderingData.cullResults, drawing, new FilteringSettings(RenderQueueRange.all)));

            using var builder = renderGraph.AddRasterRenderPass<PassData>("FxSolid Draw", out var data);
            data.list = list;
            builder.UseRendererList(list);
            builder.SetRenderAttachment(target, 0);
            builder.AllowGlobalStateModification(true);
            builder.SetGlobalTextureAfterPass(target, TexId);
            builder.SetRenderFunc(static (PassData d, RasterGraphContext ctx) =>
            {
                ctx.cmd.ClearRenderTarget(false, true, Color.clear);
                ctx.cmd.SetGlobalVector(ParamsId, new Vector4(1f, 0f, 0f, 0f));
                ctx.cmd.DrawRendererList(d.list);
            });
        }
    }

    private class UnionPass : ScriptableRenderPass
    {
        public Settings settings;

        public static readonly int ParamsId = Shader.PropertyToID("_FxUnionParams");
        private static readonly int TexId = Shader.PropertyToID("_FxUnionTex");
        private static readonly List<ShaderTagId> Tags = new() { new ShaderTagId("FxUnion") };

        private readonly Dictionary<Camera, RTHandle> _handles = new();

        private class PassData
        {
            public RendererListHandle list;
            public Vector4 parameters;
        }

        public void Release()
        {
            foreach (var handle in _handles.Values)
                handle?.Release();
            _handles.Clear();
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            var resourceData = frameData.Get<UniversalResourceData>();
            var cameraData = frameData.Get<UniversalCameraData>();
            var renderingData = frameData.Get<UniversalRenderingData>();
            var lightData = frameData.Get<UniversalLightData>();

            var camera = cameraData.camera;
            var desc = cameraData.cameraTargetDescriptor;
            var rtDesc = new RenderTextureDescriptor(desc.width, desc.height, GraphicsFormat.R16G16_SFloat, 0);
            _handles.TryGetValue(camera, out var handle);
            RenderingUtils.ReAllocateHandleIfNeeded(ref handle, rtDesc, FilterMode.Point, TextureWrapMode.Clamp, name: "_FxUnion");
            _handles[camera] = handle;
            var target = renderGraph.ImportTexture(handle);

            var drawing = RenderingUtils.CreateDrawingSettings(Tags, renderingData, cameraData, lightData, SortingCriteria.CommonTransparent);
            var list = renderGraph.CreateRendererList(new RendererListParams(renderingData.cullResults, drawing, new FilteringSettings(RenderQueueRange.all)));

            using var builder = renderGraph.AddRasterRenderPass<PassData>("FxUnion Draw", out var data);
            data.list = list;
            data.parameters = new Vector4(resourceData.isActiveTargetBackBuffer ? 0f : 1f, settings.unionSharpness, 0, 0);
            builder.UseRendererList(list);
            builder.SetRenderAttachment(target, 0);
            builder.AllowGlobalStateModification(true);
            builder.SetGlobalTextureAfterPass(target, TexId);
            builder.SetRenderFunc(static (PassData d, RasterGraphContext ctx) =>
            {
                ctx.cmd.ClearRenderTarget(false, true, Color.clear);
                ctx.cmd.SetGlobalVector(ParamsId, d.parameters);
                ctx.cmd.DrawRendererList(d.list);
            });
        }
    }

    private class FxPass : ScriptableRenderPass
    {
        public Settings settings;
        public Material material;

        private static readonly List<ShaderTagId> DensityTags = new() { new ShaderTagId("FxDensity") };
        private static readonly List<ShaderTagId> DistortionTags = new() { new ShaderTagId("FxDistortion") };
        private static readonly List<ShaderTagId> OccluderTags = new()
        {
            new ShaderTagId("Universal2D"),
            new ShaderTagId("UniversalForward"),
            new ShaderTagId("SRPDefaultUnlit")
        };

        private static readonly int OccluderTexId = Shader.PropertyToID("_OccluderTex");
        private static readonly int UseOcclusionId = Shader.PropertyToID("_UseOcclusion");
        private static readonly int ThresholdId = Shader.PropertyToID("_Threshold");
        private static readonly int SoftnessId = Shader.PropertyToID("_Softness");
        private static readonly int StepsId = Shader.PropertyToID("_Steps");
        private static readonly int TintId = Shader.PropertyToID("_Tint");
        private static readonly int DistortTexId = Shader.PropertyToID("_DistortTex");
        private static readonly int WorldToUVId = Shader.PropertyToID("_WorldToUV");
        private static readonly int PixelUVId = Shader.PropertyToID("_PixelUV");

        private class DrawData
        {
            public RendererListHandle list;
        }

        private class DensityData
        {
            public TextureHandle source;
            public TextureHandle occluder;
            public bool useOcclusion;
            public Material material;
        }

        private class CopyData
        {
            public TextureHandle source;
        }

        private class DistortData
        {
            public TextureHandle source;
            public TextureHandle distortion;
            public Material material;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            var resourceData = frameData.Get<UniversalResourceData>();
            var cameraData = frameData.Get<UniversalCameraData>();
            var renderingData = frameData.Get<UniversalRenderingData>();
            var lightData = frameData.Get<UniversalLightData>();

            if (cameraData.cameraType == CameraType.Preview || cameraData.cameraType == CameraType.Reflection)
                return;
            if (resourceData.isActiveTargetBackBuffer)
                return;

            var camera = cameraData.camera;
            var desc = cameraData.cameraTargetDescriptor;
            Vector2Int gameRes = GameResolution(camera, desc);

            if (settings.density)
                RecordDensity(renderGraph, resourceData, cameraData, renderingData, lightData, gameRes);
            if (settings.distortion)
                RecordDistortion(renderGraph, resourceData, cameraData, renderingData, lightData, camera, desc, gameRes);
        }

        private Vector2Int GameResolution(Camera camera, RenderTextureDescriptor desc)
        {
            if (!camera.orthographic)
                return new Vector2Int(desc.width, desc.height);
            int h = Mathf.Max(1, Mathf.RoundToInt(camera.orthographicSize * 2f * settings.pixelsPerUnit));
            int w = Mathf.Max(1, Mathf.RoundToInt(h * camera.aspect));
            return new Vector2Int(Mathf.Min(w, desc.width), Mathf.Min(h, desc.height));
        }

        private RendererListHandle List(RenderGraph renderGraph, List<ShaderTagId> tags, UniversalRenderingData renderingData, UniversalCameraData cameraData, UniversalLightData lightData, FilteringSettings filtering)
        {
            var drawing = RenderingUtils.CreateDrawingSettings(tags, renderingData, cameraData, lightData, SortingCriteria.CommonTransparent);
            var param = new RendererListParams(renderingData.cullResults, drawing, filtering);
            return renderGraph.CreateRendererList(param);
        }

        private void Draw(RenderGraph renderGraph, string name, RendererListHandle list, TextureHandle target)
        {
            using var builder = renderGraph.AddRasterRenderPass<DrawData>(name, out var data);
            data.list = list;
            builder.UseRendererList(list);
            builder.SetRenderAttachment(target, 0);
            builder.SetRenderFunc(static (DrawData d, RasterGraphContext ctx) => ctx.cmd.DrawRendererList(d.list));
        }

        private void RecordDensity(RenderGraph renderGraph, UniversalResourceData resourceData, UniversalCameraData cameraData, UniversalRenderingData renderingData, UniversalLightData lightData, Vector2Int gameRes)
        {
            var texDesc = new TextureDesc(gameRes.x, gameRes.y)
            {
                name = "_FxDensity",
                colorFormat = GraphicsFormat.R16G16B16A16_SFloat,
                clearBuffer = true,
                clearColor = Color.clear,
                filterMode = FilterMode.Point,
                msaaSamples = MSAASamples.None
            };
            var densityTex = renderGraph.CreateTexture(texDesc);
            var filtering = new FilteringSettings(RenderQueueRange.all);
            Draw(renderGraph, "FxDensity Draw", List(renderGraph, DensityTags, renderingData, cameraData, lightData, filtering), densityTex);

            var occluder = TextureHandle.nullHandle;
            if (settings.useOcclusion)
            {
                texDesc.name = "_FxDensityOccluder";
                texDesc.colorFormat = GraphicsFormat.R8G8B8A8_UNorm;
                occluder = renderGraph.CreateTexture(texDesc);
                short lo = (short)(SortingLayer.GetLayerValueFromName(settings.occludeAboveSortingLayer) + 1);
                var occFiltering = new FilteringSettings(RenderQueueRange.transparent)
                {
                    sortingLayerRange = new SortingLayerRange(lo, short.MaxValue)
                };
                Draw(renderGraph, "FxDensity Occluders", List(renderGraph, OccluderTags, renderingData, cameraData, lightData, occFiltering), occluder);
            }

            material.SetFloat(ThresholdId, settings.threshold);
            material.SetFloat(SoftnessId, settings.softness);
            material.SetFloat(StepsId, settings.steps);
            material.SetColor(TintId, settings.tint);

            using var builder = renderGraph.AddRasterRenderPass<DensityData>("FxDensity Composite", out var data);
            data.source = densityTex;
            data.material = material;
            data.useOcclusion = settings.useOcclusion;
            data.occluder = occluder;
            builder.UseTexture(densityTex);
            if (settings.useOcclusion)
                builder.UseTexture(occluder);
            builder.SetRenderAttachment(resourceData.activeColorTexture, 0);
            builder.SetRenderFunc(static (DensityData d, RasterGraphContext ctx) =>
            {
                d.material.SetFloat(UseOcclusionId, d.useOcclusion ? 1f : 0f);
                if (d.useOcclusion)
                    d.material.SetTexture(OccluderTexId, d.occluder);
                Blitter.BlitTexture(ctx.cmd, d.source, new Vector4(1, 1, 0, 0), d.material, 0);
            });
        }

        private void RecordDistortion(RenderGraph renderGraph, UniversalResourceData resourceData, UniversalCameraData cameraData, UniversalRenderingData renderingData, UniversalLightData lightData, Camera camera, RenderTextureDescriptor desc, Vector2Int gameRes)
        {
            int w = Mathf.Max(1, Mathf.RoundToInt(desc.width * settings.distortionScale));
            int h = Mathf.Max(1, Mathf.RoundToInt(desc.height * settings.distortionScale));
            var distortDesc = new TextureDesc(w, h)
            {
                name = "_FxDistortion",
                colorFormat = GraphicsFormat.R16G16_SFloat,
                clearBuffer = true,
                clearColor = Color.clear,
                filterMode = FilterMode.Bilinear,
                msaaSamples = MSAASamples.None
            };
            var distortTex = renderGraph.CreateTexture(distortDesc);
            var filtering = new FilteringSettings(RenderQueueRange.all);
            Draw(renderGraph, "FxDistortion Draw", List(renderGraph, DistortionTags, renderingData, cameraData, lightData, filtering), distortTex);

            var colorDesc = renderGraph.GetTextureDesc(resourceData.activeColorTexture);
            colorDesc.name = "_FxDistortionSource";
            colorDesc.clearBuffer = false;
            colorDesc.msaaSamples = MSAASamples.None;
            colorDesc.depthBufferBits = DepthBits.None;
            var copy = renderGraph.CreateTexture(colorDesc);

            using (var builder = renderGraph.AddRasterRenderPass<CopyData>("FxDistortion Copy", out var data))
            {
                data.source = resourceData.activeColorTexture;
                builder.UseTexture(data.source);
                builder.SetRenderAttachment(copy, 0);
                builder.SetRenderFunc(static (CopyData d, RasterGraphContext ctx) =>
                    Blitter.BlitTexture(ctx.cmd, d.source, new Vector4(1, 1, 0, 0), 0, false));
            }

            float viewH = camera.orthographic ? camera.orthographicSize * 2f : 10f;
            float viewW = viewH * camera.aspect;
            material.SetVector(WorldToUVId, new Vector4(1f / viewW, 1f / viewH, 0, 0));
            material.SetVector(PixelUVId, new Vector4(1f / gameRes.x, 1f / gameRes.y, settings.snapToPixels && camera.orthographic ? 1f : 0f, 0));

            using (var builder = renderGraph.AddRasterRenderPass<DistortData>("FxDistortion Composite", out var data))
            {
                data.source = copy;
                data.distortion = distortTex;
                data.material = material;
                builder.UseTexture(copy);
                builder.UseTexture(distortTex);
                builder.SetRenderAttachment(resourceData.activeColorTexture, 0);
                builder.SetRenderFunc(static (DistortData d, RasterGraphContext ctx) =>
                {
                    d.material.SetTexture(DistortTexId, d.distortion);
                    Blitter.BlitTexture(ctx.cmd, d.source, new Vector4(1, 1, 0, 0), d.material, 1);
                });
            }
        }
    }
}
