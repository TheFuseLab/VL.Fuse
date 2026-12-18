using System;
using System.Runtime.CompilerServices;
using Fuse.compute;
using VL.Core;
using VL.Core.Import;
using VL.Model;
using Buffer = Stride.Graphics.Buffer;

[assembly: ImportType(typeof(ObjectPool), Category = "Fuse.Compute.Experimental")]
[assembly: ImportType(typeof(PersistentObjectPool), Category = "Fuse.Compute.Experimental")]
[assembly: ImportType(typeof(EmissionStage), Category = "Fuse.Compute.Experimental")]

namespace Fuse.compute;

/// <summary>Free indices for this execution. Each emitter takes a disjoint window.
/// The GPU clips it to the actual count. The CPU only knows the capacity.</summary>
public sealed class FreeSlots
{
    internal readonly IndexSelection Selection;
    internal readonly ValueInput<int> Initialize;
    // The records live in the allocation, not in the temporary selection buffers.
    // Weak keys let storage dispose or replace allocations independently of this pool.
    private sealed class Initialized { public long Generation; }
    private readonly ConditionalWeakTable<object, Initialized> _initialized = new();
    private Buffer _indices;
    private int _reserved;
    private bool _reset;

    internal FreeSlots(NodeSubContextFactory context, bool persistent = false)
    {
        Selection = new IndexSelection(context, indirect: false, persistent: persistent);
        Initialize = new ValueInput<int>(context.NextSubContext(), "InitializePool");
    }

    internal void RequestReset() => _reset = true;

    // A paused native group still updates. Mark its allocation as uninitialized
    // now so that switching to a different resource cannot transfer the reset.
    internal void AssignReset(StructuredBufferStorage storage)
    {
        if (!_reset) return;
        storage.GetBuffer(out var input, out _);
        if (input?.BufferValue is { } buffer) Forget(buffer);
        else _reset = false; // First allocation already requires initialization.
    }

    private void Forget(object buffer)
    {
        _initialized.Remove(buffer);
        _reset = false;
    }

    internal void Begin(object buffer, long generation)
    {
        _reserved = 0;
        if (_reset) Forget(buffer);
        // A graph rebind can replace the stack without replacing the particle records.
        // Mode 2 rebuilds membership while preserving occupied slots.
        Initialize.Value = !_initialized.TryGetValue(buffer, out var state) || state.Generation != generation ? 1 :
            Selection.Queued != null && !ReferenceEquals(_indices, Selection.Indices.BufferValue) ? 2 : 0;
    }

    internal void Commit(object buffer, long generation)
    {
        if (Initialize.Value == 1) _initialized.GetOrCreateValue(buffer).Generation = generation;
        _indices = Selection.Indices.BufferValue;
    }

    internal (int Start, int Count) Reserve(int amount, int capacity)
    {
        var start = _reserved;
        var count = System.Math.Clamp(amount, 0, capacity - start);
        _reserved += count;
        return (start, count);
    }
}

/// <summary>Rebuild the free list from the current records. Keep Alive protects live records.
/// On Reset clears each free record, including every slot on first use, resize or Reset.</summary>
[ProcessNode(FragmentSelection = FragmentSelection.Explicit)]
public sealed class ObjectPool : IDisposable
{
    private readonly FreeSlots _slots;
    private readonly NodeContext _context;
    private CollectIndices _graph;
    private ShaderNode<GpuVoid> _clear;
    private bool _disposed;

    [Fragment(Order = 0)]
    public ObjectPool([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext)
        : this(nodeContext, false) { }

    internal ObjectPool(NodeContext nodeContext, bool persistent)
    {
        var contexts = new NodeSubContextFactory(nodeContext);
        _context = contexts.NextSubContext();
        _slots = new FreeSlots(contexts, persistent);
    }

    [Fragment(Order = 1)]
    public void Update(ShaderNode<bool> keepAlive, ShaderNode<GpuVoid> onReset,
        out ComputeStageSource source, out FreeSlots pool, bool reset = false)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _slots.Selection.Lifetime.Invalidate();
        if (reset) _slots.RequestReset();
        if (keepAlive == null || onReset == null)
        {
            source = default;
            pool = null;
            return;
        }

        if (!ReferenceEquals(keepAlive, _graph?.Condition) || !ReferenceEquals(onReset, _clear))
        {
            _graph = new CollectIndices(_context, keepAlive, _slots, onReset);
            _clear = onReset;
        }
        var name = _slots.Selection.Queued == null ? nameof(ObjectPool) : nameof(PersistentObjectPool);
        source = new ComputeStageSource(_graph, name, true);
        pool = _slots;
    }

    public void Dispose()
    {
        _disposed = true;
        _slots.Selection.Close();
    }
}

/// <summary>Keep a GPU stack of free indices across steps. On Reset runs on initialization
/// and when a record returns to the stack. Only pool emitters may activate free records.</summary>
[ProcessNode(FragmentSelection = FragmentSelection.Explicit)]
public sealed class PersistentObjectPool : IDisposable
{
    private readonly ObjectPool _pool;

    [Fragment(Order = 0)]
    public PersistentObjectPool([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext)
        => _pool = new ObjectPool(nodeContext, true);

    [Fragment(Order = 1)]
    public void Update(ShaderNode<bool> keepAlive, ShaderNode<GpuVoid> onReset,
        out ComputeStageSource source, out FreeSlots pool, bool reset = false)
        => _pool.Update(keepAlive, onReset, out source, out pool, reset);

    public void Dispose() => _pool.Dispose();
}

/// <summary>Run On Emit once per reserved free slot. The graph must mark the record alive.
/// Amount is per execution. An earlier ObjectPool source must use the same storage.</summary>
[ProcessNode]
public sealed class EmissionStage
{
    public void Update(FreeSlots pool, ShaderNode<GpuVoid> onEmit, int amount,
        out ComputeStageSource source, bool enabled = true)
    {
        if (onEmit is CollectIndices)
            throw new InvalidOperationException("Bind selection producers separately from the emission graph.");
        source = pool == null || onEmit == null ? default :
            new ComputeStageSource(onEmit, nameof(EmissionStage), enabled)
            {
                Domain = new DispatchDomain(Selection: pool.Selection, Pool: pool),
                ConsumeLimit = System.Math.Max(0, amount)
            };
    }
}

internal sealed class PoolGuard : ShaderNode<GpuVoid>
{
    private readonly ShaderNode<bool> _keep;
    private readonly ValueInput<int> _initialize;

    internal PoolGuard(NodeContext context, ShaderNode<bool> keep, ValueInput<int> initialize)
        : base(context, "keepOccupied")
    {
        _keep = keep;
        _initialize = initialize;
        SetInputs([initialize, keep]);
    }

    protected override string SourceTemplate() =>
        $"if ({_initialize.ID} != 1 && {_keep.GetReference()}) return;";
}

// Skip records already in the stack before loading their structured fields.
internal sealed class SkipQueued : ShaderNode<GpuVoid>
{
    private readonly FreeSlots _pool;

    internal SkipQueued(NodeContext context, FreeSlots pool) : base(context, "skipQueued")
    {
        _pool = pool;
        SetInputs([pool.Initialize, pool.Selection.Queued]);
    }

    protected override string SourceTemplate() => $"""
        if ({_pool.Initialize.ID} == 0 && {_pool.Selection.Queued.ID}[streams.DispatchThreadId.x] != 0) return;
        if ({_pool.Initialize.ID} == 2) {_pool.Selection.Queued.ID}[streams.DispatchThreadId.x] = 0;
        """;
}
