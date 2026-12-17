// Second shim layer: compiled against the references already patched by L1 (needs RenderPipelineAsset.pipelineType).
// Source: UnityCsReference 6000.3.9f1, Runtime/Export/RenderPipeline/RenderPipelineAsset.cs
using System;

namespace UnityEngine.Rendering
{
    public abstract class RenderPipelineAsset<TRenderPipeline> : RenderPipelineAsset
        where TRenderPipeline : RenderPipeline
    {
        public sealed override Type pipelineType => typeof(TRenderPipeline);
        public override string renderPipelineShaderTag => typeof(TRenderPipeline).Name;
    }
}
