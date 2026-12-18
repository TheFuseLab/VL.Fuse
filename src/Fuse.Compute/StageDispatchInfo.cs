using System;
using Fuse.compute;
using Stride.Core.Mathematics;
using Stride.Rendering;
using VL.Core;
using VL.Core.Import;
using VL.Model;
using VL.Stride.Rendering.ComputeEffect;

[assembly: ImportType(typeof(OffsetDispatcher), Category = "Fuse.Compute.Experimental")]
[assembly: ImportType(typeof(IndicesDispatcher), Category = "Fuse.Compute.Experimental")]
[assembly: ImportType(typeof(BindDispatchInfo), Category = "Fuse.Compute.Experimental")]

namespace Fuse.compute;

/// <summary>Borrowed outputs of VL IDispatchInfo.Split. The provider owns the renderer and dispatcher.</summary>
public sealed class StageDispatchInfo
{
    internal StageDispatchInfo(IGraphicsRendererBase command, IComputeEffectDispatcher dispatcher,
        Int3 threads, ShaderNode<GpuVoid> guard, int tick) =>
        (PreRenderCommand, Dispatcher, ThreadGroupSize, SkipOutsideRange, ChangedTick) =
        (command, dispatcher, threads, guard, tick);

    internal IGraphicsRendererBase PreRenderCommand { get; }
    internal IComputeEffectDispatcher Dispatcher { get; }
    internal Int3 ThreadGroupSize { get; }
    internal ShaderNode<GpuVoid> SkipOutsideRange { get; }
    internal int ChangedTick { get; }
}

/// <summary>Keep the dispatch description stable while the VL provider updates its GPU inputs.</summary>
[ProcessNode]
public sealed class BindDispatchInfo
{
    private StageDispatchInfo _current;

    public void Update(IGraphicsRendererBase preRenderCommand, IComputeEffectDispatcher dispatcher,
        Int3 threadGroupSize, ShaderNode<GpuVoid> skipOutsideRange, int changedTick, out StageDispatchInfo output)
    {
        if (dispatcher != null && (threadGroupSize.X is < 1 or > 1024 || threadGroupSize.Y != 1 || threadGroupSize.Z != 1))
            throw new ArgumentOutOfRangeException(nameof(threadGroupSize), "Structured dispatch requires a linear thread group.");
        if (_current == null || !ReferenceEquals(_current.Dispatcher, dispatcher) ||
            !ReferenceEquals(_current.PreRenderCommand, preRenderCommand) || _current.ThreadGroupSize != threadGroupSize ||
            !ReferenceEquals(_current.SkipOutsideRange, skipOutsideRange) || _current.ChangedTick != changedTick)
            _current = new(preRenderCommand, dispatcher, threadGroupSize, skipOutsideRange, changedTick);
        output = _current;
    }
}

/// <summary>Dispatch Count is the distance between two elements. Element Count limits the number of lanes.</summary>
[ProcessNode]
public sealed class OffsetDispatcher
{
    private OffsetIndex _index;

    public void Update(int offset, out IIndexProvider output, int dispatchCount = 1, int elementCount = 0,
        int threadGroupSize = 512)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(dispatchCount);
        ArgumentOutOfRangeException.ThrowIfNegative(elementCount);
        if (threadGroupSize is < 1 or > 1024) throw new ArgumentOutOfRangeException(nameof(threadGroupSize));
        if (_index == null || _index.Offset != offset || _index.Stride != dispatchCount ||
            _index.Count != elementCount || _index.Threads != threadGroupSize)
            _index = new(offset, dispatchCount, elementCount, threadGroupSize);
        output = _index;
    }

    internal sealed record OffsetIndex(int Offset, int Stride, int Count, int Threads) : IIndexProvider
    {
        public void Index(NodeContext nodeContext, out ShaderNode<Int3> theReadIndex, out ShaderNode<Int3> theWriteIndex) =>
            theReadIndex = theWriteIndex = new Address(nodeContext, Offset, Stride);
    }

    private sealed class Address(NodeContext context, int offset, int stride) : ShaderNode<Int3>(context, "offsetIndex")
    {
        protected override string SourceTemplate() =>
            $"int3 {ID} = int3((int)streams.DispatchThreadId.x * {stride} + {offset}, 0, 0);";
    }
}

/// <summary>Visit the live indices of a native SelectIndices producer without consuming them.</summary>
[ProcessNode(FragmentSelection = FragmentSelection.Explicit)]
public sealed class IndicesDispatcher
{
    private readonly NodeContext _context;
    private SelectionIndex _provider;
    private ShaderNode<int> _index;

    [Fragment(Order = 0)]
    public IndicesDispatcher([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext) => _context = nodeContext;

    [Fragment(Order = 1)]
    public void Update(IndexSelection indices, out IIndexProvider output, [Pin(Name = "index")] out ShaderNode<int> index,
        int threadGroupSize = DispatchPlan.LinearThreads)
    {
        if (threadGroupSize != DispatchPlan.LinearThreads)
            throw new ArgumentOutOfRangeException(nameof(threadGroupSize), "SelectIndices builds indirect arguments for 256 threads.");
        if (_provider == null || !ReferenceEquals(_provider.Selection, indices))
        {
            var contexts = new NodeSubContextFactory(_context);
            _provider = new SelectionIndex(indices);
            // The stage replaces DynamicIndex with its checked address. Do not fetch a second list entry.
            _index = new IndexX(contexts.NextSubContext(), new DynamicIndex(contexts.NextSubContext(), _provider));
        }
        output = _provider;
        index = _index;
    }

    internal sealed record SelectionIndex(IndexSelection Selection) : IIndexProvider
    {
        public void Index(NodeContext nodeContext, out ShaderNode<Int3> theReadIndex, out ShaderNode<Int3> theWriteIndex) =>
            theReadIndex = theWriteIndex = Selection == null
                ? new ConstantValue<Int3>(new Int3(-1, 0, 0)) : new Address(nodeContext, Selection);
    }

    private sealed class Address : ShaderNode<Int3>
    {
        public Address(NodeContext context, IndexSelection selection) : base(context, "selectedIndex") =>
            SetInputs([selection.Header, selection.Indices]);

        protected override string SourceTemplate() =>
            $"if (streams.DispatchThreadId.x >= {Ins[0].ID}[3]) return;\nint3 {ID} = int3({Ins[1].ID}[streams.DispatchThreadId.x], 0, 0);";
    }

    private sealed class IndexX : ShaderNode<int>
    {
        public IndexX(NodeContext context, DynamicIndex index) : base(context, "index") => SetInputs([index]);
        protected override string SourceTemplate() => $"int {ID} = {Ins[0].ID}.x;";
    }
}
