using System;
using System.IO;
using NUnit.Framework;

namespace PatchTests;

[TestFixture]
public class LinearToSrgbTests
{
    private static float[] Run(string body, params float[] inputs)
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../vl/shaders/FuseCoreColor.sdsl");
        var source = File.ReadAllText(path);
        var start = source.IndexOf("float LinearToSRGB(", StringComparison.Ordinal);
        var last = source.IndexOf("float4 LinearToSRGB(", start, StringComparison.Ordinal);
        var conversions = source[start..(source.IndexOf('}', last) + 1)];
        var shader = $$"""
            {{conversions}}
            StructuredBuffer<float4> samples : register(t0);
            RWStructuredBuffer<float4> result : register(u0);

            [numthreads(1,1,1)]
            void main(uint3 id : SV_DispatchThreadID)
            {
                float4 value = samples[id.x];
                {{body}}
            }
            """;
        return ShaderTestRunner.RunFloat4(shader, inputs.Length / 4, inputs, inputs.Length / 4);
    }

    [TestCase("float4(LinearToSRGB(value.x), LinearToSRGB(value.y), LinearToSRGB(value.z), LinearToSRGB(value.w))")]
    [TestCase("float4(LinearToSRGB(value.xy), LinearToSRGB(value.zw))")]
    [TestCase("float4(LinearToSRGB(value.xyz), LinearToSRGB(value.w))")]
    [TestCase("LinearToSRGB(value)")]
    public void SignedInputsPreserveBlackAndPositiveChannels(string expression)
    {
        float[] inputs = [-0.5f, 0, 0.18f, 1, 4, -1, 0.5f, -0.001f];
        var actual = Run($"result[id.x] = {expression};", inputs);
        for (var i = 0; i < inputs.Length; ++i)
        {
            var x = Math.Max(0, inputs[i]);
            var s1 = Math.Sqrt(x);
            var s2 = Math.Sqrt(s1);
            var expected = 0.662002687 * s1 + 0.684122060 * s2 - 0.323583601 * Math.Sqrt(s2) - 0.0225411470 * x;
            Assert.That(actual[i], Is.EqualTo(expected).Within(0.000002), $"Input {inputs[i]}");
        }
    }

    [Test]
    public void NegativeVoxelDoesNotEraseOtherSamplesAlongTheRay()
    {
        // Texture3DViewer converts each sample before the volume integrator accumulates it.
        var pixels = Run("""
            float3 first = LinearToSRGB(value.xyz);
            float3 second = LinearToSRGB(value.www);
            result[id.x] = float4(first * 0.5 + second * 0.25, 0.75);
            """, -0.5f, 0, 1, 1, 1, 0, 1, -0.5f);
        Assert.That(pixels, Is.EqualTo(new[] { 0.25f, 0.25f, 0.75f, 0.75f, 0.5f, 0f, 0.5f, 0.75f }).Within(0.000002f));
    }
}
