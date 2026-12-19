using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Xml.Linq;
using NUnit.Framework;

namespace PatchTests;

[TestFixture]
public class VectorRotationTests
{
    private static string Library(string path) =>
        Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../vl", path);

    [Test]
    public void RotationInfersVector3ForAnUnboundFunctionParameter()
    {
        // MixinFunction accepts arbitrary shader nodes. The rotation must supply the
        // concrete input type when the caller uses FunctionParameter without an override.
        var rotation = XDocument.Load(Library("Fuse.Transform.vl")).Descendants("Node")
            .Single(n => (string)n.Attribute("Name") == "Rotate (Vector)(Quaternion)");
        var update = rotation.Element("Patch").Elements("Patch").Single(p => (string)p.Attribute("Name") == "Update");
        var vector = update.Elements("Pin").Single(p => (string)p.Attribute("Name") == "Vector");
        var annotation = vector.Element(XName.Get("TypeAnnotation", "property"));
        Assert.That(annotation, Is.Not.Null);
        Assert.That(annotation.Descendants("Choice").Select(c => (string)c.Attribute("Name")),
            Is.EqualTo(new[] { "ShaderNode", "Vector3" }));
    }

    [Test]
    public void ShaderRotatesSamplePositionsLikeYawPitchRollInRadians()
    {
        var source = File.ReadAllText(Library("shaders/FuseCoreTransform.sdsl"));
        string Function(string signature)
        {
            var start = source.IndexOf(signature, StringComparison.Ordinal);
            return source[start..(source.IndexOf('}', start) + 1)];
        }

        var shader = $$"""
            {{Function("float4 CreateQuatRotationYawPitchRoll(")}}
            {{Function("float3 rotateVector(")}}
            StructuredBuffer<float4> cases : register(t0);
            RWStructuredBuffer<float4> results : register(u0);
            [numthreads(1,1,1)]
            void main(uint3 id : SV_DispatchThreadID)
            {
                float3 v = cases[2 * id.x].xyz;
                float3 a = cases[2 * id.x + 1].xyz;
                float4 q = CreateQuatRotationYawPitchRoll(a.x, a.y, a.z);
                results[id.x] = float4(rotateVector(q, v), 0);
            }
            """;
        const float turn = MathF.PI / 2;
        float[] input = [
            1, -2, 3, 0, 0, 0, 0, 0,
            1, 0, 0, 0, turn, 0, 0, 0,
            0, 1, 0, 0, 0, -turn, 0, 0,
            1, 0, 0, 0, 0, 0, turn, 0,
            1, -2, 3, 0, 0.125f, -0.0625f, 0.25f, 0,
            0, 0, 0, 0, 1, 2, 3, 0
        ];
        int count = input.Length / 8;
        var result = ShaderTestRunner.RunFloat4(shader, count, input, count);
        for (int i = 0; i < count; i++)
        {
            int k = 8 * i;
            var point = new Vector3(input[k], input[k + 1], input[k + 2]);
            var q = Quaternion.CreateFromYawPitchRoll(input[k + 4], input[k + 5], input[k + 6]);
            var expected = Vector3.Transform(point, q);
            var actual = new Vector3(result[4 * i], result[4 * i + 1], result[4 * i + 2]);
            Assert.That(Vector3.Distance(actual, expected), Is.LessThan(1e-5f), $"Case {i}");
        }
    }
}
