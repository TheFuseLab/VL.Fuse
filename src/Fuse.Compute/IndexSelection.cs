using System;
using Fuse.compute;
using Stride.Graphics;
using Stride.Rendering;
using VL.Core;
using VL.Core.Import;
using VL.Model;
using Buffer = Stride.Graphics.Buffer;

[assembly: ImportType(typeof(SelectIndices), Category = "Fuse.Compute.Experimental")]
[assembly: ImportType(typeof(DispatchSelected), Category = "Fuse.Compute.Experimental")]

namespace Fuse.compute;

/// <summary>Reusable GPU selection. Its producer owns the buffers and must run first.</summary>
public sealed class IndexSelection
{
    // One header per selection. XYZ are indirect dispatch arguments, W is the live count.
    private static readonly int[] EmptyHeader = [0, 1, 1, 0];
    internal readonly BufferInput<int> Header;
    internal readonly BufferInput<int> Indices;
    internal readonly BufferInput<int> Queued;
    internal readonly BufferInput<int> Snapshot;
    internal Buffer Arguments { get; private set; }
    internal readonly SelectionLifetime Lifetime = new();
    internal bool Ready => Lifetime.Ready;
    private bool _disposed;

    private readonly bool _indirect;

    internal IndexSelection(NodeSubContextFactory context, bool indirect = true, bool persistent = false)
    {
        _indirect = indirect;
        Header = new BufferInput<int>(context.NextSubContext(), new BufferTypeTracker<int>(null, BufferType.RW), null);
        Indices = new BufferInput<int>(context.NextSubContext(), new BufferTypeTracker<int>(null, BufferType.RW), null);
        if (persistent)
        {
            Queued = new BufferInput<int>(context.NextSubContext(), new BufferTypeTracker<int>(null, BufferType.RW), null);
            Snapshot = new BufferInput<int>(context.NextSubContext(), new BufferTypeTracker<int>(null, BufferType.Normal), null);
        }
    }

    internal void BindProducer(object owner, Buffer resource, int capacity, long generation)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var reuse = Lifetime.Matches(resource, capacity, generation);
        Lifetime.Bind(owner, resource, capacity, generation);
        if (reuse) return;
        ReleaseBuffers();
        if (capacity == 0) return;
        var device = resource.GraphicsDevice;
        const BufferFlags flags = BufferFlags.StructuredBuffer | BufferFlags.UnorderedAccess | BufferFlags.ShaderResource;
        try
        {
            Header.Value = Buffer.New(device, 16, sizeof(int), flags);
            Indices.Value = Buffer.New(device, checked(capacity * sizeof(int)), sizeof(int), flags);
            Header.BufferType = Indices.BufferType = BufferType.RW;
            if (Queued != null)
            {
                Queued.Value = Buffer.New(device, checked(capacity * sizeof(int)), sizeof(int), flags);
                Queued.BufferType = BufferType.RW;
                Snapshot.Value = Buffer.New(device, 16, sizeof(int), BufferFlags.StructuredBuffer | BufferFlags.ShaderResource);
                Snapshot.BufferType = BufferType.Normal;
            }
            if (_indirect) Arguments = Buffer.New(device, 16, BufferFlags.ArgumentBuffer);
        }
        catch
        {
            ReleaseProducer(owner);
            throw;
        }
    }

    internal void Reset(object owner, CommandList commands)
    {
        if (!Lifetime.Owns(owner)) throw new InvalidOperationException("The selection producer is no longer bound.");
        Header.BufferValue.SetData(commands, EmptyHeader);
    }

    internal void Publish(object owner, CommandList commands)
    {
        if (!Lifetime.Owns(owner)) throw new InvalidOperationException("The selection producer is no longer bound.");
        // Copy only the 16-byte header. The GPU consumes XYZ directly without a CPU readback.
        if (_indirect) commands.Copy(Header.BufferValue, Arguments);
        Lifetime.Publish(owner);
    }

    internal void ReleaseProducer(object owner)
    {
        if (Lifetime.Release(owner)) ReleaseBuffers();
    }

    internal void Close()
    {
        if (_disposed) return;
        _disposed = true;
        Lifetime.Clear();
        ReleaseBuffers();
    }

    private void ReleaseBuffers()
    {
        Arguments?.Dispose();
        Arguments = null;
        Header.BufferValue?.Dispose();
        Indices.BufferValue?.Dispose();
        Header.Value = null;
        Indices.Value = null;
        if (Queued != null)
        {
            Queued.BufferValue?.Dispose();
            Queued.Value = null;
            Snapshot.BufferValue?.Dispose();
            Snapshot.Value = null;
        }
    }
}

/// <summary>Emit each matching source index once. The result can feed several later stages.</summary>
[ProcessNode(FragmentSelection = FragmentSelection.Explicit)]
public sealed class SelectIndices : IDisposable
{
    private bool _disposed;
    private readonly NodeContext _context;
    private readonly IndexSelection _selection;
    private readonly ShaderNode<bool> _none = new ConstantValue<bool>(false);
    private CollectIndices _graph;

    [Fragment(Order = 0)]
    public SelectIndices([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext)
    {
        var context = new NodeSubContextFactory(nodeContext);
        _context = context.NextSubContext();
        _selection = new IndexSelection(context);
    }

    [Fragment(Order = 1)]
    public void Update(ShaderNode<bool> condition, out ComputeStageSource source,
        out IndexSelection indices, bool enabled = true)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _selection.Lifetime.Invalidate();
        enabled &= condition != null;
        condition ??= _none;
        if (!ReferenceEquals(condition, _graph?.Condition))
            _graph = new CollectIndices(_context, condition, _selection);
        source = new ComputeStageSource(_graph, nameof(SelectIndices), enabled);
        indices = _selection;
    }

    public void Dispose()
    {
        _disposed = true;
        _selection.Close();
    }
}

internal sealed class CollectIndices : ShaderNode<GpuVoid>
{
    public ShaderNode<bool> Condition { get; }
    public IndexSelection Selection { get; }
    internal FreeSlots Pool { get; }

    internal CollectIndices(NodeContext context, ShaderNode<bool> keep, FreeSlots pool, ShaderNode<GpuVoid> clear)
        : base(context, "collectFreeSlots")
    {
        Condition = keep;
        Pool = pool;
        Selection = pool.Selection;
        var contexts = new NodeSubContextFactory(context);
        var guard = new PoolGuard(contexts.NextSubContext(), keep, pool.Initialize);
        if (Selection.Queued != null) SetInputs([guard, clear, Selection.Header, Selection.Indices, Selection.Queued]);
        else SetInputs([guard, clear, Selection.Header, Selection.Indices]);
    }

    public CollectIndices(NodeContext context, ShaderNode<bool> condition, IndexSelection selection)
        : base(context, "collectIndices")
    {
        Condition = condition;
        Selection = selection;
        SetInputs([condition, selection.Header, selection.Indices]);
    }

    protected override string SourceTemplate()
    {
        // The guard has already skipped occupied slots. Emitters dispatch their
        // requested amounts directly, so only the live count in W is needed.
        if (Pool != null)
            return $$"""
                int freeSlot;
                InterlockedAdd({{Selection.Header.ID}}[3], 1, freeSlot);
                {{Selection.Indices.ID}}[freeSlot] = (int)streams.DispatchThreadId.x;
                {{(Selection.Queued == null ? "" : $"{Selection.Queued.ID}[streams.DispatchThreadId.x] = 1;")}}
                """;
        return $$"""
        if ({{Condition.GetReference()}})
        {
            int slot;
            InterlockedAdd({{Selection.Header.ID}}[3], 1, slot);
            {{Selection.Indices.ID}}[slot] = (int)streams.DispatchThreadId.x;
            if ((slot % {{DispatchPlan.LinearThreads}}) == 0)
            {
                int groupIndex = slot / {{DispatchPlan.LinearThreads}};
                if (groupIndex < {{DispatchPlan.MaxGroups}})
                    InterlockedAdd({{Selection.Header.ID}}[0], 1);
                else if (groupIndex % {{DispatchPlan.MaxGroups}} == 0)
                    InterlockedAdd({{Selection.Header.ID}}[1], 1);
            }
        }
        """;
    }
}

/// <summary>Apply a structured pass to an earlier selection without consuming it.</summary>
[ProcessNode]
public sealed class DispatchSelected
{
    public void Update(ComputeStageSource source, IndexSelection indices, out ComputeStageSource output)
    {
        output = indices == null ? default : source.OnSelection(indices);
    }
}
