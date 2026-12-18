using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Fuse;
using Fuse.function;
using Fuse.Math;
using NUnit.Framework;
using Stride.Core.Mathematics;
using VL.App.ConsoleHost;
using VL.Core;

namespace PatchTests;

[TestFixture]
public class OrientationTests
{
    [TestCase(0, 0, 0, 0, 1, 0)]
    [TestCase(0, 0, 0, 1, 0, 0)]
    [TestCase(0, 2, 0, 0, 1, 0)]
    [TestCase(0, -2, 0, 0, 1, 0)]
    [TestCase(1, 0, 0, 3, 0, 0)]
    [TestCase(1, 2, 3, -2, -4, -6)]
    [TestCase(0.001f, 1, 0, 0, 1, 0)]
    [TestCase(1, 0, 0, 1, 0.0001f, 0)]
    [TestCase(0, 0, 1, 0, 0, 0)]
    [TestCase(0, 0, 1, 0, 1, 0)]
    [TestCase(1, 2, 3, 2, -3, 1)]
    [TestCase(0.0000001f, 0, 0, 0, 1, 0)]
    public void GeneratedAxesAreOrthonormalAndFollowMotion(float dx, float dy, float dz, float ux, float uy, float uz)
    {
        using var host = new ConsoleAppHost(_ => new object(), state => state);
        using var scope = host.MakeCurrent();
        var context = NodeContext.CurrentRoot;
        var direction = new FunctionParameter<Vector3>(context, null);
        var up = new FunctionParameter<Vector3>(context, null, theId: 1);
        Orientation.BuildAxes(context, direction, up, out var x, out var y, out var z);
        var shader = $$"""
            StructuredBuffer<float4> inputs : register(t0);
            RWStructuredBuffer<float4> results : register(u0);
            [numthreads(1,1,1)]
            void main()
            {
                float3 {{direction.ID}} = inputs[0].xyz;
                float3 {{up.ID}} = inputs[1].xyz;
                {{z.BuildSourceCode()}}
                results[0] = float4({{x.ID}}, 0);
                results[1] = float4({{y.ID}}, 0);
                results[2] = float4({{z.ID}}, 0);
            }
            """;
        var data = ShaderTestRunner.RunFloat4(shader, 3, [dx, dy, dz, 0, ux, uy, uz, 0]);
        Assert.That(data.All(float.IsFinite), Is.True);
        var a = new Vector3(data[0], data[1], data[2]);
        var b = new Vector3(data[4], data[5], data[6]);
        var c = new Vector3(data[8], data[9], data[10]);
        var velocity = new Vector3(dx, dy, dz);
        var reference = new Vector3(ux, uy, uz);
        var expectedY = velocity.LengthSquared() == 0 ? Vector3.UnitY : velocity / velocity.Length();
        const float tolerance = 0.00001f;
        Assert.That((b - expectedY).Length(), Is.LessThan(tolerance));
        Assert.That(a.Length(), Is.EqualTo(1).Within(tolerance));
        Assert.That(c.Length(), Is.EqualTo(1).Within(tolerance));
        Assert.That(Vector3.Dot(a, b), Is.Zero.Within(tolerance));
        Assert.That(Vector3.Dot(b, c), Is.Zero.Within(tolerance));
        Assert.That(Vector3.Dot(c, a), Is.Zero.Within(tolerance));
        Assert.That((Vector3.Cross(a, b) - c).Length(), Is.LessThan(tolerance));

        // Preserve the original handedness for ordinary motion and +X for vertical motion.
        var side = Vector3.Cross(expectedY, reference);
        if (dx == 0 && dz == 0 && (dy == 0 || (ux == 0 && uz == 0)))
            Assert.That((a - Vector3.UnitX).Length(), Is.LessThan(tolerance));
        else if (side.LengthSquared() > 0.00001f * reference.LengthSquared())
            Assert.That((a - side / side.Length()).Length(), Is.LessThan(tolerance));
    }

    [Test]
    public void StrideCanParseTheOrientationShader()
    {
        using var host = new ConsoleAppHost(_ => new object(), state => state);
        using var scope = host.MakeCurrent();
        var context = NodeContext.CurrentRoot;
        var direction = new FunctionParameter<Vector3>(context, null);
        var up = new FunctionParameter<Vector3>(context, null, theId: 1);
        Orientation.BuildAxes(context, direction, up, out var x, out _, out _);
        var source = $$"""
            shader OrientationTest
            {
                float3 AxisX(float3 {{direction.ID}}, float3 {{up.ID}})
                {
                    {{x.BuildSourceCode()}}
                    return {{x.ID}};
                }
            };
            """;
        Stride.Shaders.Parser.StrideShaderParser.Parse(source, "OrientationTest.sdsl");
    }

    [Test]
    public void UnconnectedDirectionAndUpRetainTheOriginalPositiveXAndYDefaults()
    {
        using var host = new ConsoleAppHost(_ => new object(), state => state);
        using var scope = host.MakeCurrent();
        Orientation.BuildAxes(NodeContext.CurrentRoot, null, null, out var x, out var y, out var z);
        var shader = $$"""
            RWStructuredBuffer<float4> results : register(u0);
            [numthreads(1,1,1)]
            void main()
            {
                {{y.BuildSourceCode()}}
                results[0] = float4({{x.ID}}, 0);
                results[1] = float4({{y.ID}}, 0);
                results[2] = float4({{z.ID}}, 0);
            }
            """;
        float[] expected = [0, 0, 1, 0, 1, 0, 0, 0, 0, 1, 0, 0];
        Assert.That(ShaderTestRunner.RunFloat4(shader, 3), Is.EqualTo(expected).Within(1e-6));
    }

    [Test]
    public void VelocityUsesTheSharedTransformAndEachAxisReachesItsOutput()
    {
        var root = Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../vl");
        var particles = XDocument.Load(Path.Combine(root, "Fuse.Particles.vl"));
        var transform = XDocument.Load(Path.Combine(root, "Fuse.Transform.vl"));
        static XElement Definition(XDocument file, string name) =>
            file.Descendants("Node").Single(n => (string)n.Attribute("Name") == name).Element("Patch");
        static XElement Call(XElement patch, string name) => patch.Descendants("Node").Single(n =>
            n.Element(XName.Get("NodeReference", "property"))?.Elements("Choice")
                .Any(c => (string)c.Attribute("Name") == name) == true);
        static XElement Pin(XElement owner, string name) =>
            owner.Elements("Pin").Single(p => (string)p.Attribute("Name") == name);
        static XElement Source(XElement patch, XElement target)
        {
            do
            {
                var id = target.Attribute("Id").Value;
                var source = patch.Elements("Link").Select(l => l.Attribute("Ids").Value.Split(','))
                    .Single(ids => ids.Last() == id).First();
                target = patch.Descendants().Single(n => (string)n.Attribute("Id") == source);
            } while (target.Name == "ControlPoint");
            return target;
        }

        var velocity = Definition(particles, "OrientAlongVelocity");
        Assert.That(Source(velocity, Pin(Call(velocity, "OrientAlongVector"), "Direction")),
            Is.SameAs(Pin(Call(velocity, "Velocity (Particle)"), "graph")));
        var inner = Call(Definition(particles, "OrientAlongVector"), "OrientAlongVector");
        Assert.That((string)inner.Element(XName.Get("NodeReference", "property")).Attribute("LastDependency"),
            Is.EqualTo("Fuse.Transform.vl"));
        var dll = transform.Root.Elements("PlatformDependency")
            .Single(e => Path.GetFileName((string)e.Attribute("Location")) == "Fuse.dll");
        Assert.That(File.Exists(Path.Combine(root, (string)dll.Attribute("Location"))), Is.True);
        var shared = Definition(transform, "OrientAlongVector");
        var update = shared.Elements("Patch").Single(p => (string)p.Attribute("Name") == "Update");
        var axes = Call(shared, "BuildAxes");
        foreach (var name in new[] { "Up", "Direction" })
            Assert.That(Source(shared, Pin(axes, name)), Is.SameAs(Pin(update, name)));
        foreach (var name in new[] { "Axis X", "Axis Y", "Axis Z" })
            Assert.That(Source(shared, Pin(update, name)), Is.SameAs(Pin(axes, name)));
    }
}
