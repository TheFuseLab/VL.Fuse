using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using NUnit.Framework;

namespace PatchTests;

[TestFixture]
public class ExponentialDragTests
{
    private static string Call(XElement node) => (string)node
        .Element(XName.Get("NodeReference", "property"))?.Elements("Choice").LastOrDefault()?.Attribute("Name");

    [Test]
    public void DragIntegratorRetainsTheSavedPinsAndBindsTheShaderArgumentsInOrder()
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../vl/Fuse.Particles.vl");
        var node = XDocument.Load(path).Descendants("Node")
            .Single(n => (string)n.Attribute("Name") == "ExponentionDrag (Integrator)");
        var patch = node.Element("Patch");
        var update = patch.Elements("Patch").Single(p => (string)p.Attribute("Name") == "Update");
        Assert.That(update.Elements("Pin").Select(p => (string)p.Attribute("Name")),
            Is.EqualTo(new[] { "Input", "Output", "Delta Time", "ShaderNode" }));

        var canvas = patch.Element("Canvas");
        var call = canvas.Elements("Node").Single(n => Call(n) == "MixinFunction");
        var wires = patch.Elements("Link").Select(l => l.Attribute("Ids").Value.Split(','))
            .ToDictionary(ids => ids[^1], ids => ids[0]);
        XElement Source(XElement target, string name)
        {
            var id = target.Elements("Pin").Single(p => (string)p.Attribute("Name") == name).Attribute("Id").Value;
            return patch.Descendants().Single(e => (string)e.Attribute("Id") == wires[id]);
        }

        Assert.That((string)Source(call, "Mixins").Attribute("Value"), Is.EqualTo("FuseCommonParticlesDragIntegration"));
        Assert.That((string)Source(call, "Function Name").Attribute("Value"), Is.EqualTo("IntegrateExponentialDrag"));
        Assert.That(Source(call, "The Modifiers").Descendants("Item").Select(item => item.Value),
            Is.EqualTo(new[] { "InOut", "InOut", "In", "In", "In" }));
        Assert.That(Call(Source(call, "Arguments").Parent), Is.EqualTo("Position (Particle)"));
        Assert.That(Call(Source(call, "Arguments 2").Parent), Is.EqualTo("Velocity (Particle)"));
        foreach (var (index, pin) in new[] { (3, "Input"), (4, "ShaderNode"), (5, "Delta Time") })
        {
            var checkDefault = Source(call, $"Arguments {index}").Parent;
            var control = Source(checkDefault, "ShaderNode");
            var parameter = update.Elements("Pin").Single(p => (string)p.Attribute("Name") == pin);
            Assert.That(wires[control.Attribute("Id").Value], Is.EqualTo(parameter.Attribute("Id").Value), pin);
        }
    }

    [Test]
    public void ReferenceIntegrationUsesTheZeroSafeGradient()
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory,
            "../../../../help/Particles/Simulation/Reference Integration.vl");
        var patch = XDocument.Load(path).Descendants("Node")
            .Single(n => (string)n.Attribute("Name") == "Application").Element("Patch");
        var normalize = patch.Element("Canvas").Elements("Node").Single(n => Call(n) == "Normalize");
        var used = patch.Elements("Link").Select(l => l.Attribute("Ids").Value.Split(',')[0]).ToHashSet();
        var outputs = normalize.Elements("Pin").Where(p => used.Contains((string)p.Attribute("Id")));
        Assert.That(outputs.Select(p => (string)p.Attribute("Name")), Is.EqualTo(new[] { "NanSafe" }));
    }

    [Test]
    public void PositionAndVelocityMatchConstantAccelerationWithLinearDrag()
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory,
            "../../../../vl/shaders/Particles/FuseCommonParticlesDragIntegration.sdsl");
        var source = File.ReadAllText(path);
        Stride.Shaders.Parser.StrideShaderParser.Parse(source, Path.GetFileName(path));
        var shader = source[(source.IndexOf('{') + 1)..source.LastIndexOf('}')] + """
            StructuredBuffer<float4> cases : register(t0);
            RWStructuredBuffer<float4> results : register(u0);
            [numthreads(1,1,1)]
            void main(uint3 id : SV_DispatchThreadID)
            {
                float2 step = cases[id.x].xy;
                // X coasts, Y accelerates from rest, Z combines both with a nonzero offset.
                float3 p = float3(0, 0, 3.5);
                float3 v = float3(1, 0, -1.25);
                IntegrateExponentialDrag(p, v, float3(0, 1, 1.5), step.x, step.y);
                results[2 * id.x] = float4(p, 0);
                results[2 * id.x + 1] = float4(v, 0);
            }
            """;

        (float drag, float dt)[] cases =
        [
            (0, 0), (0, 1), (-0.0f, 0.125f), (2.11f, 0), (float.Epsilon, 1),
            (1e-12f, 1), (1e-8f, 1f / 64), (1e-5f, 1), (0.001f, 0.125f),
            (2.11f, 1f / 60), (0.24999f, 1), (0.25f, 1), (0.25001f, 1),
            (1, 1), (2.11f, 0.5f), (200, 1), (1e6f, 0.01f),
            (-1e-6f, 1), (-0.5f, 1), (2, -0.125f)
        ];
        var input = cases.SelectMany(c => new[] { c.drag, c.dt, 0f, 0f }).ToArray();
        var output = ShaderTestRunner.RunFloat4(shader, 2 * cases.Length, input, cases.Length);
        for (int i = 0; i < cases.Length; i++)
        {
            double drag = cases[i].drag, dt = cases[i].dt;
            double x = drag * dt;
            double decay = Math.Exp(-x);
            // Simpson integration avoids cancellation in the double-precision reference near zero.
            double mid = Math.Exp(-0.5 * x);
            double vTime = Math.Abs(x) < 0.001 ? dt * (1 + 4 * mid + decay) / 6 : (1 - decay) / drag;
            double aTimeSquared = Math.Abs(x) < 0.001 ? dt * dt * (1 + 2 * mid) / 6 : (dt - vTime) / drag;
            double[] expected = [
                vTime, aTimeSquared, 3.5 - 1.25 * vTime + 1.5 * aTimeSquared, 0,
                decay, vTime, -1.25 * decay + 1.5 * vTime, 0
            ];
            Assert.That(output[(8 * i)..(8 * i + 8)], Is.EqualTo(expected).Within(3e-6),
                $"drag={drag}, dt={dt}");
        }
    }
}
