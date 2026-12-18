using Fuse.compute;
using Stride.Core.Mathematics;
using VL.Core;
using VL.Core.Import;
using VL.Model;

[assembly: ImportType(typeof(GridCoordinates), Category = "Fuse.Compute.Experimental")]
[assembly: ImportType(typeof(GridLookup), Category = "Fuse.Compute.Experimental")]

namespace Fuse.compute;

/// <summary>World centers of the current read and write cells in a regular affine grid.</summary>
[ProcessNode]
public sealed class GridCoordinates
{
    private readonly GridTransform _transform;
    private readonly ValueInput<Int3> _size;
    private readonly ShaderNode<Vector3> _read;
    private readonly ShaderNode<Vector3> _write;
    private GridSpace3D _grid;

    [Fragment(Order = 0)]
    public GridCoordinates([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext)
    {
        var c = new NodeSubContextFactory(nodeContext);
        _transform = new GridTransform(c);
        _size = new ValueInput<Int3>(c.NextSubContext(), "GridResolution");
        _read = Center(true);
        _write = Center(false);

        ShaderNode<Vector3> Center(bool read)
        {
            var cell = new DynamicIndex(c.NextSubContext(), null, read);
            var uvw = new GridCellCenter.Center(c.NextSubContext(), cell, _size);
            return new GridToWorld.World(c.NextSubContext(), uvw, _transform, _size);
        }
    }

    [Fragment(Order = 1)]
    public void Update(Int3 resolution, Matrix transform, bool flipY, out GridSpace3D grid,
        out ShaderNode<Vector3> readCenter, out ShaderNode<Vector3> writeCenter)
    {
        if (_grid == null || !_grid.Matches(resolution, transform, flipY))
        {
            _grid = new GridSpace3D(resolution, transform, flipY);
            _size.Value = resolution;
            _transform.Update(transform, flipY);
        }
        grid = _grid;
        readCenter = _read;
        writeCenter = _write;
    }
}

/// <summary>Look up a world position on the GPU. Outside the grid Cell is (-1, -1, -1).</summary>
[ProcessNode]
public sealed class GridLookup
{
    private readonly GridFromWorld _fromWorld;
    private readonly ValueInput<Int3> _size;
    private readonly NodeContext _context;
    private ShaderNode<Vector3> _uvw;
    private Inside _inside;
    private GridCellIndex.Cell _cell;

    [Fragment(Order = 0)]
    public GridLookup([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext)
    {
        var c = new NodeSubContextFactory(nodeContext);
        _fromWorld = new GridFromWorld(c.NextSubContext());
        _size = new ValueInput<Int3>(c.NextSubContext(), "GridResolution");
        _context = c.NextSubContext();
    }

    [Fragment(Order = 1)]
    public void Update(GridSpace3D grid, ShaderNode<Vector3> position, out ShaderNode<Vector3> uvw,
        out ShaderNode<Int3> cell, out ShaderNode<bool> inside)
    {
        if (grid == null || position == null)
        {
            uvw = null;
            cell = null;
            inside = null;
            return;
        }

        _fromWorld.Update(grid.Inverse, grid.FlipY, position, out uvw, out _);
        _size.Value = grid.Resolution;
        if (!ReferenceEquals(_uvw, uvw))
        {
            var c = new NodeSubContextFactory(_context);
            _inside = new Inside(c.NextSubContext(), uvw);
            _cell = new GridCellIndex.Cell(c.NextSubContext(), uvw, _size, _inside);
            _uvw = uvw;
        }
        cell = _cell;
        inside = _inside;
    }

    private sealed class Inside : ShaderNode<bool>
    {
        public Inside(NodeContext context, ShaderNode<Vector3> uvw) : base(context, "insideGrid") => SetInputs([uvw]);

        protected override string SourceTemplate() =>
            $"bool {ID} = all({Ins[0].ID} >= 0.0) && all({Ins[0].ID} < 1.0);";
    }
}
