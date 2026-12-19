using Fuse.compute;
using Stride.Core.Mathematics;
using VL.Core;

namespace Fuse.Particles;

public static class ParticleIntegration
{
    /// <summary>
    /// Divide a force or scalar coefficient by the particle mass. A slot without
    /// a positive, normal, finite mass contributes nothing to the update.
    /// </summary>
    public static ShaderNode<T> DivideByMass<T>(NodeContext nodeContext, ShaderNode<T> input, ShaderNode<float> mass)
        => new MassQuotient<T>(nodeContext, input, mass);

    private sealed class MassQuotient<T> : ShaderNode<T>
    {
        public MassQuotient(NodeContext context, ShaderNode<T> input, ShaderNode<float> mass)
            : base(context, "massQuotient")
        {
            // Retain the defaults of the original scalar division node.
            SetInputs([input ?? ConstantHelper.FromFloat<T>(1), mass ?? new ConstantValue<float>(1)]);
        }

        protected override string SourceTemplate()
        {
            // Bit comparisons also reject NaN/Inf under fast math and subnormals
            // that the GPU may flush to zero. Selections may evaluate both arms,
            // so select the denominator before performing the division.
            return $$"""
                ${resultType} ${resultName};
                {
                    float particleMass = {{Ins[1].GetReference()}};
                    uint massBits = asuint(particleMass);
                    bool validMass = massBits >= (uint)0x00800000 && massBits < (uint)0x7f800000;
                    ${resultName} = (validMass ? {{Ins[0].GetReference()}} : 0.0) / (validMass ? particleMass : 1.0);
                }
                """;
        }
    }

    /// <summary>
    /// Use a prescribed velocity in world units per second, or the current
    /// velocity after Pre Integration when the vector input is unconnected.
    /// </summary>
    public static ShaderNode<GpuVoid> IntegrateVelocity(NodeContext nodeContext, ShaderNode<Vector3> input,
        ShaderNode<Vector3> position, ShaderNode<Vector3> velocity, ShaderNode<float> stepSize)
    {
        var factory = new NodeSubContextFactory(nodeContext);
        var setVelocity = input == null ? null : new AssignValue<Vector3>(factory.NextSubContext(), velocity, input);
        var delta = new Operator<Vector3>(factory.NextSubContext(), [velocity, stepSize], null, "*");
        var next = new Operator<Vector3>(factory.NextSubContext(), [position, delta], null, "+");
        var move = new AssignValue<Vector3>(factory.NextSubContext(), position, next);
        return new Group(factory.NextSubContext(), [setVelocity, move]);
    }
}
