using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Xml.Linq;
using NUnit.Framework;

namespace PatchTests;

[TestFixture]
public class CircularFractalTests
{
    [Test]
    public void WholeAndPartialOctavesMatchReferenceIncludingTheOrigin()
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../vl/Fuse.Domain.vl");
        var node = XDocument.Load(path).Descendants("Node")
            .Single(e => (string)e.Attribute("Name") == "CircularFractal");
        var template = node.Descendants("Pad").Single(e => (string)e.Attribute("Comment") == "codeTemplate");
        var shader = template.Attribute("Value").Value.Replace("${signature}", "Field") + @"
            StructuredBuffer<float4> cases : register(t0);
            RWStructuredBuffer<float4> results : register(u0);

            [numthreads(1,1,1)]
            void main(uint3 id : SV_DispatchThreadID)
            {
                float4 samplePoint = cases[id.x];
                float3 p = samplePoint.xyz;
                float n = samplePoint.w;
                float3 offsets = float3(-0.5, -0.7, -1.5);
                results[id.x] = float4(
                    Field(p, offsets, n, 14, 2.3),
                    Field(p, float3(-0.64, -0.66, -1.26), n, 19.12, 2.25),
                    Field(p, 0, n, 14, 2.3),
                    Field(p, offsets, n, 0, 2.3));
            }";

        float[] octaves = [-1, 0, 1e-6f, 0.5f, 0.9999f, 1, 1.0001f, 2, 2.25f, 7.9999f, 8, 8.0001f, 10.21f];
        Vector3[] points = [Vector3.Zero, new(1e-8f, 0, 0), new(-0.15f, 0.42f, 0.3f), new(0.5f, 0.5f, 0)];
        var inputs = (from p in points from n in octaves select new Vector4(p, n)).ToArray();
        var data = inputs.SelectMany(v => new[] { v.X, v.Y, v.Z, v.W }).ToArray();
        var results = ShaderTestRunner.RunFloat4(shader, inputs.Length, data, inputs.Length);
        var offsets = new Vector3(-0.5f, -0.7f, -1.5f);
        Assert.Multiple(() =>
        {
            for (int i = 0; i < inputs.Length; ++i)
            {
                var v = inputs[i];
                var p = new Vector3(v.X, v.Y, v.Z);
                var expected = new[]
                {
                    Reference(p, offsets, v.W, 14, 2.3),
                    Reference(p, new(-0.64f, -0.66f, -1.26f), v.W, 19.12, 2.25),
                    Reference(p, Vector3.Zero, v.W, 14, 2.3),
                    Reference(p, offsets, v.W, 0, 2.3)
                };
                for (int channel = 0; channel < 4; ++channel)
                    Assert.That(results[4 * i + channel], Is.EqualTo(expected[channel]).Within(0.0001),
                        $"Position {p}, octaves {v.W}, channel {channel}");
            }
        });
    }

    private static double Reference(Vector3 p, Vector3 offsets, double octaves, double strength, double exponent)
    {
        if (octaves <= 0) return 0;
        if (octaves < 1) return octaves * Reference(p, offsets, 1, strength, exponent);

        // Sum the full steps first, then include only the requested part of the next one.
        int whole = (int)octaves;
        double fraction = octaves - whole;
        double sum = 0, total = 0, previous = 0;
        for (int i = 0; i <= whole; ++i)
        {
            double weight = Math.Exp(-i / 15.0) * (i == whole ? fraction : 1);
            float mag = p.LengthSquared();
            sum += weight * Math.Exp(-strength * Math.Pow(Math.Abs(mag - previous), exponent));
            total += weight;
            previous = mag;
            p = Vector3.Abs(p) / Math.Max(mag, 1e-12f) + offsets;
        }
        return 7 * Math.Sqrt(sum) / total - 2.0 / 3;
    }
}
