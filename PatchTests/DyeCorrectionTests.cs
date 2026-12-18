using Fuse.compute;
using NUnit.Framework;
using Int3 = Stride.Core.Mathematics.Int3;

namespace PatchTests;

[TestFixture]
public class DyeCorrectionTests
{
    // At x=1 a half-cell shift of [0,1,0] gives 0.5 in both directions.
    // The correction recovers 0.75. A plateau [1,1,0] would produce 1.125,
    // so the whole color vector must fall back, including the other channels.
    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    public void CorrectsBothFieldsOrRejectsTheWholeSample(bool obstacle, bool plateau)
    {
        string Correct(string type, string name, string sample, string field, string offset) =>
            DyeCorrection.Source(type, name, sample, "1.0", offset, "cell", field, "flow", "mask", "s", new Int3(4));
        var shader = $$"""
            Texture3D<float> density : register(t0);
            Texture3D<float4> dye : register(t1);
            Texture3D<float4> flow : register(t2);
            Texture3D<float> mask : register(t3);
            SamplerState s : register(s0);
            RWStructuredBuffer<float4> results : register(u0);
            [numthreads(1,1,1)]
            void main()
            {
                int3 cell = int3(1,1,1);
                float3 start = float3(1.0,1.5,1.5) / 4.0;
                float a = density.SampleLevel(s, start, 0);
                float4 b = dye.SampleLevel(s, start, 0);
                {{Correct("float", "rho", "a", "density", "int3(0,0,0)")}}
                {{Correct("float4", "rgb", "b", "dye", "int3(0,0,0)")}}
                {{Correct("float", "shifted", "a", "density", "int3(1,0,0)")}}
                results[0] = float4(rho, rgb.x, rgb.y, shifted);
            }
            """;

        var actual = ShaderTestRunner.RunWithVolumes(shader,
            (1, x => [x == 1 ? 1 : 0]),
            (4, x => x == 1 ? [1, 1, 1, 1] : [0, plateau && x == 0 ? 1 : 0, 0, 0]),
            (4, _ => [0.5f, 0, 0, 0]),
            (1, x => [obstacle && x == 0 ? 1 : 0]));

        var color = obstacle || plateau ? 0.5f : 0.75f;
        Assert.That(actual, Is.EqualTo(new[] { obstacle ? 0.5f : 0.75f, color, plateau ? 1f : color, 0.5f }));
    }
}
