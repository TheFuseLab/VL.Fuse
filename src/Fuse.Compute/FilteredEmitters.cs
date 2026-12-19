using Fuse.compute;
using VL.Core;
using VL.Core.Import;
using VL.Model;

[assembly: ImportType(typeof(ConditionalEmitter), Category = "Fuse.Compute.Experimental")]
[assembly: ImportType(typeof(ProbabilityEmitter), Category = "Fuse.Compute.Experimental")]

namespace Fuse.compute;

/// <summary>Try up to Max Emitted Particles Count free slots. Only run On Emit where Condition is true.
/// Rejected slots are available to the pool again on the next step.</summary>
[ProcessNode(FragmentSelection = FragmentSelection.Explicit)]
public sealed class ConditionalEmitter
{
    private readonly FilteredEmission _emission;

    [Fragment(Order = 0)]
    public ConditionalEmitter([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext)
        => _emission = new FilteredEmission(nodeContext, nameof(ConditionalEmitter));

    [Fragment(Order = 1)]
    public void Update(FreeSlots pool, ShaderNode<GpuVoid> onEmit, ShaderNode<bool> condition,
        out ComputeStageSource source, int maxEmittedParticlesCount = 1000000, bool enabled = true)
        => source = _emission.Build(pool, onEmit, condition, null, maxEmittedParticlesCount, enabled);
}

/// <summary>Try free slots where the supplied zero-to-one Random Sample is below Probability.
/// Connect Random (Fuse.Compute.Random) to control the seed and frame in VL. Default probability is 0.001.</summary>
[ProcessNode(FragmentSelection = FragmentSelection.Explicit)]
public sealed class ProbabilityEmitter
{
    private readonly FilteredEmission _emission;
    private readonly ConstantValue<float> _default = new(0.001f);

    [Fragment(Order = 0)]
    public ProbabilityEmitter([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext)
        => _emission = new FilteredEmission(nodeContext, nameof(ProbabilityEmitter));

    [Fragment(Order = 1)]
    public void Update(FreeSlots pool, ShaderNode<GpuVoid> onEmit, ShaderNode<float> randomSample,
        ShaderNode<float> probability, out ComputeStageSource source,
        int maxEmittedParticlesCount = 1000000, bool enabled = true)
        => source = _emission.Build(pool, onEmit, randomSample, probability ?? _default, maxEmittedParticlesCount, enabled);
}

internal sealed class FilteredEmission(NodeContext context, string name)
{
    private readonly EmissionStage _stage = new();
    private Group _graph;
    private ShaderNode<GpuVoid> _birth;
    private Guard _guard;

    internal ComputeStageSource Build(FreeSlots pool, ShaderNode<GpuVoid> birth,
        AbstractShaderNode sample, ShaderNode<float> threshold, int amount, bool enabled)
    {
        if (sample == null) return default;
        _stage.Update(pool, birth, amount, out var source, enabled);
        if (source.Graph == null) return default;
        if (!ReferenceEquals(_birth, birth) || !ReferenceEquals(_guard?.Sample, sample) ||
            !ReferenceEquals(_guard.Threshold, threshold))
        {
            var c = new NodeSubContextFactory(context);
            _guard = new Guard(c.NextSubContext(), sample, threshold);
            _graph = new Group(c.NextSubContext(), [_guard, birth]);
            _birth = birth;
        }
        return source with { Graph = _graph, Name = name };
    }

    private sealed class Guard : ShaderNode<GpuVoid>
    {
        internal readonly AbstractShaderNode Sample;
        internal readonly ShaderNode<float> Threshold;

        internal Guard(NodeContext context, AbstractShaderNode sample, ShaderNode<float> threshold)
            : base(context, "filterBirth")
        {
            Sample = sample;
            Threshold = threshold;
            if (threshold == null) SetInputs([sample]);
            else SetInputs([sample, threshold]);
        }

        protected override string SourceTemplate() => Threshold == null
            ? $"if (!({Sample.GetReference()})) return;"
            : $"if (!({Sample.GetReference()} < {Threshold.GetReference()})) return;";
    }
}
