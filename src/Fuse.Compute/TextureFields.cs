using System;
using System.Collections.Generic;
using System.Linq;
using Stride.Core.Mathematics;
using Stride.Graphics;
using VL.Core;

namespace Fuse.compute;

internal sealed class TextureFields
{
    private readonly ComputeStageSource _source;
    private readonly StageAnalysis<ITextureAttribute> _analysis;
    private readonly List<Field> _fields = new();

    public void SetDispatchGlobals(int index, float frameDelta) => _analysis.SetDispatchGlobals(index, frameDelta);
    public StageRenderers Renderers => _analysis.Renderers;

    // The epilogue stores every writable local, including its initial value
    // on branches that did not assign it. Single-buffer snapshots stay mandatory.
    internal bool ReachesStores => _source.WriteAttributes && _analysis.ReachesTextureStores;

    public TextureFields(ComputeStageSource source)
    {
        _source = source;
        var domain = source.Domain;
        if (source.Graph is CollectIndices ||
            domain != default && !domain.Grid.HasValue && !domain.Boundary.HasValue && !domain.FluidBoundary2D)
            throw new NotSupportedException("A texture stage requires full grid or boundary dispatch.");
        _analysis = new StageAnalysis<ITextureAttribute>(source.Graph, source.Name);
        foreach (var entry in _analysis.Fields)
        {
            if (entry.Instances.Any(a => a.Index != null))
                throw new NotSupportedException($"Expected a texture field without an index override: {entry.Attribute.Name}.");
            if (entry.Instances.Any(a => a.DoubleBuffered != entry.Attribute.DoubleBuffered))
                throw new InvalidOperationException($"Conflicting buffering for {entry.Attribute.Name}.");
            _fields.Add(new Field(entry.Instances, entry.Writes && source.WriteAttributes));
        }
        if (_fields.Count == 0) throw new InvalidOperationException("The graph has no texture fields.");
    }

    public void Declare(ITextureStageHost host)
    {
        foreach (var field in _fields) host.DeclareField(field.Attribute);
    }

    internal static DispatchPlan Plan(DispatchDomain domain, Int3 size) => Plan(domain, size, out _);

    private static DispatchPlan Plan(DispatchDomain domain, Int3 size, out GridBoundary? boundary)
    {
        if (domain.Grid is { } grid && grid != size ||
            domain.Boundary is { } edge && edge.Resolution != size)
            throw new InvalidOperationException($"The dispatch resolution must match the texture size {size}.");
        boundary = domain.Boundary;
        if (domain.FluidBoundary2D)
        {
            if (size.Z != 1) throw new NotSupportedException("Fluid boundary dispatch requires a 2D texture.");
            // On a thin texture every texel is already on the perimeter.
            if (size.X >= 3 && size.Y >= 3) boundary = new GridBoundary(size);
        }
        var capacity = checked(size.X * size.Y * size.Z);
        return boundary?.Resolve(capacity) ?? DispatchPlan.Grid(capacity, size);
    }

    public void Bind(NodeContext context, ITextureStageHost host, Action<ShaderNode<GpuVoid>, DispatchPlan> compile)
    {
        var c = new NodeSubContextFactory(context);
        foreach (var field in _fields) field.Bind(c, host);
        var size = _fields[0].Read.TextureSize();
        var dimensions = _fields[0].Read.TextureCoordinateCount();
        if (_fields.Any(f => f.Read.TextureSize() != size || f.Read.TextureCoordinateCount() != dimensions))
            throw new InvalidOperationException("All texture fields in one pass must have the same dimensions.");
        var domain = _source.Domain;
        if (domain.FluidBoundary2D && dimensions != 2)
            throw new NotSupportedException("Fluid boundary dispatch requires a 2D texture.");
        var plan = Plan(domain, size, out var boundary);
        ShaderNode<Int3> write = boundary is { } edge
            ? new GridBoundary.WriteCell(c.NextSubContext(), edge)
            : new Texel(c.NextSubContext(), size);
        ShaderNode<Int3> read = domain.FluidBoundary2D
            ? new DispatchFluidBoundary2D.ReadCell(c.NextSubContext(), write, size)
            : write is GridBoundary.WriteCell cell
                ? new GridBoundary.ReadCell(c.NextSubContext(), cell, size)
                : write;

        var body = new List<AbstractShaderNode> { read };
        var writes = new List<AbstractShaderNode>();
        using var scope = new StageBindingScope();
        _analysis.BindGlobals(scope, c, size, write);
        scope.BindIndices(_analysis.Indices, read, write);
        foreach (var field in _fields)
        {
            var value = field.ReadValue(c, read, dimensions);
            body.Add(value);
            foreach (var attribute in field.Instances)
                scope.BindField(attribute, value, field.Read);
            if (field.Writes)
            {
                AbstractShaderNode index = dimensions == 2 ? new XY(c.NextSubContext(), write) : write;
                writes.Add(new ComputeTextureAbstractSet(c.NextSubContext(), field.Write, index, value));
            }
        }
        body.Add(_source.Graph);
        body.AddRange(writes);
        var input = new Group(c.NextSubContext(), body);
        var output = _source.Region == null ? input : _analysis.Wrap(_source.Region, input, scope, read, write, c, size);
        compile(plan.Prepare(c, output, plan.Extent.X), plan);
    }

    public bool TryPrepare(ITextureStageHost host, CommandList commands, bool preserve)
    {
        foreach (var field in _fields)
            if (!field.Refresh(host)) return false;
        foreach (var field in _fields) field.Prepare(commands, preserve);
        return true;
    }

    public void Publish(ITextureStageHost host)
    {
        foreach (var field in _fields)
            if (field.Writes && field.Attribute.DoubleBuffered) host.SwapTextures(field.Attribute.Name);
    }

    public void Release()
    {
        foreach (var field in _fields) field.Release();
    }

    private sealed class Texel(NodeContext context, Int3 size) : ShaderNode<Int3>(context, "texel")
    {
        protected override string SourceTemplate() => $"""
            if (any(streams.DispatchThreadId >= uint3({size.X}, {size.Y}, {size.Z}))) return;
            int3 {ID} = (int3)streams.DispatchThreadId;
            """;
    }

    private sealed class XY : ShaderNode<Int2>
    {
        public XY(NodeContext context, ShaderNode<Int3> cell) : base(context, "texelXY") => SetInputs([cell]);
        protected override string SourceTemplate() => $"int2 {ID} = {Ins[0].ID}.xy;";
    }

    private sealed class Field(ITextureAttribute[] instances, bool writes)
    {
        public readonly ITextureAttribute[] Instances = instances;
        public ITextureAttribute Attribute => Instances[0];
        public readonly bool Writes = writes;
        public TextureInput Read, Write;
        private Texture _first, _second, _snapshot;

        public void Bind(NodeSubContextFactory c, ITextureStageHost host)
        {
            var key = Attribute.Name;
            host.GetTexture(key, out _first);
            if (_first == null || _first.IsDisposed || _first.Dimension is not (TextureDimension.Texture2D or TextureDimension.Texture3D) ||
                _first.ArraySize != 1 || _first.MipLevels != 1 || !_first.Flags.HasFlag(TextureFlags.ShaderResource))
                throw new InvalidOperationException($"Expected a single-mip 2D or 3D shader texture for {key}.");
            if (TypeHelpers.TextureTypeName(_first, false) !=
                $"{_first.Dimension}<{Attribute.ShaderNode.TypeName()}>")
                throw new InvalidOperationException($"Format {_first.Format} does not match {key}.");
            if (Writes && Attribute.DoubleBuffered)
            {
                host.GetTexturePartner(key, out _second);
                if (_second == null || _second.IsDisposed || ReferenceEquals(_first, _second) ||
                    _second.GraphicsDevice != _first.GraphicsDevice || !_second.Description.Equals(_first.Description))
                    throw new InvalidOperationException($"Expected two matching textures for {key}.");
            }
            if (Writes)
            {
                if (!_first.Flags.HasFlag(TextureFlags.UnorderedAccess))
                    throw new InvalidOperationException($"Texture {key} needs unordered access.");
                // A single-buffered field still needs a stable source for neighbor reads.
                if (!Attribute.DoubleBuffered)
                    _snapshot = Texture.New(_first.GraphicsDevice, _first.Description);
                Write = new TextureInput(c.NextSubContext(), new TextureTypeTracker(true));
                Write.SetTexture(true, _second ?? _first);
            }
            Read = new TextureInput(c.NextSubContext(), new TextureTypeTracker(false));
            Read.SetTexture(false, _snapshot ?? _first);
        }

        public AbstractShaderNode ReadValue(NodeSubContextFactory c, ShaderNode<Int3> index, int dimensions)
        {
            return Attribute switch
            {
                TextureAttribute<float> => Load<float>(),
                TextureAttribute<Vector2> => Load<Vector2>(),
                TextureAttribute<Vector4> => Load<Vector4>(),
                TextureAttribute<int> => Load<int>(),
                TextureAttribute<uint> => Load<uint>(),
                _ => throw new NotSupportedException($"Unsupported texture field {Attribute.Name}.")
            };

            AbstractShaderNode Load<T>() where T : struct => dimensions == 2
                ? new ComputeTextureGet<Int2, T>(c.NextSubContext(), Read, new XY(c.NextSubContext(), index))
                : new ComputeTextureGet<Int3, T>(c.NextSubContext(), Read, index);
        }

        public bool Refresh(ITextureStageHost host)
        {
            host.GetTexture(Attribute.Name, out var active);
            if (active == null || active.IsDisposed || _first.IsDisposed || _second is { IsDisposed: true }) return false;
            if (!ReferenceEquals(active, _first) && !ReferenceEquals(active, _second))
            {
                // Readers follow a compatible active view without swapping the provider to find its partner.
                if (Writes || !Attribute.DoubleBuffered || active.GraphicsDevice != _first.GraphicsDevice ||
                    !active.Description.Equals(_first.Description)) return false;
                _first = active;
            }
            if (_second != null)
            {
                // A provider can replace the inactive side without changing the active handle.
                host.GetTexturePartner(Attribute.Name, out var partner);
                var expected = ReferenceEquals(active, _first) ? _second : _first;
                if (!ReferenceEquals(partner, expected)) return false;
                if (!ReferenceEquals(Write.Value, partner)) Write.Value = partner;
            }
            if (_snapshot == null && !ReferenceEquals(Read.Value, active))
            {
                Read.Value = active;
            }
            return true;
        }

        public void Prepare(CommandList commands, bool preserve)
        {
            if (_snapshot != null) commands.Copy(_first, _snapshot);
            // Even a full-grid dispatch can exit early before the graph's final stores.
            else if (_second != null && preserve) commands.Copy(Read.Value, Write.Value);
        }

        public void Release()
        {
            _snapshot?.Dispose();
            _snapshot = _first = _second = null;
            Read = Write = null;
        }
    }
}
