using System;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace PatchTests;

[TestFixture]
public class ReinhardTests
{
    [TestCase("LumaBasedReinhardToneMapping", false)]
    [TestCase("WhitePreservingLumaBasedReinhardToneMapping", true)]
    public void LumaMappingPreservesBlackAndMatchesTheCurveThroughHdr(string function, bool preserveWhite)
    {
        var source = File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory,
            "../../../../vl/shaders/FuseCoreColor.sdsl"));
        int start = source.IndexOf("float3 LumaBasedReinhardToneMapping(", StringComparison.Ordinal);
        int end = source.IndexOf("float3 RomBinDaHouseToneMapping(", start, StringComparison.Ordinal);
        var shader = source[start..end] + $$"""
            StructuredBuffer<float4> colors : register(t0);
            RWStructuredBuffer<float4> results : register(u0);
            [numthreads(1,1,1)]
            void main(uint3 id : SV_DispatchThreadID)
            {
                results[id.x] = float4({{function}}(colors[id.x].rgb), 1);
            }
            """;

        (float r, float g, float b)[] colors =
        [
            (0, 0, 0),
            (1e-12f, 1e-12f, 1e-12f), (1e-6f, 1e-6f, 1e-6f), (0.001f, 0.001f, 0.001f),
            (0.18f, 0.18f, 0.18f), (1, 1, 1), (2, 2, 2),
            (4, 0.5f, 0.1f), (0, 16, 0.25f), (0.01f, 0, 64), (65504, 1, 0)
        ];
        var data = colors.SelectMany(c => new[] { c.r, c.g, c.b, 1f }).ToArray();
        var actual = ShaderTestRunner.RunFloat4(shader, colors.Length, data, colors.Length);

        Assert.Multiple(() =>
        {
            for (int i = 0; i < colors.Length; i++)
            {
                var (r, g, b) = colors[i];
                double luma = 0.2126 * r + 0.7152 * g + 0.0722 * b;
                // Reference curve in double precision, with a white point of 2.
                double mapped = luma / (1 + luma);
                if (preserveWhite) mapped *= 1 + luma / 4;

                for (int channel = 0; channel < 3; channel++)
                {
                    int index = 4 * i + channel;
                    double expected = luma == 0 ? 0 : data[index] * mapped / luma;
                    // Relative tolerance keeps tiny grays distinct from exact black.
                    Assert.That(actual[index], Is.EqualTo(expected).Within(1e-6 * expected),
                        $"{function} at {colors[i]}, channel {channel}");
                }
            }
        });
    }
}
