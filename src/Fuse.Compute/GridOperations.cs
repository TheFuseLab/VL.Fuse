using Fuse.compute;
using Stride.Core.Mathematics;
using VL.Core;
using VL.Core.Import;
using VL.Model;

[assembly: ImportType(typeof(GridEncode), Category = "Fuse.Compute.Experimental.Grid")]
[assembly: ImportType(typeof(GridDecode), Category = "Fuse.Compute.Experimental.Grid")]
[assembly: ImportType(typeof(GridCellCenter), Category = "Fuse.Compute.Experimental.Grid")]
[assembly: ImportType(typeof(GridCellIndex), Category = "Fuse.Compute.Experimental.Grid")]
[assembly: ImportType(typeof(GridToWorld), Category = "Fuse.Compute.Experimental.Grid")]
[assembly: ImportType(typeof(GridFromWorld), Category = "Fuse.Compute.Experimental.Grid")]

namespace Fuse.compute;

// The VL adapters split IGridSpaceProvider. Keep only the uniforms each operation needs.
// Updating a uniform must not replace the shader graph or invalidate the compute stage.
internal sealed class GridSize
{
    private readonly ValueInput<Int3> _size;
    internal NodeContext Operation { get; }

    internal GridSize(NodeContext context)
    {
        var c = new NodeSubContextFactory(context);
        _size = new ValueInput<Int3>(c.NextSubContext(), "GridResolution");
        Operation = c.NextSubContext();
    }

    internal ValueInput<Int3> Update(Int3 resolution)
    {
        _size.Value = resolution;
        return _size;
    }
}

[ProcessNode]
public sealed class GridEncode
{
    // Keep literal dispatch extents and live provider uniforms in the same X-fastest order.
    internal static string Linear(string cell, Int3 size) => Linear(cell, size.X.ToString(), size.Y.ToString());
    private static string Linear(string cell, string width, string height) =>
        $"{cell}.x + {width} * ({cell}.y + {height} * {cell}.z)";

    private readonly GridSize _size;
    private Encode _node;

    [Fragment(Order = 0)]
    public GridEncode([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext) => _size = new(nodeContext);

    [Fragment(Order = 1)]
    public void Update(Int3 resolution, ShaderNode<Int3> cell, out ShaderNode<int> output)
    {
        var size = _size.Update(resolution);
        if (!ReferenceEquals(_node?.Ins[0], cell))
            _node = cell == null ? null : new Encode(_size.Operation, cell, size);
        output = _node;
    }

    private sealed class Encode : ShaderNode<int>
    {
        public Encode(NodeContext c, ShaderNode<Int3> cell, ValueInput<Int3> size) : base(c, "cellId") =>
            SetInputs([cell, size]);

        protected override string SourceTemplate()
        {
            var cell = Ins[0].GetReference();
            var size = Ins[1].ID;
            return $"int {ID} = {Linear(cell, size + ".x", size + ".y")};";
        }
    }
}

[ProcessNode]
public sealed class GridDecode
{
    private readonly GridSize _size;
    private Decode _node;

    [Fragment(Order = 0)]
    public GridDecode([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext) => _size = new(nodeContext);

    [Fragment(Order = 1)]
    public void Update(Int3 resolution, ShaderNode<int> index, out ShaderNode<Int3> output)
    {
        var size = _size.Update(resolution);
        if (!ReferenceEquals(_node?.Ins[0], index))
            _node = index == null ? null : new Decode(_size.Operation, index, size);
        output = _node;
    }

    private sealed class Decode : ShaderNode<Int3>
    {
        public Decode(NodeContext c, ShaderNode<int> index, ValueInput<Int3> size) : base(c, "idCell") =>
            SetInputs([index, size]);

        protected override string SourceTemplate()
        {
            var index = Ins[0].GetReference();
            var size = Ins[1].ID;
            return $"""
                int {ID}_row = {index} / {size}.x;
                int3 {ID} = int3({index} % {size}.x, {ID}_row % {size}.y, {ID}_row / {size}.y);
                """;
        }
    }
}

[ProcessNode]
public sealed class GridCellCenter
{
    private readonly GridSize _size;
    private Center _node;

    [Fragment(Order = 0)]
    public GridCellCenter([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext) => _size = new(nodeContext);

    [Fragment(Order = 1)]
    public void Update(Int3 resolution, ShaderNode<Int3> cell, out ShaderNode<Vector3> output)
    {
        var size = _size.Update(resolution);
        if (!ReferenceEquals(_node?.Ins[0], cell))
            _node = cell == null ? null : new Center(_size.Operation, cell, size);
        output = _node;
    }

    internal sealed class Center : ShaderNode<Vector3>
    {
        internal Center(NodeContext c, ShaderNode<Int3> cell, ValueInput<Int3> size) : base(c, "cellUVW") =>
            SetInputs([cell, size]);

        protected override string SourceTemplate() =>
            $"float3 {ID} = (float3({Ins[0].GetReference()}) + 0.5) / float3({Ins[1].ID});";
    }
}

[ProcessNode]
public sealed class GridCellIndex
{
    private readonly GridSize _size;
    private Cell _node;

    [Fragment(Order = 0)]
    public GridCellIndex([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext) => _size = new(nodeContext);

    // The classic UVWToCell output is raw. GridLookup guards it before conversion.
    [Fragment(Order = 1)]
    public void Update(Int3 resolution, ShaderNode<Vector3> uvw, out ShaderNode<Int3> output)
    {
        var size = _size.Update(resolution);
        if (!ReferenceEquals(_node?.Ins[0], uvw))
            _node = uvw == null ? null : new Cell(_size.Operation, uvw, size);
        output = _node;
    }

    internal sealed class Cell : ShaderNode<Int3>
    {
        internal Cell(NodeContext c, ShaderNode<Vector3> uvw, ValueInput<Int3> size, ShaderNode<bool> inside = null)
            : base(c, "gridCell")
        {
            if (inside == null) SetInputs([uvw, size]);
            else SetInputs([uvw, size, inside]);
        }

        protected override string SourceTemplate()
        {
            var value = $"int3({Ins[0].GetReference()} * float3({Ins[1].ID}))";
            if (Ins.Count == 3) value = $"{Ins[2].ID} ? {value} : int3(-1, -1, -1)";
            return $"int3 {ID} = {value};";
        }
    }
}

internal sealed class GridTransform
{
    internal readonly ValueInput<Matrix> Matrix;
    internal readonly ValueInput<Vector3> Sign;

    internal GridTransform(NodeSubContextFactory c)
    {
        Matrix = new ValueInput<Matrix>(c.NextSubContext(), "GridMatrix");
        Sign = new ValueInput<Vector3>(c.NextSubContext(), "GridAxisSign");
    }

    internal void Update(Matrix matrix, bool flipY)
    {
        Matrix.Value = matrix;
        Sign.Value = new Vector3(1, flipY ? -1 : 1, 1);
    }
}

[ProcessNode]
public sealed class GridToWorld
{
    private readonly GridTransform _transform;
    private readonly ValueInput<Int3> _size;
    private readonly NodeContext _context;
    private World _node;
    private ShaderNode<Vector3> _blend;

    [Fragment(Order = 0)]
    public GridToWorld([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext)
    {
        var c = new NodeSubContextFactory(nodeContext);
        _transform = new GridTransform(c);
        _size = new ValueInput<Int3>(c.NextSubContext(), "GridResolution");
        _context = c.NextSubContext();
    }

    [Fragment(Order = 1)]
    public void Update(Int3 resolution, Matrix transform, bool flipY, ShaderNode<Vector3> uvw,
        ShaderNode<Vector3> blend, out ShaderNode<Vector3> output)
    {
        _transform.Update(transform, flipY);
        _size.Value = resolution;
        if (!ReferenceEquals(_node?.Ins[0], uvw) || !ReferenceEquals(_blend, blend))
        {
            _node = uvw == null ? null : new World(_context, uvw, _transform, _size, blend);
            _blend = blend;
        }
        output = _node;
    }

    internal sealed class World : ShaderNode<Vector3>
    {
        internal World(NodeContext c, ShaderNode<Vector3> uvw, GridTransform transform,
            ValueInput<Int3> size, ShaderNode<Vector3> blend = null) : base(c, "gridPosition")
        {
            if (blend == null) SetInputs([uvw, transform.Matrix, transform.Sign]);
            else SetInputs([uvw, transform.Matrix, transform.Sign, size, blend]);
        }

        protected override string SourceTemplate()
        {
            var local = $"({Ins[0].GetReference()} - 0.5) * {Ins[2].ID}";
            if (Ins.Count == 5) local += $" + ({Ins[4].GetReference()} - 0.5) / float3({Ins[3].ID})";
            return $"float3 {ID} = mul(float4({local}, 1.0), {Ins[1].ID}).xyz;";
        }
    }
}

[ProcessNode]
public sealed class GridFromWorld
{
    private readonly GridTransform _inverse;
    private readonly NodeContext _context;
    private Local _local;
    private UVW _uvw;

    [Fragment(Order = 0)]
    public GridFromWorld([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext)
    {
        var c = new NodeSubContextFactory(nodeContext);
        _inverse = new GridTransform(c);
        _context = c.NextSubContext();
    }

    [Fragment(Order = 1)]
    public void Update(Matrix inverse, bool flipY, ShaderNode<Vector3> position,
        out ShaderNode<Vector3> uvw, out ShaderNode<Vector3> local)
    {
        _inverse.Update(inverse, flipY);
        if (!ReferenceEquals(_local?.Ins[0], position))
        {
            var c = new NodeSubContextFactory(_context);
            _local = position == null ? null : new Local(c.NextSubContext(), position, _inverse);
            _uvw = _local == null ? null : new UVW(c.NextSubContext(), _local);
        }
        local = _local;
        uvw = _uvw;
    }

    private sealed class Local : ShaderNode<Vector3>
    {
        public Local(NodeContext c, ShaderNode<Vector3> position, GridTransform inverse) : base(c, "gridLocal") =>
            SetInputs([position, inverse.Matrix, inverse.Sign]);

        protected override string SourceTemplate() =>
            $"float3 {ID} = mul(float4({Ins[0].GetReference()}, 1.0), {Ins[1].ID}).xyz * {Ins[2].ID};";
    }

    private sealed class UVW : ShaderNode<Vector3>
    {
        public UVW(NodeContext c, Local local) : base(c, "gridUVW") => SetInputs([local]);

        protected override string SourceTemplate() => $"float3 {ID} = {Ins[0].ID} + 0.5;";
    }
}
