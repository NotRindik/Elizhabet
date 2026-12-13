using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

public class ImpactFramesFeature : ScriptableRendererFeature
{
    [SerializeField] private Shader shader;
    [SerializeField] private RenderPassEvent passEvent = RenderPassEvent.AfterRenderingTransparents;
    [SerializeField] private bool onlyMainCamera = true;

    private static readonly int AmountId = Shader.PropertyToID("_ImpactAmount");

    private Material _material;
    private ImpactPass _pass;

    public override void Create()
    {
        if (shader == null)
            shader = Shader.Find("Hidden/ImpactFrames");
        if (shader == null)
        {
            _pass = null;
            return;
        }

        CoreUtils.Destroy(_material);
        _material = CoreUtils.CreateEngineMaterial(shader);
        _pass = new ImpactPass(_material) { renderPassEvent = passEvent };
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        if (_pass == null || Shader.GetGlobalFloat(AmountId) <= 0f)
            return;
        var camera = renderingData.cameraData.camera;
        if (renderingData.cameraData.cameraType != CameraType.Game)
            return;
        if (onlyMainCamera && !camera.CompareTag("MainCamera"))
            return;
        renderer.EnqueuePass(_pass);
    }

    protected override void Dispose(bool disposing)
    {
        CoreUtils.Destroy(_material);
    }

    private class ImpactPass : ScriptableRenderPass
    {
        private readonly Material _material;

        public ImpactPass(Material material)
        {
            _material = material;
            requiresIntermediateTexture = true;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            var resourceData = frameData.Get<UniversalResourceData>();
            if (resourceData.isActiveTargetBackBuffer)
                return;

            var source = resourceData.activeColorTexture;
            var desc = renderGraph.GetTextureDesc(source);
            desc.name = "_ImpactFrames";
            desc.clearBuffer = false;
            var destination = renderGraph.CreateTexture(desc);

            renderGraph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(source, destination, _material, 0), "Impact Frames");
            resourceData.cameraColor = destination;
        }
    }
}
