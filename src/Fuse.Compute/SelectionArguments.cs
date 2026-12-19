using System;
using Stride.Core.Mathematics;
using Stride.Graphics;
using Stride.Rendering;
using VL.Core;
using VL.Stride.Rendering.ComputeEffect;
using Buffer = Stride.Graphics.Buffer;

namespace Fuse.compute;

/// <summary>Per-reader indirect arguments for widths other than the producer's built-in width.</summary>
internal sealed class SelectionArguments : IDisposable
{
    private BufferInput<int> _output;
    private Buffer _arguments;
    private VLComputeEffectShader _effect;

    internal string LastError => string.IsNullOrEmpty(_effect?.LastError) ? null : _effect.LastError;

    internal Buffer Bind(NodeContext context, IndexSelection selection, int threads)
    {
        var device = selection.Header.BufferValue.GraphicsDevice;
        var contexts = new NodeSubContextFactory(context);
        _output = new BufferInput<int>(contexts.NextSubContext(), new BufferTypeTracker<int>(null, BufferType.RW), null);
        _output.Value = Buffer.New(device, 16, sizeof(int),
            BufferFlags.StructuredBuffer | BufferFlags.UnorderedAccess | BufferFlags.ShaderResource);
        _output.BufferType = BufferType.RW;
        _arguments = Buffer.New(device, 16, BufferFlags.ArgumentBuffer);
        var graph = new Build(contexts.NextSubContext(), selection.Header, _output, threads);
        _effect = new KernelDispatcher { Groups = Int3.One }.Compile(contexts.NextSubContext(),
            graph, "SelectionArguments", Int3.One, out _);
        return _arguments;
    }

    internal bool Prepare(RenderDrawContext context)
    {
        _effect.Draw(context);
        if (LastError != null) return false;
        context.CommandList.Copy(_output.BufferValue, _arguments);
        return true;
    }

    public void Dispose()
    {
        _effect?.Dispose();
        _effect = null;
        _arguments?.Dispose();
        _arguments = null;
        _output?.BufferValue?.Dispose();
        _output = null;
    }

    // One lane reads the final count. Never rewrite the producer's header, which may have other readers.
    internal sealed class Build : ShaderNode<GpuVoid>
    {
        private readonly int _threads;

        internal Build(NodeContext context, BufferInput<int> header, BufferInput<int> output, int threads)
            : base(context, "selectionArguments")
        {
            _threads = threads;
            SetInputs([header, output]);
        }

        protected override string SourceTemplate() => $$"""
            int liveCount = {{Ins[0].ID}}[3];
            int groupsNeeded = liveCount > 0 ? 1 + (liveCount - 1) / {{_threads}} : 0;
            {{Ins[1].ID}}[0] = min(groupsNeeded, {{DispatchPlan.MaxGroups}});
            {{Ins[1].ID}}[1] = groupsNeeded > 0 ? 1 + (groupsNeeded - 1) / {{DispatchPlan.MaxGroups}} : 1;
            {{Ins[1].ID}}[2] = 1;
            {{Ins[1].ID}}[3] = liveCount;
            """;
    }
}
