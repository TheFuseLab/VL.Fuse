using Fuse.compute;
using Stride.Core.Mathematics;
using VL.Core.Import;
using VL.Model;

[assembly: ImportType(typeof(FluidVelocityBasis), Category = "Fuse.Compute.Experimental.Grid")]

namespace Fuse.compute;

/// <summary>Maps the XYZ channels of Fluid3D velocity to world units per second.</summary>
[ProcessNode]
public sealed class FluidVelocityBasis
{
    // ResolveFluidTimeStep in Fuse.Simulation.vl scales seconds before Advect3D.
    internal const float SolverScale = 6f;

    public void Update(GridSpace3D grid, out Matrix basis)
    {
        if (grid == null)
        {
            basis = default;
            return;
        }

        // Stride uses row vectors. Undo the per-axis cell scale and Y reflection
        // before transforming the direction. IntegratePosition applies delta time.
        var size = grid.Resolution;
        var scale = new Vector3(SolverScale / size.X,
            (grid.FlipY ? -SolverScale : SolverScale) / size.Y, SolverScale / size.Z);
        basis = Matrix.Scaling(scale) * grid.Transform;
        basis.TranslationVector = Vector3.Zero;
    }
}
