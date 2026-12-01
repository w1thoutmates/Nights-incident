using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

public sealed class InteractionOutlineFeature : ScriptableRendererFeature
{
    [SerializeField] private Shader outlineShader;
    [SerializeField, ColorUsage(false)] private Color outlineColor = new Color(1f, 0.94f, 0.76f);
    [SerializeField, Range(1f, 5f)] private float thickness = 2f;

    private Material _material;
    private OutlinePass _pass;

    public override void Create()
    {
        CoreUtils.Destroy(_material);
        _material = outlineShader ? CoreUtils.CreateEngineMaterial(outlineShader) : null;
        _pass = new OutlinePass
        {
            renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing,
            requiresIntermediateTexture = true
        };
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        Camera camera = renderingData.cameraData.camera;
        if (!_material || camera.cameraType != CameraType.Game ||
            !camera.TryGetComponent(out InteractionSystem interaction) ||
            !interaction.isActiveAndEnabled || interaction.OutlineRenderers.Count == 0)
            return;

        _material.SetColor("_OutlineColor", outlineColor);
        _material.SetFloat("_Thickness", thickness);
        _pass.Setup(_material, interaction.OutlineRenderers);
        renderer.EnqueuePass(_pass);
    }

    protected override void Dispose(bool disposing)
    {
        CoreUtils.Destroy(_material);
        _material = null;
    }

    private sealed class OutlinePass : ScriptableRenderPass
    {
        private static readonly Vector4 FullTexture = new Vector4(1f, 1f, 0f, 0f);
        private IReadOnlyList<Renderer> _renderers;
        private Material _material;

        private sealed class MaskData
        {
            public IReadOnlyList<Renderer> Renderers;
            public Material Material;
            public int CullingMask;
        }

        private sealed class CompositeData
        {
            public TextureHandle Mask;
            public Material Material;
        }

        public void Setup(Material material, IReadOnlyList<Renderer> renderers)
        {
            _material = material;
            _renderers = renderers;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            var resources = frameData.Get<UniversalResourceData>();
            var camera = frameData.Get<UniversalCameraData>().camera;
            TextureHandle depth = resources.activeDepthTexture;

            // Match camera depth dimensions and MSAA for hardware depth testing.
            TextureDesc maskDesc = renderGraph.GetTextureDesc(depth);
            maskDesc.name = "Interaction silhouette";
            maskDesc.format = GraphicsFormat.R8G8B8A8_UNorm;
            maskDesc.bindTextureMS = false;
            maskDesc.clearBuffer = true;
            maskDesc.clearColor = Color.clear;
            TextureHandle mask = renderGraph.CreateTexture(maskDesc);

            using (var builder = renderGraph.AddRasterRenderPass<MaskData>("Interaction silhouette", out var data))
            {
                data.Renderers = _renderers;
                data.Material = _material;
                data.CullingMask = camera.cullingMask;
                builder.SetRenderAttachment(mask, 0, AccessFlags.Write);
                builder.SetRenderAttachmentDepth(depth, AccessFlags.Read);
                builder.SetRenderFunc(static (MaskData pass, RasterGraphContext context) => DrawMask(pass, context.cmd));
            }

            using (var builder = renderGraph.AddRasterRenderPass<CompositeData>("Interaction outline", out var data))
            {
                data.Mask = mask;
                data.Material = _material;
                builder.UseTexture(mask, AccessFlags.Read);
                builder.SetRenderAttachment(resources.activeColorTexture, 0, AccessFlags.ReadWrite);
                builder.SetRenderFunc(static (CompositeData pass, RasterGraphContext context) =>
                    Blitter.BlitTexture(context.cmd, pass.Mask, FullTexture, pass.Material, 1));
            }
        }

        private static void DrawMask(MaskData pass, RasterCommandBuffer command)
        {
            foreach (Renderer renderer in pass.Renderers)
            {
                if (!renderer || !renderer.enabled || renderer.forceRenderingOff ||
                    !renderer.gameObject.activeInHierarchy ||
                    renderer.shadowCastingMode == ShadowCastingMode.ShadowsOnly ||
                    (pass.CullingMask & (1 << renderer.gameObject.layer)) == 0)
                    continue;

                Mesh mesh = null;
                if (renderer is SkinnedMeshRenderer skinned) mesh = skinned.sharedMesh;
                else if (renderer is MeshRenderer && renderer.TryGetComponent(out MeshFilter filter))
                    mesh = filter.sharedMesh;

                if (!mesh) continue;
                for (int submesh = 0; submesh < mesh.subMeshCount; submesh++)
                    command.DrawRenderer(renderer, pass.Material, submesh, 0);
            }
        }
    }
}
