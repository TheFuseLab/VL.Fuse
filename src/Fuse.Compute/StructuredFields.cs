using System;
using System.Collections.Generic;
using System.Linq;
using Stride.Core.Mathematics;
using VL.Core;

namespace Fuse.compute;

/// <summary>Share field reads across the graph and preserve untouched destination fields.</summary>
internal sealed class StructuredFields
{
    private readonly ShaderNode<GpuVoid> _graph;
    private readonly StageAnalysis<IStructuredField> _analysis;

    public void SetDispatchGlobals(int index, float frameDelta) => _analysis.SetDispatchGlobals(index, frameDelta);
    public StageRenderers Renderers => _analysis.Renderers;
    internal IndexCounters Counters { get; private set; }

    public StructuredFields(ShaderNode<GpuVoid> graph, string stageName = null)
    {
        _graph = graph;
        _analysis = new StageAnalysis<IStructuredField>(graph, stageName);
        foreach (var field in _analysis.Fields)
            if (field.Instances.Any(a => a.ArrayCount != 0))
                throw new NotSupportedException($"Expected a scalar or vector structured buffer field for {field.Attribute.Name}.");
        if (_analysis.Fields.Count == 0 && graph is not CollectIndices && Renderers.IsEmpty)
            throw new InvalidOperationException("The graph has no structured buffer fields.");
    }

    public void Declare(IStructuredStageHost host)
    {
        foreach (var field in _analysis.Fields)
            host.DeclareField(field.Attribute);
    }

    public TResult Bind<TResult>(NodeContext context, BufferInput<GpuStruct> buffer, int count,
        Func<ShaderNode<GpuVoid>, TResult> compile, DispatchDomain domain = default,
        ConsumeBinding consume = null, ValueInput<Int2> window = null,
        bool writeAttributes = true, int threads = DispatchPlan.LinearThreads, ValueInput<Int3> range = null,
        IComputeGraphRegion region = null)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        if (buffer.Type is not DynamicStruct<GpuStruct> layout)
            throw new InvalidOperationException("The resource must provide a structured buffer layout.");
        foreach (var entry in _analysis.Fields)
        {
            var field = entry.Attribute;
            var member = layout.Ins.Find(node => node.Name == field.Name);
            if (member?.TypeName() != field.ShaderNode.TypeName())
                throw new InvalidOperationException(
                    $"Expected {field.Name} of type {field.ShaderNode.TypeName()} in {layout.TypeName()}.");
        }

        var contexts = new NodeSubContextFactory(context);
        var plan = domain.Resolve(count, threads);
        Counters = consume == null ? null : new IndexCounters(consume.Indices);
        ShaderNode<int> readIndex, writeIndex;
        ShaderNode<Int3> readCell = null, writeCell = null;
        if (domain.IndexProvider is OffsetDispatcher.OffsetIndex)
        {
            range ??= new ValueInput<Int3>(contexts.NextSubContext(), "DispatchRange");
            range.Value = new Int3(plan.Offset, plan.Stride, plan.Extent.X);
            readIndex = writeIndex = new RangeAddress(contexts.NextSubContext(), range);
        }
        else if (domain.DispatchInfo != null && domain.IndexProvider != null)
        {
            // Sample once. A provider may read a GPU list or advance a counter.
            domain.IndexProvider.Index(contexts.NextSubContext(), out readCell, out writeCell);
            if (readCell == null || !ReferenceEquals(readCell, writeCell))
                throw new NotSupportedException("A structured VL dispatcher must use one shared read/write address.");
            var inputs = readCell.ChildrenOfType<IBufferInputIdentity>();
            if (inputs.Count != 0) Counters = new IndexCounters(inputs.ToArray());
            readIndex = writeIndex = new ProviderAddress(contexts.NextSubContext(), readCell, count);
        }
        else if (domain.Boundary is { } boundary)
        {
            var edge = new GridBoundary.WriteCell(contexts.NextSubContext(), boundary);
            writeCell = edge;
            readCell = new GridBoundary.ReadCell(contexts.NextSubContext(), edge, boundary.Resolution);
            readIndex = new GridBoundary.Address(contexts.NextSubContext(), readCell, boundary.Resolution);
            writeIndex = new GridBoundary.Address(contexts.NextSubContext(), writeCell, boundary.Resolution);
        }
        else
        {
            var limit = new ValueInput<int>(contexts.NextSubContext(), "ElementCount") { Value = count };
            readIndex = writeIndex = new CheckedIndex(contexts.NextSubContext(), limit, plan, domain.Selection, consume, window);
        }

        var element = new BufferGet<GpuStruct>(contexts.NextSubContext(), buffer, readIndex, buffer.Type);
        var destination = ReferenceEquals(readIndex, writeIndex)
            ? element : new BufferGet<GpuStruct>(contexts.NextSubContext(), buffer, writeIndex, buffer.Type);
        var body = new List<AbstractShaderNode>();
        // The VL guard checks the list slot. Only then may the provider fetch its mapped address.
        var guard = domain.DispatchInfo?.SkipOutsideRange;
        if (guard != null && region == null) body.Add(guard);
        body.Add(readIndex);
        if (_graph is CollectIndices { Pool: { Selection.Queued: not null } pool })
            body.Add(new SkipQueued(contexts.NextSubContext(), pool));
        if (_analysis.Fields.Count > 0) body.Add(element);
        var writes = new List<AbstractShaderNode>();
        using var scope = new StageBindingScope();
        if (_analysis.Indices.Count != 0 || _analysis.UsesGlobalIndex || region != null)
        {
            readCell ??= domain.Grid.HasValue
                ? new Semantic<Int3>(contexts.NextSubContext(), "DispatchThreadId")
                : new Int3Join(contexts.NextSubContext(), readIndex, null, null);
            writeCell ??= readCell;
            scope.BindIndices(_analysis.Indices, readCell, writeCell);
        }
        var size = new Int3(count, 0, 0);
        _analysis.BindGlobals(scope, contexts, size, writeCell);
        foreach (var entry in _analysis.Fields)
        {
            var field = entry.Attribute;
            var read = field.CreateRead(contexts.NextSubContext(), element);
            body.Add(read);
            foreach (var instance in entry.Instances)
                scope.BindField(instance, read);

            if (entry.Writes && writeAttributes)
                writes.Add(new SetMember<GpuStruct>(contexts.NextSubContext(), destination, field.Name, read));
        }

        body.Add(_graph);
        if (writes.Count != 0)
        {
            body.AddRange(writes);
            body.Add(new BufferSet<GpuStruct>(contexts.NextSubContext(), buffer, writeIndex, destination));
        }
        var input = new Group(contexts.NextSubContext(), body);
        ShaderNode<GpuVoid> output = input;
        if (region != null)
        {
            output = _analysis.Wrap(region, input, scope, readCell, writeCell, contexts, size);
            if (guard != null) output = new Group(contexts.NextSubContext(), [guard, output]);
        }
        // A borrowed dispatcher owns its thread IDs and range check.
        return compile(domain.DispatchInfo != null ? output : plan.Prepare(contexts, output, count));
    }

    private sealed class RangeAddress : ShaderNode<int>
    {
        public RangeAddress(NodeContext context, ValueInput<Int3> range) : base(context, "rangeIndex") =>
            SetInputs([range]);

        protected override string SourceTemplate() => $"""
            if (streams.DispatchThreadId.x >= {Ins[0].ID}.z) return;
            int {ID} = (int)streams.DispatchThreadId.x * {Ins[0].ID}.y + {Ins[0].ID}.x;
            """;
    }

    private sealed class ProviderAddress : ShaderNode<int>
    {
        private readonly int _capacity;

        public ProviderAddress(NodeContext context, ShaderNode<Int3> address, int capacity) : base(context, "mappedIndex")
        {
            _capacity = capacity;
            SetInputs([address]);
        }

        protected override string SourceTemplate() =>
            $"int {ID} = {Ins[0].ID}.x;\nif ({ID} < 0 || {ID} >= {_capacity}) return;";
    }

    internal sealed class CheckedIndex : ShaderNode<int>
    {
        private readonly ShaderNode<int> _count;
        private readonly DispatchPlan _plan;
        private readonly IndexSelection _selection;
        private readonly ConsumeBinding _consume;
        private readonly ValueInput<Int2> _window;

        public CheckedIndex(NodeContext context, ShaderNode<int> count, DispatchPlan plan, IndexSelection selection,
            ConsumeBinding consume, ValueInput<Int2> window)
            : base(context, "elementIndex")
        {
            _count = count;
            _plan = plan;
            _selection = selection;
            _consume = consume;
            _window = window;
            if (consume != null) SetInputs([count, consume.Indices, consume.Available, consume.Limit]);
            else if (selection == null) SetInputs([count]);
            else if (window != null && selection.Queued != null)
                SetInputs([count, selection.Header, selection.Indices, window, selection.Snapshot, selection.Queued]);
            else if (window != null) SetInputs([count, selection.Header, selection.Indices, window]);
            else SetInputs([count, selection.Header, selection.Indices]);
        }

        protected override string SourceTemplate()
        {
            const string lane = "streams.DispatchThreadId.x";
            if (_consume != null)
                return $"""
                    if ({lane} >= {_consume.Limit.ID} || {lane} >= {_consume.Available.ID}[0]) return;
                    int {ID} = {_consume.Indices.ID}.Consume();
                    if ({ID} < 0 || {ID} >= {_count.ID}) return;
                    """;
            if (_window != null && _selection.Queued != null)
                return $"""
                    int availableSlots = {_selection.Snapshot.ID}[3];
                    int takeSlots = min(availableSlots, {_window.ID}.y);
                    if ({lane} >= takeSlots) return;
                    if ({lane} == 0) {_selection.Header.ID}[3] = availableSlots - takeSlots;
                    int {ID} = {_selection.Indices.ID}[availableSlots - 1 - (int){lane}];
                    if ({ID} < 0 || {ID} >= {_count.ID}) return;
                    {_selection.Queued.ID}[{ID}] = 0;
                    """;
            if (_window != null)
                return $"""
                    if ({lane} >= {_window.ID}.y) return;
                    int slot = (int){lane} + {_window.ID}.x;
                    if (slot >= {_selection.Header.ID}[3]) return;
                    int {ID} = {_selection.Indices.ID}[slot];
                    if ({ID} < 0 || {ID} >= {_count.ID}) return;
                    """;
            if (_selection != null)
                return $"""
                    if ({lane} >= {_count.ID} || {lane} >= {_selection.Header.ID}[3]) return;
                    int {ID} = {_selection.Indices.ID}[{lane}];
                    if ({ID} < 0 || {ID} >= {_count.ID}) return;
                    """;
            if (_plan.IsGrid)
            {
                var size = _plan.Extent;
                return $"""
                    if (any(streams.DispatchThreadId >= uint3({size.X}, {size.Y}, {size.Z}))) return;
                    int {ID} = (int)({GridEncode.Linear("streams.DispatchThreadId", size)});
                    """;
            }
            if (_plan.Offset != 0 || _plan.Stride != 1)
                return $"""
                    if ({lane} >= {_plan.Extent.X}) return;
                    int {ID} = (int){lane} * {_plan.Stride} + {_plan.Offset};
                    """;
            return $"int {ID} = (int){lane};\nif ({ID} >= {_count.ID}) return;";
        }
    }
}
