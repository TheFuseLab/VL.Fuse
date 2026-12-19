using System;
using Stride.Core.Mathematics;
using VL.Core;
using VL.Core.Import;
using VL.Model;

namespace Fuse.compute;

/// <summary>Applies exponential drag to the shared particle Velocity attribute.</summary>
[ProcessNode]
public sealed class VelocityDamping
{
    private readonly ValueInput<float> _retention;
    private readonly ShaderNode<GpuVoid> _graph;

    [Fragment(Order = 0)]
    public VelocityDamping([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext)
    {
        var context = new NodeSubContextFactory(nodeContext);
        var velocity = new StructuredBufferAttribute<Vector3>(context.NextSubContext(), "Velocity");
        _retention = new ValueInput<float>(context.NextSubContext(), "Retention") { Value = 1f };
        var scaled = new Operator<Vector3>(context.NextSubContext(), [velocity, _retention], null, "*");
        _graph = new AssignValue<Vector3>(context.NextSubContext(), velocity, scaled);
    }

    /// <param name="rate">Damping coefficient in inverse seconds.</param>
    /// <param name="deltaTime">Elapsed simulation time in seconds.</param>
    /// <param name="enabled">Enable this dispatch.</param>
    /// <param name="source">Connect to the VL stage adapter.</param>
    [Fragment(Order = 1)]
    public void Update(float rate, float deltaTime, bool enabled, out ComputeStageSource source)
    {
        _retention.Value = Retention(rate, deltaTime);
        source = new ComputeStageSource(_graph, nameof(VelocityDamping), enabled);
    }

    internal static float Retention(float rate, float deltaTime) =>
        float.IsFinite(rate) && rate > 0 && float.IsFinite(deltaTime) && deltaTime > 0
            ? MathF.Exp(-rate * deltaTime)
            : 1f;
}
