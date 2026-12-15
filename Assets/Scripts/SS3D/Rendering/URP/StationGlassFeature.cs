using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace SS3D.Rendering.URP
{
    /// <summary>
    /// Draws the Transmit pass of every <c>SS3D/Station Glass</c> pane (what is behind it, filtered) in one sweep, back to
    /// front, just before URP's transparent pass draws their Surface passes. Inside the transparent pass a pane's two
    /// passes ran back to back, so every sorted pane switched shader twice: 557 SetPass calls and ~3.7 ms a frame with
    /// BoxStation's glass airlocks in view (2026-12-14). The glass stencil keeps one layer per pixel in either order
    /// (<c>StationGlass.shader</c>), so panes over panes look as before. What does change: a transparent thing behind a pane
    /// (smoke, fire, a hologram) is drawn after the pane's filter, so the glass no longer tints or dims it; the film still
    /// covers it. Without this feature on the renderer, glass draws its Surface alone, untinted.
    /// </summary>
    public sealed class StationGlassFeature : ScriptableRendererFeature
    {
        /// <summary>The Transmit pass's LightMode. No URP pass draws it: only this sweep does.</summary>
        // A string, not a static ShaderTagId: making one calls Shader.TagToID, which Unity refuses while it deserializes the
        // renderer asset (where a static initializer would run). The failed type then breaks the whole renderer.
        public const string TransmitLightMode = "StationGlassTransmit";

        private TransmitPass _pass;

        public override void Create()
        {
            _pass = new TransmitPass();
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            renderer.EnqueuePass(_pass);
        }

        private sealed class TransmitPass : ScriptableRenderPass
        {
            private readonly ShaderTagId _transmitTag;

            // Built in Create(), which URP calls from OnEnable, OnValidate and the renderer's constructor.
            public TransmitPass()
            {
                _transmitTag = new ShaderTagId(TransmitLightMode);
                // Recorded right before the transparent pass (UniversalRenderer.RecordCustomRenderGraphPasses).
                renderPassEvent = RenderPassEvent.BeforeRenderingTransparents;
                profilingSampler = new ProfilingSampler("Station Glass Transmit");
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                UniversalResourceData resources = frameData.Get<UniversalResourceData>();
                if (!resources.activeColorTexture.IsValid() || !resources.activeDepthTexture.IsValid())
                {
                    return;
                }

                UniversalRenderingData rendering = frameData.Get<UniversalRenderingData>();
                UniversalCameraData camera = frameData.Get<UniversalCameraData>();
                UniversalLightData lights = frameData.Get<UniversalLightData>();
                DrawingSettings drawing = RenderingUtils.CreateDrawingSettings(_transmitTag, rendering, camera, lights, SortingCriteria.CommonTransparent);
                FilteringSettings filtering = new(RenderQueueRange.transparent);
                RendererListHandle list = renderGraph.CreateRendererList(new RendererListParams(rendering.cullResults, drawing, filtering));

                using (IRasterRenderGraphBuilder builder = renderGraph.AddRasterRenderPass("Station Glass Transmit", out PassData data, profilingSampler))
                {
                    data.List = list;
                    builder.UseRendererList(list);
                    // The pane reads the scene depth (the slab, the contact line) and the soot globals.
                    builder.UseAllGlobalTextures(true);
                    builder.SetRenderAttachment(resources.activeColorTexture, 0, AccessFlags.Write);
                    // The stencil counts glass layers: the Surface passes read what this writes.
                    builder.SetRenderAttachmentDepth(resources.activeDepthTexture, AccessFlags.ReadWrite);
                    builder.SetRenderFunc(static (PassData passData, RasterGraphContext context) => context.cmd.DrawRendererList(passData.List));
                }
            }

            private sealed class PassData
            {
                public RendererListHandle List;
            }
        }
    }
}
