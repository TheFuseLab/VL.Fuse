using System;
using Fuse.compute;
using Fuse.ComputeSystem;
using Stride.Core.Mathematics;
using Stride.Rendering;
using VL.Core;
using VL.Core.Import;
using VL.Model;
using VL.Stride.Rendering.ComputeEffect;

[assembly: ImportType(typeof(StructuredKernel), Category = "Fuse.Compute.Experimental")]
[assembly: ImportType(typeof(IStructuredDispatchHost), Category = "Fuse.Compute.Experimental")]
[assembly: ImportType(typeof(IStructuredStageHost), Category = "Fuse.Compute.Experimental")]

namespace Fuse.compute;

/// <summary>Access to the enclosing VL group's ticket sequence and shared resource.</summary>
public interface IStructuredStageHost
{
    void NextTicket(out int ticket);
    void DeclareField(IAttribute attribute);
    void GetBuffer(out BufferInput<GpuStruct> buffer, out int count);
}

/// <summary>Optional dispatch width of the current resource. Older hosts use the default width.</summary>
public interface IStructuredDispatchHost
{
    void GetThreadGroupSize(out Int3 threadGroupSize);
}

/// <summary>Runs a structured buffer stage through Stride's compute effect.</summary>
[ProcessNode(HasStateOutput = true, FragmentSelection = FragmentSelection.Explicit)]
public sealed class StructuredKernel : IDisposable
{
    // Snapshot the handle separately. VL may mutate BufferInput.Value in place.
    private readonly record struct View(BufferInput<GpuStruct> Input, Stride.Graphics.Buffer Buffer,
        int Count, long Generation, int Threads);

    private readonly object _owner = new();
    private IndexSelection Producer => (_source.Graph as CollectIndices)?.Selection;
    private View _view;
    private ValueInput<Int2> _window;
    private ValueInput<Int3> _range;
    private bool _bound;
    private bool _disposed;
    private long _selectionVersion;
    private DispatchPlan _plan;
    private readonly NodeContext _context;
    private readonly KernelDispatcher _dispatcher = new();
    private IStructuredStageHost _host;
    private object _resourceIdentity;
    private ComputeStageSource _source;
    private float _frameDelta;
    private StructuredFields _fields;
    private ConsumeBinding _consume;
    private SelectionArguments _selectionArguments;
    private VLComputeEffectShader _effect;
    private string _shader = string.Empty;
    private int _ticket;

    [Fragment(Order = 0)]
    public StructuredKernel([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext)
    {
        _context = nodeContext;
    }

    public void Update(ComputeStageSource source, IStructuredStageHost host, out int ticket,
        out bool enabled, out string name, out string lastError, out string shaderCode) =>
        Update(source, host, out ticket, out enabled, out name, out lastError, out shaderCode, null);

    [Fragment(Order = 1)]
    public void Update(ComputeStageSource source, IStructuredStageHost host, out int ticket,
        out bool enabled, out string name, out string lastError, out string shaderCode,
        [Pin(Visibility = PinVisibility.Optional)] object resourceIdentity)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(host);
        if (!ReferenceEquals(_host, host) || !ReferenceEquals(_resourceIdentity, resourceIdentity) ||
            source.NeedsRebuild(_source))
        {
            var fields = source.Graph == null ? null : new StructuredFields(source.Graph, source.Name);
            Release();
            _fields = fields;
            _host = host;
            _resourceIdentity = resourceIdentity;
            host.NextTicket(out _ticket);
        }
        _source = source;
        _frameDelta = (float)(VL.Lib.Animation.Clocks.FrameClock?.TimeDifference ?? 0);
        if (host is StructuredBufferStorage storage && source.Graph is CollectIndices { Pool: { } pool })
            pool.AssignReset(storage);
        if (Producer is { } producer && producer.Lifetime.Owns(_owner))
            producer.Lifetime.Invalidate();
        ticket = _ticket;
        enabled = source.Enabled && source.Graph != null;
        name = source.Name ?? string.Empty;
        lastError = _selectionArguments?.LastError ?? _effect?.LastError ?? string.Empty;
        shaderCode = _shader;
        if (source.Diagnostics is { } diagnostics)
        {
            diagnostics.LastError = lastError;
            diagnostics.ShaderCode = shaderCode;
        }
    }

    public void Declare() => _fields?.Declare(_host);

    internal static int ResourceThreads(IStructuredStageHost host)
    {
        if (host is not IStructuredDispatchHost dispatch) return DispatchPlan.LinearThreads;
        dispatch.GetThreadGroupSize(out var size);
        return size.X;
    }

    private View CurrentView()
    {
        try
        {
            _host.GetBuffer(out var input, out var count);
            return new View(input, input?.BufferValue, count, ResourceRegistry.GenerationOf(_host),
                ResourceThreads(_host));
        }
        catch
        {
            Release();
            throw;
        }
    }

    public void Bind()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_fields == null) return;
        Bind(CurrentView());
    }

    private void Bind(View view)
    {
        ResetEffect();
        try
        {
            var (input, buffer, count, generation, threads) = view;
            _plan = count == 0 ? DispatchPlan.Linear(0) : _source.Domain.Resolve(count, threads);
            // A live offset can return from an empty range without changing the compiled graph.
            if (count > 0 && _source.Domain.IndexProvider is OffsetDispatcher.OffsetIndex)
                _range = new ValueInput<Int3>(_context, "DispatchRange");
            var compile = !_plan.IsEmpty || _range != null;
            if (compile && (buffer == null || buffer.IsDisposed || count > buffer.ElementCount))
                throw new InvalidOperationException($"Expected a live structured buffer for {count} elements.");

            Producer?.BindProducer(_owner, buffer, count, generation);
            if (compile)
            {
                if (_source.Domain.Selection is { } selection)
                {
                    if (!selection.Lifetime.Matches(buffer, count, generation))
                        throw new InvalidOperationException("Bind the selection producer first, using the same structured buffer and generation.");
                    _selectionVersion = selection.Lifetime.Version;
                    if (_source.Domain.Pool != null)
                        _window = new ValueInput<Int2>(_context, "EmissionWindow");
                    else
                    {
                        _dispatcher.IndirectArguments = selection.Arguments
                            ?? throw new InvalidOperationException("The selection has no indirect arguments.");
                        if (_plan.Threads.X != DispatchPlan.LinearThreads)
                        {
                            _selectionArguments = new SelectionArguments();
                            _dispatcher.IndirectArguments = _selectionArguments.Bind(_context, selection, _plan.Threads.X);
                        }
                    }
                }
                if (_source.Domain.AppendBuffer is { } appendBuffer)
                {
                    _consume = new ConsumeBinding(new NodeSubContextFactory(_context));
                    _consume.Bind(buffer.GraphicsDevice, appendBuffer);
                }
                _dispatcher.Groups = _plan.Groups;
                _effect = _fields.Bind(_context, input, count, Compile, _source.Domain, _consume, _window,
                    _source.WriteAttributes, threads, _range, _source.Region);
            }
            _view = view;
            _bound = true;
        }
        catch
        {
            Release();
            throw;
        }
    }

    private VLComputeEffectShader Compile(ShaderNode<GpuVoid> graph)
    {
        var effect = _dispatcher.Compile(_context, graph, _source.EffectName, _plan.Threads, out _shader);
        if (_source.Domain.DispatchInfo is { } info) effect.Dispatcher = info.Dispatcher;
        return effect;
    }

    public void Dispatch(RenderDrawContext context)
    {
        if (!_bound || !_source.Enabled) return;
        for (var i = 0; i < _source.IterationCount; ++i)
        {
            DispatchOnce(context, i);
            if (_selectionArguments?.LastError != null || !string.IsNullOrEmpty(_effect?.LastError)) break;
        }
    }

    private void DispatchOnce(RenderDrawContext context, int iteration)
    {
        var target = Producer;
        if (target != null && !target.Lifetime.Owns(_owner)) return;
        var selection = _source.Domain.Selection;
        if (selection is { Ready: false }) return;

        if (target != null) target.Lifetime.Invalidate();
        var view = CurrentView();
        if (view != _view || (view.Count > 0 && view.Buffer is { IsDisposed: true }) ||
            (selection != null && _selectionVersion != selection.Lifetime.Version))
        {
            Bind(view);
            if (CurrentView() != view)
            {
                Release();
                throw new InvalidOperationException("The structured resource changed during binding.");
            }
        }
        if (_effect == null) return;
        _fields.SetDispatchGlobals(iteration, _frameDelta);
        if (_range != null)
        {
            var range = _source.Domain.Resolve(view.Count);
            if (range.IsEmpty) return;
            _range.Value = new Int3(range.Offset, range.Stride, range.Extent.X);
            _dispatcher.Groups = range.Groups;
        }
        if (selection != null && !selection.Lifetime.CanRead(_selectionVersion, view.Buffer, view.Count, view.Generation))
            return;
        if (_selectionArguments != null && !_selectionArguments.Prepare(context)) return;
        if (_consume != null)
        {
            ObjectDisposedException.ThrowIf(_source.Domain.AppendBuffer.IsDisposed, _source.Domain.AppendBuffer);
            var limit = System.Math.Min(_source.ConsumeLimit, _plan.Extent.X);
            if (limit == 0) return;
            _dispatcher.Groups = DispatchPlan.Linear(limit, 0, 1, _plan.Threads.X).Groups;
            _fields.Renderers.Before(context);
            _consume.Snapshot(context.CommandList, limit);
            // The producer may request a reset on its next UAV bind. Never reset on consumption.
            var buffer = _source.Domain.AppendBuffer;
            var initialOffset = buffer.InitialCounterOffset;
            try
            {
                buffer.InitialCounterOffset = -1;
                _effect.Draw(context);
            }
            finally
            {
                buffer.InitialCounterOffset = initialOffset;
            }
            if (string.IsNullOrEmpty(_effect.LastError)) _fields.Renderers.After(context);
            return;
        }
        if (_source.Domain.Pool is { } slots)
        {
            var (start, count) = slots.Reserve(_source.ConsumeLimit, view.Count);
            if (count == 0) return;
            _window.Value = new Int2(start, count);
            _dispatcher.Groups = DispatchPlan.Linear(count, 0, 1, _plan.Threads.X).Groups;
            // All lanes see the same pre-pop top, even after lane zero updates the stack.
            if (selection.Snapshot != null)
                context.CommandList.Copy(selection.Header.BufferValue, selection.Snapshot.BufferValue);
        }
        _fields.Renderers.Before(context);
        var pool = (_source.Graph as CollectIndices)?.Pool;
        pool?.Begin(view.Buffer, view.Generation);
        if (target != null && (target.Queued == null || pool.Initialize.Value != 0))
            target.Reset(_owner, context.CommandList);
        _source.Domain.DispatchInfo?.PreRenderCommand?.Draw(context);
        _effect.Draw(context);
        if (!string.IsNullOrEmpty(_effect.LastError)) return;
        if (target != null)
        {
            target.Publish(_owner, context.CommandList);
            pool?.Commit(view.Buffer, view.Generation);
        }
        _fields.Renderers.After(context);
    }

    private void ResetEffect()
    {
        _bound = false;
        _view = default;
        _dispatcher.IndirectArguments = null;
        _effect?.Dispose();
        _effect = null;
        _selectionArguments?.Dispose();
        _selectionArguments = null;
        _consume?.Dispose();
        _consume = null;
        _window = null;
        _range = null;
        _shader = string.Empty;
    }

    private void Release()
    {
        ResetEffect();
        Producer?.ReleaseProducer(_owner);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Release();
    }
}
