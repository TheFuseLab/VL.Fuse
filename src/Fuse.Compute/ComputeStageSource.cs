using System;
using System.Linq;
using System.Runtime.CompilerServices;
using Fuse.compute;
using VL.Core;
using VL.Core.Import;
using VL.Model;
using Stride.Core.Mathematics;
using Stride.Graphics;
using Buffer = Stride.Graphics.Buffer;

[assembly: InternalsVisibleTo("PatchTests")]
[assembly: ImportType(typeof(VelocityDamping), Category = "Fuse.Compute.Experimental")]
[assembly: ImportType(typeof(DispatchRange), Category = "Fuse.Compute.Experimental")]
[assembly: ImportType(typeof(DispatchGrid), Category = "Fuse.Compute.Experimental")]
[assembly: ImportType(typeof(CreateStageSource), Category = "Fuse.Compute.Experimental")]
[assembly: ImportType(typeof(IComputeGraphRegion), Category = "Fuse.Compute.Experimental")]
[assembly: ImportType(typeof(SplitStageSource), Category = "Fuse.Compute.Experimental")]

namespace Fuse.compute;

/// <summary>VL owns the region and its invocation state. Invoke wraps the bound read, stage and write commands.</summary>
public interface IComputeGraphRegion
{
    void GetChange(out object identity, out bool changed);
    void Invoke(ShaderNode<GpuVoid> inputGraph, out ShaderNode<GpuVoid> outputGraph);
}

/// <summary>
/// A graph and its live controls for one VL ComputeStage. The producer owns the
/// graph. VL resolves its attributes against the group's resources at dispatch.
/// </summary>
public readonly record struct ComputeStageSource(ShaderNode<GpuVoid> Graph, string Name, bool Enabled) : IComputeStageInput
{
    internal StructuredBufferStorage Resource { get; init; }
    internal StagePreparation Preparation { get; init; }
    internal StageDiagnostics Diagnostics { get; init; }
    internal IComputeGraphRegion Region { get; init; }
    internal object RegionIdentity { get; init; }
    internal int Recompile { get; init; }
    internal int IterationCount { get; init; } = 1;
    internal bool WriteAttributes { get; init; } = true;
    internal string ProfilingName { get; init; }
    internal string ProfilingAppend { get; init; }
    internal string ProfilingPath { get; init; }
    // Stride rejects empty profiling keys at Draw, even if the shader compiled.
    private string ProfilingBase => ProfilingName ?? ProfilingPath ??
        (!string.IsNullOrWhiteSpace(Name) ? Name : "ComputeStage");
    internal string EffectName => ProfilingBase + ProfilingAppend;
    internal bool NeedsRebuild(ComputeStageSource previous) =>
        !ReferenceEquals(Graph, previous.Graph) || !Domain.SameShader(previous.Domain) ||
        !ReferenceEquals(Region, previous.Region) || !ReferenceEquals(RegionIdentity, previous.RegionIdentity) ||
        WriteAttributes != previous.WriteAttributes || Recompile != previous.Recompile ||
        ProfilingBase != previous.ProfilingBase || ProfilingAppend != previous.ProfilingAppend;

    internal DispatchDomain Domain { get; init; }

    /// <summary>Opt out of preserving the previous texture only when every output texel reaches its store.</summary>
    public bool WritesEveryTexel { get; init; }

    internal bool PreserveTextureContents => MustPreserveTextureContents(false);

    internal bool MustPreserveTextureContents(bool inferredFullWrite) =>
        Domain.Boundary.HasValue || Domain.FluidBoundary2D || Region != null ||
        !(WritesEveryTexel || inferredFullWrite);

    // The requested amount is a live control. Changing it must not recompile the shader.
    internal int ConsumeLimit { get; init; }

    /// <summary>Consume unique 32-bit indices from a producer-owned append buffer.</summary>
    public ComputeStageSource OnConsume(Buffer appendBuffer, int amount)
    {
        ArgumentNullException.ThrowIfNull(appendBuffer);
        if (!appendBuffer.Flags.HasFlag(BufferFlags.StructuredAppendBuffer) ||
            appendBuffer.StructureByteStride != sizeof(int))
            throw new ArgumentException("Expected an append buffer of 32-bit indices.", nameof(appendBuffer));
        return WithDomain(new DispatchDomain(AppendBuffer: appendBuffer)) with { ConsumeLimit = System.Math.Max(0, amount) };
    }

    public ComputeStageSource OnRange(int offset, int stride)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(stride);
        return WithDomain(new DispatchDomain(offset, stride));
    }

    public ComputeStageSource OnGrid(Int3 resolution) =>
        WithDomain(new DispatchDomain(Grid: resolution));

    public ComputeStageSource OnBoundary(Int3 resolution) =>
        WithDomain(new DispatchDomain(Boundary: new GridBoundary(resolution)));

    internal ComputeStageSource OnFluidBoundary2D() =>
        WithDomain(new DispatchDomain(FluidBoundary2D: true));

    public ComputeStageSource OnSelection(IndexSelection indices)
    {
        ArgumentNullException.ThrowIfNull(indices);
        return WithDomain(new DispatchDomain(Selection: indices));
    }

    private ComputeStageSource WithDomain(DispatchDomain domain)
    {
        if (Graph is CollectIndices)
            throw new InvalidOperationException("A selection producer must visit the resource once in direct order.");
        if (Domain != default)
            throw new InvalidOperationException("A stage can use only one dispatch domain.");
        return this with { Domain = domain };
    }
}

// A producer and its consumers occupy one public stage pin but dispatch in order.
// Snapshot the preceding passes so a later VL update cannot mutate a published stage.
internal sealed class StagePreparation(ReadOnlySpan<ComputeStageSource> sources)
{
    private readonly ComputeStageSource[] _sources = sources.ToArray();
    public ReadOnlySpan<ComputeStageSource> Sources => _sources;
}

internal readonly record struct DispatchDomain(int Offset = 0, int Stride = 0, Int3? Grid = null,
    IndexSelection Selection = null, Buffer AppendBuffer = null, GridBoundary? Boundary = null, FreeSlots Pool = null,
    IIndexProvider IndexProvider = null, StageDispatchInfo DispatchInfo = null, bool FluidBoundary2D = false,
    int SelectionThreads = 0)
{
    // Keep an unmapped domain equal to default(DispatchDomain) for the classic VL adapter.
    // The producer's own width needs no override, including when accessed via OnSelection.
    public static DispatchDomain Selected(IndicesDispatcher.SelectionIndex reader) =>
        new(Selection: reader.Selection, SelectionThreads: reader.Threads == DispatchPlan.LinearThreads ? 0 : reader.Threads);

    public bool SameShader(DispatchDomain other) =>
        IndexProvider is OffsetDispatcher.OffsetIndex current && other.IndexProvider is OffsetDispatcher.OffsetIndex previous
            ? current.Threads == previous.Threads
            : this == other;

    public DispatchPlan Resolve(int capacity, int threads = DispatchPlan.LinearThreads)
    {
        if (FluidBoundary2D)
            throw new NotSupportedException("Fluid boundary dispatch requires a 2D texture.");
        if (IndexProvider is OffsetDispatcher.OffsetIndex offset)
            return DispatchPlan.Linear(capacity, offset.Offset, offset.Stride, offset.Threads, offset.Count);
        if (DispatchInfo != null)
        {
            if (DispatchInfo.Dispatcher == null) return DispatchPlan.Linear(0);
            return DispatchPlan.Linear(capacity, 0, 1, DispatchInfo.ThreadGroupSize.X);
        }
        if (Boundary.HasValue) return Boundary.Value.Resolve(capacity);
        if (Grid.HasValue) return DispatchPlan.Grid(capacity, Grid.Value);
        if (AppendBuffer != null) capacity = System.Math.Min(capacity, AppendBuffer.ElementCount);
        if (Selection != null && Pool == null)
            threads = SelectionThreads == 0 ? DispatchPlan.LinearThreads : SelectionThreads;
        return DispatchPlan.Linear(capacity, Offset, Stride == 0 ? 1 : Stride, threads);
    }
}

/// <summary>Visit offset, offset + stride and so on up to the end of the buffer.</summary>
[ProcessNode]
public sealed class DispatchRange
{
    public void Update(ComputeStageSource source, out ComputeStageSource output, int offset = 0, int stride = 1) =>
        output = source.OnRange(offset, stride);
}

/// <summary>Visit a rectangular region of a structured buffer with X varying fastest.</summary>
[ProcessNode]
public sealed class DispatchGrid
{
    public void Update(ComputeStageSource source, Int3 resolution, out ComputeStageSource output) =>
        output = source.OnGrid(resolution);
}

internal sealed class StageDiagnostics
{
    internal string LastError = string.Empty;
    internal string ShaderCode = string.Empty;
}

/// <summary>Use an editable VL shader graph as a buffer or texture stage.</summary>
[ProcessNode(Name = "ComputeStage", FragmentSelection = FragmentSelection.Explicit)]
public sealed class CreateStageSource
{
    private readonly StageDiagnostics _diagnostics = new();
    private readonly string _profilingPath;
    private int _revision;

    public CreateStageSource() { }

    [Fragment(Order = 0)]
    public CreateStageSource([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext)
    {
        // Match VL GetProfilingPath. GetCallingPatches starts at the innermost patch.
        var callers = nodeContext.GetCallingPatches().Select(p => p.Name).Reverse();
        var path = string.Join("/", callers);
        if (path.Length > 0) _profilingPath = "/" + path;
    }

    // Keep the entry point used by already exported VL patches.
    public void Update(StructuredBufferStorage resource, ShaderNode<GpuVoid> graph,
        out ComputeStageSource source, out string lastError, out string shaderCode, bool forceRecompile = false,
        string name = "", string profilingName = "", bool writeAttributes = true, int iterationCount = 1,
        bool enabled = true, bool writesEveryTexel = false) =>
        Update(null, resource, null, graph, out source, out lastError, out shaderCode, forceRecompile, name,
            profilingName, writeAttributes, iterationCount, enabled, writesEveryTexel);

    public void Update(IIndexProvider indexProvider, StructuredBufferStorage resource, StageDispatchInfo dispatchInfo,
        ShaderNode<GpuVoid> graph, out ComputeStageSource source, out string lastError, out string shaderCode,
        bool forceRecompile = false, string name = "", string profilingName = "", bool writeAttributes = true,
        int iterationCount = 1, bool enabled = true, bool writesEveryTexel = false) =>
        Update(indexProvider, resource, dispatchInfo, null, graph, out source, out lastError, out shaderCode,
            forceRecompile, name, profilingName, "", writeAttributes, iterationCount, enabled, writesEveryTexel);

    public void Update(IIndexProvider indexProvider, StructuredBufferStorage resource, StageDispatchInfo dispatchInfo,
        IComputeGraphRegion computeGraph, ShaderNode<GpuVoid> graph, out ComputeStageSource source,
        out string lastError, out string shaderCode, bool forceRecompile, string name, string profilingName,
        bool writeAttributes, int iterationCount = 1, bool enabled = true, bool writesEveryTexel = false) =>
        Update(indexProvider, resource, dispatchInfo, computeGraph, graph, out source, out lastError, out shaderCode,
            forceRecompile, name, profilingName, "", writeAttributes, iterationCount, enabled, writesEveryTexel);

    [Fragment(Order = 1)]
    public void Update([Pin(Visibility = PinVisibility.Optional)] IIndexProvider indexProvider,
        [Pin(Visibility = PinVisibility.Optional)] StructuredBufferStorage resource,
        [Pin(Visibility = PinVisibility.Optional)] StageDispatchInfo dispatchInfo,
        [Pin(Visibility = PinVisibility.Optional)] IComputeGraphRegion computeGraph,
        [Pin(Name = "ShaderNode")] ShaderNode<GpuVoid> graph,
        [Pin(Name = "Output")] out ComputeStageSource source, out string lastError, out string shaderCode,
        [Pin(Visibility = PinVisibility.Optional)] bool forceRecompile = false,
        [Pin(Name = "name", Visibility = PinVisibility.Optional)] string name = "",
        [Pin(Visibility = PinVisibility.Optional)] string profilingName = "",
        [Pin(Visibility = PinVisibility.Optional)] string profilingAppend = "",
        [Pin(Visibility = PinVisibility.Optional)] bool writeAttributes = true,
        [Pin(Visibility = PinVisibility.Optional)] int iterationCount = 1,
        bool enabled = true, [Pin(Visibility = PinVisibility.Optional)] bool writesEveryTexel = false)
    {
        var native = indexProvider is OffsetDispatcher.OffsetIndex or IndicesDispatcher.SelectionIndex;
        if (native && dispatchInfo != null)
            throw new InvalidOperationException("The native dispatcher already specifies its dispatch size.");
        if (!native && indexProvider != null && dispatchInfo == null)
            throw new InvalidOperationException("Connect the VL provider's Dispatch Info to preserve its dispatch bounds.");
        if (indexProvider != null && dispatchInfo is { Dispatcher: not null, SkipOutsideRange: null })
            throw new InvalidOperationException("The VL dispatcher must guard padded lanes before reading an index.");
        object identity = null;
        var changed = false;
        computeGraph?.GetChange(out identity, out changed);
        if (forceRecompile || changed) _revision++;
        Update(graph, out source, name, enabled, writesEveryTexel);
        if (indexProvider is IndicesDispatcher.SelectionIndex { Selection: null })
        {
            source = default;
            lastError = shaderCode = string.Empty;
            return;
        }
        source = source with
        {
            Resource = resource, Recompile = _revision, Diagnostics = _diagnostics,
            Region = computeGraph, RegionIdentity = identity,
            Domain = indexProvider is IndicesDispatcher.SelectionIndex selected
                ? DispatchDomain.Selected(selected)
                : new DispatchDomain(IndexProvider: indexProvider, DispatchInfo: dispatchInfo),
            WriteAttributes = writeAttributes, IterationCount = System.Math.Max(0, iterationCount),
            ProfilingName = string.IsNullOrWhiteSpace(profilingName) ? null : profilingName,
            ProfilingAppend = profilingAppend ?? string.Empty, ProfilingPath = _profilingPath
        };
        lastError = graph == null ? "" : _diagnostics.LastError;
        shaderCode = graph == null ? "" : _diagnostics.ShaderCode;
    }

    public void Update([Pin(Name = "ShaderNode")] ShaderNode<GpuVoid> graph,
        [Pin(Name = "Output")] out ComputeStageSource source,
        string name = "Structured stage", bool enabled = true, bool writesEveryTexel = false) =>
        source = new ComputeStageSource(graph, name, enabled && graph != null) { WritesEveryTexel = writesEveryTexel };
}

/// <summary>Exposes a C# stage to the existing VL ComputeStage pins.</summary>
[ProcessNode(FragmentSelection = FragmentSelection.Explicit)]
public sealed class SplitStageSource
{
    private int _revision;

    [Fragment(Order = 0)]
    public SplitStageSource() { }

    public void Update(ComputeStageSource source, out ShaderNode<GpuVoid> graph, out bool forceRecompile,
        out string name, out string profilingName, out bool writeAttributes, out int iterationCount, out bool enabled) =>
        Update(source, out graph, out forceRecompile, out name, out profilingName, out _, out writeAttributes,
            out iterationCount, out enabled);

    [Fragment(Order = 1)]
    public void Update(ComputeStageSource source, out ShaderNode<GpuVoid> graph, out bool forceRecompile,
        out string name, out string profilingName, out string profilingAppend, out bool writeAttributes,
        out int iterationCount, out bool enabled)
    {
        Update(source, out graph, out name, out enabled);
        // Each consumer observes a recompile request once, even if a source is held for several frames.
        forceRecompile = source.Recompile != _revision;
        _revision = source.Recompile;
        profilingName = source.ProfilingName ?? string.Empty;
        profilingAppend = source.ProfilingAppend ?? string.Empty;
        writeAttributes = source.WriteAttributes;
        iterationCount = source.IterationCount;
    }

    public void Update(ComputeStageSource source, out ShaderNode<GpuVoid> graph, out string name, out bool enabled)
    {
        if (source.Region != null)
            throw new InvalidOperationException("Keep Compute Graph on StructuredStage or TextureStage to retain the region.");
        if (source.Resource != null)
            throw new InvalidOperationException("Keep native storage on the C# path or connect a VL resource on the receiving group.");
        if (source.Domain != default || source.Graph is CollectIndices)
            throw new InvalidOperationException("Selection and mapped dispatch require StructuredStage.");
        graph = source.Graph;
        name = source.Name ?? string.Empty;
        enabled = graph != null && source.Enabled;
    }
}
