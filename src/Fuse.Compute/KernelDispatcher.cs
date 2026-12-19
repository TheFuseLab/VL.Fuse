using Fuse.ShaderFX;
using Stride.Core.Mathematics;
using Stride.Rendering;
using Stride.Rendering.ComputeEffect;
using VL.Core;
using VL.Stride;
using VL.Stride.Rendering.ComputeEffect;
using VL.Stride.Shaders.ShaderFX;

namespace Fuse.compute;

internal sealed class KernelDispatcher : IComputeEffectDispatcher
{
    internal VLComputeEffectShader Compile(NodeContext context, ShaderNode<GpuVoid> graph,
        string name, Int3 threads, out string shader)
    {
        using var handle = context.AppHost.Services.GetGameHandle();
        var game = handle.Resource;
        var fx = new ToComputeFx<GpuVoid>(graph);
        var effect = ShaderGraph.ComposeComputeShader(game.GraphicsDevice, game.Services,
            ShaderGraph.BuildFinalShaderGraph(fx));
        effect.Name = name;
        effect.ThreadGroupSize = threads;
        effect.Dispatcher = this;
        shader = fx.ShaderCode;
        return effect;
    }

    public Int3 Groups;
    public Stride.Graphics.Buffer IndirectArguments;
    public void UpdateParameters(ParameterCollection parameters, Int3 threadGroupSize) =>
        parameters.Set(ComputeShaderBaseKeys.ThreadGroupCountGlobal, Groups);

    public void Dispatch(RenderDrawContext context)
    {
        if (IndirectArguments != null)
            context.CommandList.Dispatch(IndirectArguments, 0);
        else
            context.CommandList.Dispatch(Groups.X, Groups.Y, Groups.Z);
    }
}
