using System;
using System.Text;
using Fuse.compute;
using Stride.Rendering;
using VL.Core;
using VL.Core.Import;
using VL.Lib.Collections;
using VL.Model;

[assembly: ImportType(typeof(StructuredBufferBindings), Category = "Fuse.Compute.Experimental")]

namespace Fuse.compute;

/// <summary>Bind the ordered source pins to a single native storage declaration cycle.
/// The group owns the compiled kernels. The storage node owns the data.</summary>
[ProcessNode(Name = "Group (ComputeStage)", FragmentSelection = FragmentSelection.Explicit)]
public sealed class StructuredBufferBindings : IStageBindings, IStageRevision, IDisposable
{
    private readonly NodeContext _context;
    private StructuredKernel[] _kernels = [];
    private ComputeStageSource[] _sources = [];
    private ComputeStageSource[] _expanded = [];
    private string[] _errors = [], _shaders = [];
    private string _lastError = "", _shaderCode = "";
    private int _ticket;
    void IStageRevision.GetRevision(out int revision) => revision = _ticket;
    internal bool Enabled { get; private set; } = true;
    private bool _disposed;

    internal StructuredBufferStorage Resource { get; private set; }

    [Fragment(Order = 0)]
    public StructuredBufferBindings([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext) =>
        _context = nodeContext;

    // Retain the single-source signature for existing compiled callers.
    public void Update(StructuredBufferStorage resource, ComputeStageSource source,
        out IStageBindings bindings, out int ticket, out string lastError, out string shaderCode)
    {
        Enabled = true;
        UpdateSources(resource, [source], out bindings, out ticket, out lastError, out shaderCode, out _);
    }

    public void Update(StructuredBufferStorage resource,
        Spread<ComputeStageSource> source, out IStageBindings bindings, out int ticket,
        out string lastError, out string shaderCode, out int stageCount) =>
        Update(resource, source, out bindings, out ticket, out lastError, out shaderCode, out stageCount, enabled: true);

    [Fragment(Order = 1)]
    public void Update(StructuredBufferStorage resource,
        [Pin(Name = "Compute Stage", PinGroupKind = PinGroupKind.Collection, PinGroupDefaultCount = 2,
            PinGroupEditMode = PinGroupEditModes.AddAndRemove)] Spread<ComputeStageSource> source,
        [Pin(Name = "Output")] out IStageBindings bindings,
        [Pin(Visibility = PinVisibility.Optional)] out int ticket,
        [Pin(Visibility = PinVisibility.Optional)] out string lastError,
        [Pin(Visibility = PinVisibility.Optional)] out string shaderCode,
        [Pin(Visibility = PinVisibility.Optional)] out int stageCount, bool enabled = true)
    {
        Enabled = enabled;
        UpdateSources(resource, source.AsSpan(), out bindings, out ticket, out lastError, out shaderCode, out stageCount);
    }

    internal void UpdateSources(StructuredBufferStorage resource, ReadOnlySpan<ComputeStageSource> sources,
        out IStageBindings bindings, out int ticket, out string lastError, out string shaderCode, out int stageCount)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        sources = Expand(sources);
        stageCount = 0;
        foreach (var source in sources)
        {
            if (source.Graph == null) continue;
            resource ??= source.Resource;
            if (source.Resource != null && !ReferenceEquals(source.Resource, resource))
                throw new InvalidOperationException("Stages using different buffers need separate groups.");
            stageCount++;
        }
        if (resource == null) stageCount = 0;

        if (stageCount == 0)
        {
            if (Resource != null) Disconnect();
            bindings = null;
            ticket = _ticket;
            lastError = shaderCode = string.Empty;
            return;
        }

        bool rebuild = !ReferenceEquals(Resource, resource) || sources.Length != _sources.Length;
        for (var i = 0; !rebuild && i < sources.Length; i++)
            rebuild = sources[i].NeedsRebuild(_sources[i]);

        if (rebuild) Rebuild(resource, sources);

        // Enabled and parameter changes are live. Cache the combined diagnostics between recompilations.
        bool refresh = rebuild;
        for (var i = 0; !rebuild && i < sources.Length; i++)
        {
            if (sources[i].Graph == null) continue;
            _kernels[i].Update(sources[i], resource, out _, out _, out _, out var error, out var shader);
            refresh |= error != _errors[i] || shader != _shaders[i] || _sources[i].Name != sources[i].Name;
            _errors[i] = error;
            _shaders[i] = shader;
            _sources[i] = sources[i];
        }
        if (refresh)
        {
            _lastError = Combine(_errors);
            _shaderCode = Combine(_shaders);
        }
        bindings = this;
        ticket = _ticket;
        lastError = _lastError;
        shaderCode = _shaderCode;
    }

    private ReadOnlySpan<ComputeStageSource> Expand(ReadOnlySpan<ComputeStageSource> sources)
    {
        int count = sources.Length;
        foreach (var source in sources)
            if (source.Preparation is { } prep) count += prep.Sources.Length;
        if (count == sources.Length)
        {
            _expanded = [];
            return sources;
        }

        if (_expanded.Length != count) _expanded = new ComputeStageSource[count];
        int index = 0;
        foreach (var source in sources)
        {
            if (source.Preparation is { } preparation)
            {
                preparation.Sources.CopyTo(_expanded.AsSpan(index));
                index += preparation.Sources.Length;
            }
            _expanded[index++] = source;
        }
        return _expanded;
    }

    private string Combine(string[] messages)
    {
        if (messages.Length == 1) return messages[0] ?? string.Empty;
        var result = new StringBuilder();
        for (var i = 0; i < messages.Length; i++)
            if (!string.IsNullOrEmpty(messages[i]))
                result.AppendLine($"// {i + 1}  {_sources[i].Name}").AppendLine(messages[i]);
        return result.ToString();
    }

    private void Rebuild(StructuredBufferStorage resource, ReadOnlySpan<ComputeStageSource> sources)
    {
        // Validate the new graph before releasing the last working group.
        resource.Acquire(this);
        var next = new StructuredKernel[sources.Length];
        try
        {
            var contexts = new NodeSubContextFactory(_context);
            for (var i = 0; i < sources.Length; i++)
            {
                next[i] = new StructuredKernel(contexts.NextSubContext());
                next[i].Update(sources[i], resource, out _, out _, out _, out _, out _);
            }
        }
        catch
        {
            foreach (var kernel in next) kernel?.Dispose();
            if (!ReferenceEquals(Resource, resource)) resource.Release(this);
            throw;
        }

        foreach (var kernel in _kernels) kernel.Dispose();
        if (!ReferenceEquals(Resource, resource)) Resource?.Release(this);
        Resource = resource;
        _kernels = next;
        _sources = sources.ToArray();
        _errors = new string[next.Length];
        _shaders = new string[next.Length];
        _ticket++;
    }

    void IStageBindings.CollectResources(ResourceRegistry registry) => registry.Register(Resource, Resource);

    void IStageBindings.HandleAttributes()
    {
        foreach (var kernel in _kernels) kernel.Declare();
    }

    void IStageBindings.BuildComputeGraph()
    {
        foreach (var kernel in _kernels) kernel.Bind();
    }

    void IStageBindings.DrawStage(RenderDrawContext context)
    {
        if (!Enabled) return;
        foreach (var kernel in _kernels) kernel.Dispatch(context);
        Resource.PublishVertices(context.CommandList);
    }

    void IStageBindings.ProcessMainResource() { }
    void IStageBindings.SetPreGraphRenderer() { }
    void IStageBindings.AddDispatchProvider() { }

    private void Disconnect()
    {
        foreach (var kernel in _kernels) kernel.Dispose();
        _kernels = [];
        _sources = [];
        _expanded = [];
        _errors = _shaders = [];
        _lastError = _shaderCode = "";
        Resource?.Release(this);
        Resource = null;
        _ticket++;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Disconnect();
    }
}
