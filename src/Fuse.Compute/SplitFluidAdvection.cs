using System.Collections.Generic;
using System.Linq;
using Fuse.compute;
using VL.Core;
using VL.Core.Import;
using VL.Model;

[assembly: ImportType(typeof(SplitFluidAdvection), Category = "Fuse.Compute.Experimental")]

namespace Fuse.compute;

/// <summary>Separate passive Fluid3D transport at entity boundaries, before texture binding.</summary>
[ProcessNode]
public sealed class SplitFluidAdvection
{
    private readonly NodeContext _context;
    private Group _source;
    private ShaderNode<GpuVoid> _before;
    private ShaderNode<GpuVoid> _after;

    [Fragment(Order = 0)]
    public SplitFluidAdvection([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext)
        => _context = nodeContext;

    [Fragment(Order = 1)]
    public void Update(ShaderNode<GpuVoid> simulation, bool advectDyeAfterProjection,
        out ShaderNode<GpuVoid> before, out ShaderNode<GpuVoid> after)
    {
        before = simulation;
        after = null;
        if (!advectDyeAfterProjection || simulation is not Group group)
        {
            _source = null;
            _before = _after = null;
            return;
        }

        // The spectral Group changes identity when the entity graphs change.
        // Live uniforms such as Forward and Dissipation reuse both stage roots.
        if (!ReferenceEquals(group, _source))
        {
            (_before, _after) = Partition(group);
            _source = group;
        }
        before = _before;
        after = _after;
    }

    private (ShaderNode<GpuVoid>, ShaderNode<GpuVoid>) Partition(Group source)
    {
        var early = new List<AbstractShaderNode>();
        var late = new List<AbstractShaderNode>();
        var hasVelocity = false;
        foreach (var input in source.Ins)
        {
            if (input is not ShaderNode<GpuVoid> entity) return (source, null);
            var analysis = new StageAnalysis<ITextureAttribute>(entity, "Fluid3D");
            // Splitting a borrowed renderer or a mixed write could reorder side effects.
            if (!analysis.Renderers.IsEmpty) return (source, null);
            var fields = analysis.Fields;
            var writesDye = fields.Any(f => f.Writes && f.Attribute.Name is "Density" or "DYE");
            if (writesDye)
            {
                if (fields.Any(f => f.Writes && f.Attribute.Name is not ("Density" or "DYE")) ||
                    !fields.Any(f => f.Attribute.Name == "Velocity"))
                    return (source, null);
                late.Add(entity);
            }
            else
            {
                hasVelocity |= fields.Any(f => f.Writes && f.Attribute.Name == "Velocity");
                early.Add(entity);
            }
        }

        if (!hasVelocity || late.Count == 0) return (source, null);
        var c = new NodeSubContextFactory(_context);
        return (new Group(c.NextSubContext(), early), new Group(c.NextSubContext(), late));
    }
}
