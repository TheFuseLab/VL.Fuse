using Fuse.Core.Base;
using Fuse.compute;
using Stride.Core.Mathematics;
using VL.Core.Import;
using VL.Model;

[assembly: ImportType(typeof(GridProvider), Category = "Fuse.Compute.Experimental.Grid")]
[assembly: ImportType(typeof(GridBox), Category = "Fuse.Compute.Experimental.Grid")]
[assembly: ImportType(typeof(GridPlane), Category = "Fuse.Compute.Experimental.Grid")]

namespace Fuse.compute;

/// <summary>Convert the VL provider's current values to a checked native grid for GridLookup.</summary>
[ProcessNode]
public sealed class GridProvider
{
    private GridSpace3D _grid;

    public void Update(Int3 resolution, Matrix transform, bool flipY, bool setGrid, int countCells,
        out GridSpace3D grid, out BoundingBox worldBounds, out bool valid)
    {
        // The unassigned VL provider returns identity and (1,1,1), but no configured cells.
        if (!setGrid || countCells <= 0)
            _grid = null;
        else if (_grid == null || _grid.Count != countCells || !_grid.Matches(resolution, transform, flipY))
            _grid = GridSpace3D.FromProvider(resolution, transform, flipY, countCells);
        grid = _grid;
        worldBounds = grid?.WorldBounds ?? default;
        valid = grid != null;
    }
}

/// <summary>GridBounds (3D) keeps the signed diagonal used by VL's ScaleVector.</summary>
[ProcessNode]
public sealed class GridBox
{
    public void Update(Matrix transform, out BoundingBox output, out Vector3 center, out Vector3 size)
    {
        center = transform.TranslationVector;
        size = transform.ScaleVector;
        var half = size * .5f;
        output = new BoundingBox(center - half, center + half);
    }
}

/// <summary>GridBounds (2D) returns the selected cell counts in VL's axis order.</summary>
[ProcessNode]
public sealed class GridPlane
{
    public void Update(Int3 resolution, PickTwoXYZ orientation, out Int2 output) =>
        // VL's Switch wraps both positive and negative indices.
        output = ((int)orientation % 3) switch
        {
            0 => new Int2(resolution.X, resolution.Y),
            1 or -2 => new Int2(resolution.X, resolution.Z),
            _ => new Int2(resolution.Z, resolution.Y)
        };
}
