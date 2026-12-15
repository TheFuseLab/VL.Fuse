using System.IO;
using NUnit.Framework;

namespace PatchTests;

[TestFixture]
public class IdwTests
{
    [Test]
    public void NormalizeInverseSquaresAndShareExactMatches()
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../vl/shaders/FuseIDW.sdsl");
        var source = File.ReadAllText(path);
        var functions = source[(source.IndexOf('{') + 1)..source.LastIndexOf('}')];
        var shader = functions + @"
            RWStructuredBuffer<float4> results : register(u0);

            float4 Weights(float4 distances)
            {
                float4 raw;
                float total = 0;
                [unroll] for (int i = 0; i < 4; i++)
                {
                    raw[i] = IDWWeight(distances[i]);
                    total = IDWAccumulate(raw[i], total);
                }
                float4 normalized;
                [unroll] for (int j = 0; j < 4; j++)
                    normalized[j] = IDWNormalize(raw[j], total);
                return normalized;
            }

            [numthreads(1,1,1)]
            void main(uint3 id : SV_DispatchThreadID)
            {
                float zero = id.x;
                results[0] = Weights(float4(1, 2, 1, 2));
                results[1] = Weights(float4(1, zero, 2, 3));
                results[2] = Weights(float4(zero, 2, zero, 4));
                results[3] = Weights(zero.xxxx);
                results[4] = Weights(float4(1, 2, 1, 2) * 1e-8);
                results[5] = Weights(float4(1, 2, 1, 2) * 1e8);
                results[6] = float4(IDWPower(zero, 0), IDWPower(zero, -1),
                                    IDWPower(0.5, 2), IDWPower(0.25, 0.5));
                results[7] = float4(zero / IDWDivisor(zero), IDWNormalize(zero, zero),
                                    0.125 / IDWDivisor(0.25), IDWDivisor(1));
            }";

        float[] expected = [
            0.4f, 0.1f, 0.4f, 0.1f,
            0, 1, 0, 0,
            0.5f, 0, 0.5f, 0,
            0.25f, 0.25f, 0.25f, 0.25f,
            0.4f, 0.1f, 0.4f, 0.1f,
            0.4f, 0.1f, 0.4f, 0.1f,
            0, 0, 0.25f, 0.5f,
            0, 0, 0.5f, 1
        ];
        var actual = ShaderTestRunner.RunFloat4(shader, expected.Length / 4);
        Assert.That(actual, Is.EqualTo(expected).Within(1e-6f));
    }
}
