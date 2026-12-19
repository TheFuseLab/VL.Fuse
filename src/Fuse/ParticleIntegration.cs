using Fuse.compute;
using Stride.Core.Mathematics;
using VL.Core;

namespace Fuse.Particles;

public static class ParticleIntegration
{
    // A VL region body owns its shader graph. Reusing the same body at different
    // positions within a step invalidates its graph on every call, even on the
    // next frame. Keep one body per sample, scoped to this region instance.
    public static IntegrationSamples<T> CreateSamples<T>(System.Func<T> factory) => new(factory);

    public static void BeginSamples<T>(IntegrationSamples<T> samples) => samples.Begin();

    public static T NextSample<T>(IntegrationSamples<T> samples) => samples.Next();

    public sealed class IntegrationSamples<T> : System.IDisposable
    {
        private System.Func<T> factory;
        private readonly T[] samples = new T[4];
        private int count;
        private int index;

        internal IntegrationSamples(System.Func<T> factory) =>
            this.factory = factory ?? throw new System.ArgumentNullException(nameof(factory));

        internal void Begin() => index = 0;

        internal T Next()
        {
            System.ObjectDisposedException.ThrowIf(factory is null, this);
            if (index == samples.Length)
                throw new System.InvalidOperationException("A particle integration step supports at most four force samples.");
            if (index == count)
            {
                samples[index] = factory();
                count++;
            }
            return samples[index++];
        }

        public void Dispose()
        {
            factory = null;
            for (int i = 0; i < count; i++)
                (samples[i] as System.IDisposable)?.Dispose();
            System.Array.Clear(samples);
            count = 0;
        }
    }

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
