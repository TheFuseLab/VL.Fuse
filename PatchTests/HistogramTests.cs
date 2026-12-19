using System.IO;
using System.Linq;
using NUnit.Framework;

namespace PatchTests;

[TestFixture]
public class HistogramTests
{
    private static string HistogramFunctions()
    {
        var source = File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory,
            "../../../../vl/shaders/FuseHistogram.sdsl"));
        return source[(source.IndexOf('{') + 1)..source.LastIndexOf('}')];
    }

    [TestCase(new[] { 0, 0, 0 }, 0f, 0f)]
    [TestCase(new[] { 7 }, 0f, 0f)]
    [TestCase(new[] { 0, 0, 1 }, 2f, 1f)]
    [TestCase(new[] { 0, 5, 0, 1, 0 }, 1f, 0.25f)]
    [TestCase(new[] { 1, 2, 0, 0, 3 }, 2.5f, 0.625f)]
    [TestCase(new[] { 0, 1, 1, 0 }, 1.5f, 0.5f)]
    [TestCase(new[] { 8388608, 8388609 }, 1f, 1f)]
    public void MedianReturnsBinAndNormalizedValue(int[] bins, float index, float value)
        => CheckMedian(bins, index, value);

    private static void CheckMedian(int[] bins, float index, float value)
    {
        var shader = HistogramFunctions() + $$"""
            StructuredBuffer<int> bins : register(t0);
            RWStructuredBuffer<float4> results : register(u0);
            [numthreads(1,1,1)]
            void main()
            {
                float bin = histogramMedianIndex(bins, {{bins.Sum()}}.0);
                results[0] = float4(bin, histogramMedianValue(bin, {{bins.Length}}.0), 0, 0);
            }
            """;
        var actual = ShaderTestRunner.RunInt32Input(shader, 1, bins);
        Assert.That(actual[0], Is.EqualTo(index));
        Assert.That(actual[1], Is.EqualTo(value).Within(1e-6));
    }

    [TestCase(new[] { 0, 0, 255 }, 0f)]
    [TestCase(new[] { 0, 255, 255 }, 255f)]
    [TestCase(new[] { 0, 0, 0 }, 0f)]
    [TestCase(new[] { 255, 255, 255 }, 255f)]
    [TestCase(new[] { 0, 64, 255 }, 64f)]
    [TestCase(new[] { 1, 1, 1, 128, 255 }, 1f)]
    [TestCase(new[] { 0, 255 }, 127.5f)]
    public void MedianOfByteSamples(int[] samples, float expected)
    {
        var bins = new int[256];
        foreach (var sample in samples) ++bins[sample];
        CheckMedian(bins, expected, expected / 255f);
    }

    [Test]
    public void StretchPreservesFlatColorsAndScalesNonzeroRanges()
    {
        var shader = HistogramFunctions() + """
            StructuredBuffer<float4> cases : register(t0);
            RWStructuredBuffer<float4> results : register(u0);
            [numthreads(1,1,1)]
            void main(uint3 id : SV_DispatchThreadID)
            {
                float4 v = cases[id.x];
                float factor = histogramStretchFactor(v.x, v.y, v.z);
                results[id.x] = float4(factor, v.x * factor, v.w * factor, 0);
            }
            """;
        (float brightness, float min, float max, float channel, float factor)[] cases =
        [
            (0, 0, 0, 0, 1), (0.4f, 0.4f, 0.4f, 0.4f, 1), (1, 1, 1, 1, 1),
            (0.401f, 0.4f, 0.4f, 0.8f, 1), (2, 2, 2, 4, 1),
            (100f / 255, 100f / 255, 101f / 255, 0.8f, 0),
            (101f / 255, 100f / 255, 101f / 255, 0.8f, 1),
            (0.25f, 0.25f, 0.75f, 1, 0), (0.5f, 0.25f, 0.75f, 0.9f, 0.5f),
            (0.375f, 0.75f, 0.25f, 1, 0.75f), (1, 0, 0.5f, 0.3f, 2)
        ];
        var data = cases.SelectMany(v => new[] { v.brightness, v.min, v.max, v.channel }).ToArray();
        var actual = ShaderTestRunner.RunFloat4(shader, cases.Length, data, cases.Length);
        for (int i = 0; i < cases.Length; ++i)
        {
            var v = cases[i];
            Assert.That(actual[4 * i], Is.EqualTo(v.factor).Within(1e-6), v.ToString());
            Assert.That(actual[4 * i + 1], Is.EqualTo(v.brightness * v.factor).Within(1e-6), v.ToString());
            Assert.That(actual[4 * i + 2], Is.EqualTo(v.channel * v.factor).Within(1e-6), v.ToString());
        }
    }
}
