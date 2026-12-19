using System;
using System.Collections.Generic;
using System.Threading;
using Fuse.compute;
using Stride.Core.Mathematics;
using Stride.Rendering;
using VL.Core;
using VL.Core.Import;
using VL.Lib.Collections;
using VL.Model;
using VL.Stride;
using VL.Stride.Engine;

[assembly: ImportType(typeof(ComputeRuntime), Category = "Fuse.Compute.Experimental")]
[assembly: ImportType(typeof(IStageBindings), Category = "Fuse.Compute.Experimental")]
[assembly: ImportType(typeof(IStageRevision), Category = "Fuse.Compute.Experimental")]
[assembly: ImportType(typeof(IComputeStageInput), Category = "Fuse.Compute.Experimental")]
[assembly: ImportType(typeof(IResourceBinding), Category = "Fuse.Compute.Experimental")]
[assembly: ImportType(typeof(ResourceRegistry), Category = "Fuse.Compute.Experimental")]

namespace Fuse.compute;

/// <summary>Adapter for a VL stage group. Each operation forwards to the connected group.</summary>
public interface IStageBindings : IComputeStageInput
{
    void ProcessMainResource();
    void CollectResources(ResourceRegistry registry);
    void HandleAttributes();
    void BuildComputeGraph();
    void SetPreGraphRenderer();
    void AddDispatchProvider();
    void DrawStage(RenderDrawContext context);
}

/// <summary>Optional change tracking for mutable groups. Read the current ticket without consuming it.</summary>
public interface IStageRevision
{
    void GetRevision(out int revision);
}

/// <summary>One borrowed VL resource. Its provider retains ownership of its GPU allocation.</summary>
public interface IResourceBinding
{
    void GetSize(out Int3 size);
    void Prepare();
    void Finish();
}

/// <summary>Optional allocation revision for hosts or adapters that reuse a resource wrapper.
/// Increment on allocation or layout replacement, never on a content update or texture swap.</summary>
public interface IResourceGeneration
{
    long Generation { get; }
}

// VL forwards DrawStage synchronously. A nested group draw must restore the enclosing execution.
internal readonly struct ComputeExecution : IDisposable
{
    private static long _next;
    [ThreadStatic] private static long _current;
    private readonly long _previous;
    public static long Current => _current;

    public ComputeExecution()
    {
        _previous = _current;
        _current = Interlocked.Increment(ref _next);
    }

    public void Dispose() => _current = _previous;
}

/// <summary>Per-system collection of active resources in first-use order.</summary>
public sealed class ResourceRegistry
{
    private readonly HashSet<object> _seen = new(ReferenceEqualityComparer.Instance);
    private readonly List<(IResourceBinding Binding, Int3 Size, long Generation)> _bindings = new();

    internal ResourceRegistry() { }

    internal int Count => _bindings.Count;
    internal bool Contains(object resource) => _seen.Contains(resource);

    public void Register(object resource, IResourceBinding binding)
    {
        ArgumentNullException.ThrowIfNull(resource);
        ArgumentNullException.ThrowIfNull(binding);
        if (_seen.Add(resource))
            _bindings.Add((binding, default, 0));
    }

    internal void Clear()
    {
        _bindings.Clear();
        _seen.Clear();
    }

    internal void Prepare()
    {
        foreach (var entry in _bindings)
            entry.Binding.Prepare();
    }

    internal void Finish()
    {
        for (var i = 0; i < _bindings.Count; ++i)
        {
            var binding = _bindings[i].Binding;
            binding.Finish();
            binding.GetSize(out var size);
            _bindings[i] = (binding, size, GenerationOf(binding));
        }
    }

    internal static long GenerationOf(object provider) => (provider as IResourceGeneration)?.Generation ?? 0;

    // The VL group ticket can lag behind a replaced buffer by several frames.
    internal bool AllocationChanged()
    {
        foreach (var entry in _bindings)
        {
            entry.Binding.GetSize(out var size);
            if (size != entry.Size || GenerationOf(entry.Binding) != entry.Generation) return true;
        }
        return false;
    }
}

/// <summary>Rebuilds resource bindings on topology changes and schedules the group each active frame.</summary>
[ProcessNode(Name = "ComputeRuntime", FragmentSelection = FragmentSelection.Explicit)]
public sealed class ComputeRuntime : IGraphicsRendererBase, IDisposable
{
    private readonly ResourceRegistry _resources = new();
    private readonly StageSequence _sequence = new();
    private readonly Action<IGraphicsRendererBase> _schedule;
    private readonly Action<IGraphicsRendererBase> _remove;
    private readonly IDisposable _game;
    private IStageBindings _bindings;
    private int _ticket;
    private int _groupRevision;
    private bool _ready;
    private bool _queued;
    private bool _disposed;

    [Fragment(Order = 0)]
    public ComputeRuntime([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext)
    {
        var handle = nodeContext.AppHost.Services.GetGameHandle();
        try
        {
            var scheduler = handle.Resource.Services.GetService<SchedulerSystem>()
                ?? throw new InvalidOperationException("Stride scheduler is unavailable.");
            _schedule = scheduler.Schedule;
            _remove = scheduler.Remove;
            _game = handle;
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    internal ComputeRuntime(Action<IGraphicsRendererBase> schedule, Action<IGraphicsRendererBase> remove)
    {
        _schedule = schedule;
        _remove = remove;
    }

    public bool Enabled { get; set; }

    // Reading the Renderer output establishes a VL data dependency on Prepare/Finish.
    internal IStageBindings PreparedBindings => _ready && !_disposed ? _bindings : null;
    internal bool HasPrepared(StructuredBufferStorage resource) =>
        PreparedBindings != null && _resources.Contains(resource);

    [Fragment(Order = 1)]
    public void Update(
        [Pin(Name = "Compute Stage", PinGroupKind = PinGroupKind.Collection, PinGroupDefaultCount = 1,
            PinGroupEditMode = PinGroupEditModes.AddAndRemove)] Spread<IComputeStageInput> computeStage,
        [Pin(Name = "Output")] out IGraphicsRendererBase renderer, out bool hasChanged,
        [Pin(Visibility = PinVisibility.Optional)] out int resourceCount,
        [Pin(Visibility = PinVisibility.Optional)] bool externalScheduler = false, bool enabled = true,
        [Pin(Visibility = PinVisibility.Optional)] int ticket = 0,
        [Pin(Visibility = PinVisibility.Optional)] bool force = false)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        try
        {
            var bindings = _sequence.Resolve(computeStage.AsSpan());
            Update(bindings, ticket, out renderer, out hasChanged, out resourceCount, enabled, externalScheduler, force);
        }
        catch
        {
            _ready = false;
            Unschedule();
            throw;
        }
    }

    public void Update([Pin(Name = "Compute Stage")] IStageBindings bindings,
        [Pin(Visibility = PinVisibility.Optional)] int ticket,
        [Pin(Name = "Output")] out IGraphicsRendererBase renderer,
        out bool hasChanged, out int resourceCount, bool enabled = true, bool externalScheduler = false, bool force = false)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        renderer = this;
        // Stride consumes its queue each frame, even when a draw was skipped.
        Unschedule();
        var wasReady = _ready;
        _ready = false;
        var revision = StageSequence.ReadRevision(bindings);
        hasChanged = !ReferenceEquals(bindings, _bindings) ||
            (bindings != null && (force || !wasReady || _ticket != ticket || _groupRevision != revision || _resources.AllocationChanged()));
        Enabled = enabled;

        if (hasChanged)
        {
            _bindings = bindings;
            _resources.Clear();
            if (bindings != null)
            {
                bindings.ProcessMainResource();
                bindings.CollectResources(_resources);
                _resources.Prepare();
                bindings.HandleAttributes();
                _resources.Finish();
                bindings.BuildComputeGraph();
                bindings.SetPreGraphRenderer();
                bindings.AddDispatchProvider();
                _ticket = ticket;
                _groupRevision = revision;
            }
        }

        _ready = bindings != null;
        resourceCount = _resources.Count;
        if (_ready && enabled && !externalScheduler)
        {
            _schedule(this);
            _queued = true;
        }
    }

    void IGraphicsRendererBase.Draw(RenderDrawContext context)
    {
        _queued = false;
        if (!Enabled || !_ready || _disposed) return;
        using var execution = new ComputeExecution();
        try
        {
            _bindings.DrawStage(context);
        }
        catch
        {
            // A failed late rebind must be retried even when the group ticket stays the same.
            _ready = false;
            throw;
        }
    }

    private void Unschedule()
    {
        if (!_queued) return;
        _remove(this);
        _queued = false;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Unschedule();
        _bindings = null;
        _sequence.Dispose();
        _resources.Clear();
        _game?.Dispose();
    }
}
