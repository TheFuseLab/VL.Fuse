using System;
using Fuse.compute;
using Stride.Core.Mathematics;
using VL.Core;
using VL.Core.Import;
using VL.Model;

[assembly: ImportType(typeof(VelocitySourceInputs), Category = "Fuse.Compute.Experimental.Grid")]

namespace Fuse.compute;

/// <summary>Converts a world-space jet and an SDF weight for ComposeFluidValue.</summary>
[ProcessNode]
public sealed class VelocitySourceInputs
{
    // ResolveFluidTimeStep in Fuse.Simulation.vl scales seconds before Advect3D.
    internal const float SolverScale = 6f;
    private readonly NodeContext _context;
    private readonly ValueInput<Vector4> _target;
    private readonly ValueInput<float> _gain;
    private readonly ConstantValue<float> _zero = new(0);
    private ShaderNode<float> _mask;
    private ShaderNode<float> _direct;
    private ShaderNode<float> _relaxed;

    [Fragment(Order = 0)]
    public VelocitySourceInputs([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext)
    {
        var factory = new NodeSubContextFactory(nodeContext);
        _target = new ValueInput<Vector4>(factory.NextSubContext(), "JetVelocity");
        _gain = new ValueInput<float>(factory.NextSubContext(), "JetGain");
        _context = factory.NextSubContext();
    }

    [Fragment(Order = 1)]
    public void Update(GridSpace3D grid, Vector3 velocity, ShaderNode<float> mask,
        bool useRate, float rate, float timeStep, bool enabled,
        out ShaderNode<Vector4> target, out ShaderNode<float> blend)
    {
        var valid = TryConvert(grid, velocity, out var value);
        _target.Value = new Vector4(value, 0);
        target = _target;
        var seconds = timeStep == 0 ? 1f / 60 : timeStep;
        var exposure = rate * seconds;
        // Direct mode uses the mask itself. Rate mode uses 1 - exp(-mask * rate * seconds).
        var gain = 1f;
        if (useRate)
            gain = rate > 0 && seconds > 0 && float.IsFinite(exposure) ? -exposure : 0f;
        _gain.Value = enabled && valid ? gain : 0f;

        if (mask == null)
        {
            blend = _zero;
            return;
        }
        if (!ReferenceEquals(mask, _mask))
        {
            _mask = mask;
            var factory = new NodeSubContextFactory(_context);
            var weight = new IntrinsicFunction<float>(factory.NextSubContext(), "saturate", null, [mask]);
            _direct = new Operator<float>(factory.NextSubContext(), [weight, _gain], null, "*");
            var decay = new IntrinsicFunction<float>(factory.NextSubContext(), "exp", null, [_direct]);
            _relaxed = new Operator<float>(factory.NextSubContext(), [new ConstantValue<float>(1), decay], null, "-");
        }
        blend = useRate ? _relaxed : _direct;
    }

    internal static bool TryConvert(GridSpace3D grid, Vector3 velocity, out Vector3 value)
    {
        value = default;
        if (grid == null) return false;
        // A direction uses only the linear inverse. Translation must never accelerate a jet.
        var local = Vector3.TransformNormal(velocity, grid.Inverse);
        if (grid.FlipY) local.Y = -local.Y;
        var size = grid.Resolution;
        local *= new Vector3(size.X, size.Y, size.Z) / SolverScale;
        if (!float.IsFinite(local.X) || !float.IsFinite(local.Y) || !float.IsFinite(local.Z)) return false;
        value = local;
        return true;
    }
}
