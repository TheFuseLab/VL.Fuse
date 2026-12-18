using System.Text;
using Fuse.compute;
using Stride.Core.Mathematics;
using VL.Core;
using VL.Core.Import;
using VL.Model;

[assembly: ImportType(typeof(CenteredDivergence), Category = "Fuse.Compute.Experimental")]
[assembly: ImportType(typeof(CenteredPressure), Category = "Fuse.Compute.Experimental")]

namespace Fuse.compute;

/// <summary>Measure the velocity components retained by Project3D at walls.</summary>
[ProcessNode]
public sealed class CenteredDivergence
{
    private readonly NodeContext _context;
    private ProjectionSample _sample;

    [Fragment(Order = 0)]
    public CenteredDivergence([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext)
        => _context = nodeContext;

    [Fragment(Order = 1)]
    public void Update(ShaderNode<float> original, bool enabled, out ShaderNode<float> output)
        => output = enabled ? _sample ??= new ProjectionSample(_context, false, null) : original;
}

/// <summary>One damped Jacobi step for the centered Fluid3D divergence and gradient.</summary>
[ProcessNode]
public sealed class CenteredPressure
{
    private readonly NodeContext _context;
    private ProjectionSample _sample;

    [Fragment(Order = 0)]
    public CenteredPressure([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext)
        => _context = nodeContext;

    [Fragment(Order = 1)]
    public void Update(ShaderNode<float> original, ShaderNode<Int3> pressureIndex, bool enabled,
        out ShaderNode<float> output)
    {
        if (!enabled)
        {
            _sample = null;
            output = original;
            return;
        }

        if (_sample == null || _sample.PressureIndex != pressureIndex)
            _sample = new ProjectionSample(_context, true, pressureIndex);
        output = _sample;
    }
}

internal sealed class ProjectionSample : ShaderNode<float>
{
    internal readonly ShaderNode<Int3> PressureIndex;
    private readonly DynamicIndex _cell;
    private readonly TextureAttribute<float> _mask;
    private readonly TextureAttribute<Vector4> _velocity;
    private readonly TextureAttribute<float> _pressure;
    private readonly TextureAttribute<float> _divergence;

    internal ProjectionSample(NodeContext context, bool pressure, ShaderNode<Int3> pressureIndex)
        : base(context, pressure ? "centeredPressure" : "centeredDivergence")
    {
        var c = new NodeSubContextFactory(context);
        _cell = new DynamicIndex(c.NextSubContext(), null);
        _mask = new TextureAttribute<float>(c.NextSubContext(), "Obstacle", true);
        PressureIndex = pressureIndex;
        if (pressure)
        {
            _pressure = new TextureAttribute<float>(c.NextSubContext(), "Pressure", true);
            _divergence = new TextureAttribute<float>(c.NextSubContext(), "Divergence", true);
            SetInputs([_mask, _cell, _pressure, _divergence, pressureIndex ?? _cell]);
        }
        else
        {
            _velocity = new TextureAttribute<Vector4>(c.NextSubContext(), "Velocity", true);
            SetInputs([_mask, _cell, _velocity]);
        }
    }

    protected override string SourceTemplate()
    {
        if (_mask.TextureCoordinateCount() != 3) return $"float {ID} = 0.0;";
        return CenteredProjection.Source(ID, _cell.ID, _mask.TextureID(), _mask.TextureSize(),
            _velocity?.TextureID(), _pressure?.TextureID(), _divergence?.ID, (PressureIndex ?? _cell).ID);
    }
}

internal static class CenteredProjection
{
    // At i, D samples velocity at q = i +/- e. Project3D zeros that component
    // when q or either of its two neighbors is solid. Otherwise G at q spans
    // i and i +/- 2e. Use exactly the same links for the RHS and the solve.
    internal static string Source(string result, string cell, string mask, Int3 size,
        string velocity, string pressure, string divergence, string read)
    {
        var solve = pressure != null;
        var code = new StringBuilder($$"""
            float {{result}} = 0.0;
            if ({{mask}}[{{cell}}] <= 0.0)
            {
                float linkSum = 0.0;
                int3 extent = int3({{size.X}}, {{size.Y}}, {{size.Z}});
            """);
        if (solve) code.AppendLine("float openCount = 0.0;");
        foreach (var axis in "xyz")
        foreach (var sign in new[] { -1, 1 })
        {
            var step = $"int3({(axis == 'x' ? sign : 0)}, {(axis == 'y' ? sign : 0)}, {(axis == 'z' ? sign : 0)})";
            var add = solve
                ? $"linkSum += {pressure}[{read} + 2 * direction]; openCount += 1.0;"
                : $"float4 flow = {velocity}[middle]; linkSum += {sign}.0 * flow.{axis};";
            code.AppendLine($$"""

                {
                    int3 direction = {{step}};
                    int3 middle = {{cell}} + direction;
                    int3 farCell = middle + direction;
                    if (all(farCell >= 0) && all(farCell < extent) &&
                        {{mask}}[middle] <= 0.0 && {{mask}}[farCell] <= 0.0)
                    {
                        {{add}}
                    }
                }
                """);
        }

        // Two centered half differences give the 1/4 factor. Under-relax
        // oscillatory error and discard stale pressure in isolated pockets.
        code.AppendLine(solve ? $$"""
                float candidate = (linkSum - 4.0 * {{divergence}}) / max(openCount, 1.0);
                if (openCount > 0.0)
                    {{result}} = lerp({{pressure}}[{{read}}], candidate, 0.8);
            }
            """ : $$"""
                {{result}} = 0.5 * linkSum;
            }
            """);
        return code.ToString();
    }
}
