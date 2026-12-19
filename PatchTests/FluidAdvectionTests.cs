using System.IO;
using System.Linq;
using System.Threading;
using System.Xml.Linq;
using Fuse;
using Fuse.compute;
using Fuse.ComputeSystem;
using NUnit.Framework;
using Stride.Core.Mathematics;
using VL.App.ConsoleHost;
using VL.Core;

namespace PatchTests;

[TestFixture]
[Apartment(ApartmentState.STA)]
public class FluidAdvectionTests
{
    private static string Process(XElement node) => (string)node.Element(XName.Get("NodeReference", "property"))
        ?.Elements("Choice").LastOrDefault()?.Attribute("Name");
    private static XElement Node(XElement graph, string name) =>
        graph.Element("Canvas").Elements("Node").Single(n => Process(n) == name);
    private static XElement Source(XElement graph, XElement node, string pin)
    {
        var input = node.Elements("Pin").Single(p => (string)p.Attribute("Name") == pin);
        var id = graph.Elements("Link").Select(l => ((string)l.Attribute("Ids")).Split(','))
            .Single(ids => ids[^1] == (string)input.Attribute("Id"))[0];
        return graph.Element("Canvas").Elements("Node")
            .Single(n => n.Elements("Pin").Any(p => (string)p.Attribute("Id") == id));
    }

    [Test]
    public void MatchedProjectionSwitchesBothOperatorsAndKeepsThePressureReset()
    {
        var root = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../.."));
        var doc = XElement.Load(Path.Combine(root, "vl", "Fuse.Simulation.vl"));
        XElement Graph(string name) =>
            doc.Descendants("Node").Single(n => (string)n.Attribute("Name") == name).Element("Patch");
        void CheckControl(XElement graph, string process, string pin)
        {
            var update = graph.Elements("Patch").Single(p => (string)p.Attribute("Name") == "Update");
            var control = update.Elements("Pin").Single(p => (string)p.Attribute("Name") == "Matched Projection");
            Assert.That((string)control.Attribute("DefaultValue"), Is.EqualTo("False"));
            var links = graph.Elements("Link").Select(l => ((string)l.Attribute("Ids")).Split(',')).ToArray();
            var input = Node(graph, process).Elements("Pin").Single(p => (string)p.Attribute("Name") == pin);
            var point = links.Single(ids => ids[^1] == (string)input.Attribute("Id"))[0];
            Assert.That(links.Single(ids => ids[^1] == point)[0], Is.EqualTo((string)control.Attribute("Id")));
        }

        var solver = Graph("Fluid3D");
        var pressure = Graph("Pressure3D");
        var divergence = Graph("Divergence3D");
        CheckControl(solver, "Divergence3D", "Matched Projection");
        CheckControl(solver, "Pressure3D", "Matched Projection");
        CheckControl(divergence, "CenteredDivergence", "Enabled");
        CheckControl(pressure, "CenteredPressure", "Enabled");
        Assert.That(Process(Source(pressure, Node(pressure, "Switch (Boolean)"), "In False")),
            Is.EqualTo("CenteredPressure"));
        Assert.That(Process(Source(pressure, Node(pressure, "CenteredPressure"), "Original")), Is.EqualTo("/"));
        Assert.That(Process(Source(divergence, Node(divergence, "CenteredDivergence"), "Original")), Is.EqualTo("*"));
    }

    [Test]
    public void ProjectedTransportIsInsideEachSubstepAndOptIn()
    {
        var root = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../.."));
        var doc = XElement.Load(Path.Combine(root, "vl", "Fuse.Simulation.vl"));
        var solver = doc.Descendants("Node").Single(n => (string)n.Attribute("Name") == "Fluid3D").Element("Patch");
        var update = solver.Elements("Patch").Single(p => (string)p.Attribute("Name") == "Update");
        var control = update.Elements("Pin").Single(p => (string)p.Attribute("Name") == "Advect Dye After Projection");
        Assert.That((string)control.Attribute("DefaultValue"), Is.EqualTo("False"));
        var links = solver.Elements("Link").Select(l => ((string)l.Attribute("Ids")).Split(',')).ToArray();
        var nodes = solver.Element("Canvas").Elements("Node").ToArray();
        XElement Source(XElement node, string pin)
        {
            var input = node.Elements("Pin").Single(p => (string)p.Attribute("Name") == pin);
            var id = links.Single(ids => ids[^1] == (string)input.Attribute("Id"))[0];
            return nodes.SelectMany(n => n.Elements("Pin")).Single(p => (string)p.Attribute("Id") == id);
        }

        var group = Source(nodes.Single(n => Process(n) == "FluidSubsteps"), "Group").Parent;
        Assert.That(Process(Source(group, "Compute Stage 9").Parent), Is.EqualTo("Project3D"));
        var transport = Source(group, "Compute Stage 10").Parent;
        Assert.That(Process(transport), Is.EqualTo("ComputeStage (Texture)"));
        var late = Source(transport, "ShaderNode");
        Assert.That(Process(late.Parent), Is.EqualTo("SplitFluidAdvection"));
        Assert.That((string)late.Attribute("Name"), Is.EqualTo("After"));
        var early = Source(Source(Source(group, "Compute Stage 3").Parent, "Compute Stage").Parent, "ShaderNode");
        Assert.That(early.Parent, Is.SameAs(late.Parent));
        Assert.That((string)early.Attribute("Name"), Is.EqualTo("Before"));
    }

    [Test]
    public void SeparatesOnlyTracerWritesAndKeepsEntityOrder()
    {
        using var host = new ConsoleAppHost(context => null, state => state);
        using var frame = host.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        var split = new SplitFluidAdvection(c.NextSubContext());
        var velocity = new TextureAttribute<Vector4>(c.NextSubContext(), "Velocity", true);
        var dye = new TextureAttribute<Vector4>(c.NextSubContext(), "DYE", true);
        var density = new TextureAttribute<float>(c.NextSubContext(), "Density", true);
        var temperature = new TextureAttribute<float>(c.NextSubContext(), "Temperature", true);
        var flow = new AssignValue<Vector4>(c.NextSubContext(), velocity, new ConstantValue<Vector4>(Vector4.Zero));
        var color = new AssignValue<Vector4>(c.NextSubContext(), dye, velocity);
        var smoke = new Group(c.NextSubContext(), [velocity,
            new AssignValue<float>(c.NextSubContext(), density, new ConstantValue<float>(1))]);
        var heat = new AssignValue<float>(c.NextSubContext(), temperature, density);
        var original = new Group(c.NextSubContext(), [smoke, heat, flow, color]);

        split.Update(original, false, out var same, out var none);
        Assert.That(same, Is.SameAs(original));
        Assert.That(none, Is.Null);
        split.Update(original, true, out var early, out var late);
        Assert.That(early.Ins, Is.EqualTo(new AbstractShaderNode[] { heat, flow }));
        Assert.That(late.Ins, Is.EqualTo(new AbstractShaderNode[] { smoke, color }));
        var fields = new StageAnalysis<ITextureAttribute>(late).Fields;
        Assert.That(fields.Single(f => f.Attribute.Name == "Velocity").Writes, Is.False);
        Assert.That(fields.Where(f => f.Writes).Select(f => f.Attribute.Name), Is.EquivalentTo(new[] { "Density", "DYE" }));

        split.Update(original, true, out var again, out var cached);
        Assert.That(again, Is.SameAs(early));
        Assert.That(cached, Is.SameAs(late));
        split.Update(new Group(c.NextSubContext(), [flow, smoke]), true, out _, out var changed);
        Assert.That(changed.Ins, Is.EqualTo(new AbstractShaderNode[] { smoke }));
        split.Update(original, false, out same, out none);
        Assert.That(same, Is.SameAs(original));
        Assert.That(none, Is.Null);
    }

    [Test]
    public void MacCormackIsOptInBeforeDissipationAndOnlyEnabledOnDissolveTracers()
    {
        var root = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../.."));
        var doc = XElement.Load(Path.Combine(root, "vl", "Fuse.Simulation.vl"));
        XElement Operation(string node, string operation) => doc.Descendants("Node")
            .Single(n => (string)n.Attribute("Name") == node).Element("Patch").Elements("Patch")
            .Single(p => (string)p.Attribute("Name") == operation);
        static XElement Pin(XElement n, string name) =>
            n.Elements("Pin").Single(p => (string)p.Attribute("Name") == name);
        static XElement Source(XElement graph, XElement pin)
        {
            var id = graph.Descendants("Link").Select(l => ((string)l.Attribute("Ids")).Split(','))
                .Single(ids => ids[^1] == (string)pin.Attribute("Id"))[0];
            return graph.Descendants().Single(n => (string)n.Attribute("Id") == id);
        }

        var advect = Operation("Advect3D", "Update");
        foreach (var operation in new[] { advect, Operation("FluidEntity", "Update"),
                     Operation("FluidEntity (Spectral)", "SetSimulation") })
            Assert.That((string)Pin(operation, "MacCormack").Attribute("DefaultValue"), Is.EqualTo("False"));
        var graph = advect.Parent;
        var correction = graph.Descendants("Node").Single(n => Process(n) == "MacCormackDye");
        var sample = Source(graph, Pin(correction, "Linear"));
        Assert.That(Process(sample.Parent), Is.EqualTo("SampleLevel"));
        var consumers = graph.Descendants("Link").Select(l => ((string)l.Attribute("Ids")).Split(','))
            .Where(ids => ids[0] == (string)sample.Attribute("Id")).ToArray();
        Assert.That(consumers, Has.Length.EqualTo(1), "Dissipation must not bypass correction.");

        var example = XElement.Load(Path.Combine(root, "help/Fluid/3d/Example Dissolve Particles Spheres.vl"));
        var active = example.Descendants("Node").Where(n => Process(n) == "FluidEntity")
            .Where(n => n.Elements("Pin").Any(p => (string)p.Attribute("Name") == "MacCormack"))
            .Where(n => (string)Source(example, Pin(n, "MacCormack")).Attribute("Value") == "True")
            .Select(n => Process(Source(example, Pin(n, "Attribute")).Parent));
        Assert.That(active, Is.EquivalentTo(new[] { "Density (Fluid3D)", "Color (Fluid3D)" }));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void MidpointSamplesTheFrozenVelocityAndRespectsFallbackCoordinates(bool blocked)
    {
        // v(x) = x, starting at x = 1. Euler reaches x = 0. Midpoint reaches
        // x = 0.5. A moving grid supplies its own shifted Euler position x = 2.
        string Trace(string result, string dt, string uv, string offset) =>
            MidpointTrace.Source(result, "flow", "mask", "s", "cell", dt, uv, offset, "0", new Int3(4));
        var shader = $$"""
            Texture3D<float4> flow : register(t0);
            Texture3D<float> mask : register(t1);
            SamplerState s : register(s0);
            RWStructuredBuffer<float4> results : register(u0);
            [numthreads(1,1,1)]
            void main()
            {
                int3 cell = int3(1,1,1);
                float3 start = float3(0.5,1.5,1.5) / 4.0;
                float3 shiftUV = float3(2.5,1.5,1.5) / 4.0;
                {{Trace("traced", "1.0", "start", "int3(0,0,0)")}}
                {{Trace("shifted", "1.0", "shiftUV", "int3(2,0,0)")}}
                {{Trace("outside", "4.0", "start", "int3(0,0,0)")}}
                {{Trace("still", "0.0", "start", "int3(0,0,0)")}}
                results[0] = float4(traced.x, shifted.x, outside.x, still.x);
            }
            """;
        var actual = ShaderTestRunner.RunWithVolumes(shader,
            (4, x => [x, 0, 0, 0]), (1, x => [blocked && x == 0 ? 1 : 0]));
        Assert.That(actual, Is.EqualTo(new[] { blocked ? 0f : 0.5f, 2f, 0f, 1f }));
    }

    [Test]
    public void MidpointIsOptInAndOnlyReplacesVelocity()
    {
        using var host = new ConsoleAppHost(context => null, state => state);
        using var frame = host.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        var node = new MidpointVelocity<Vector4>(c.NextSubContext());
        var step = new ConstantValue<float>(0.1f);
        foreach (var name in new[] { "Velocity", "DYE" })
        {
            var target = new TextureAttribute<Vector4>(c.NextSubContext(), name, true);
            var input = new TextureFunction<Vector4>(c.NextSubContext(), "SampleLevel", target,
                [new SamplerInput(c.NextSubContext()), new ConstantValue<Vector3>(Vector3.Zero),
                    new ConstantValue<float>(0)], null);
            node.Update(input, step, null, false, out var off);
            Assert.That(off, Is.SameAs(input));
            node.Update(input, step, null, true, out var on);
            if (name == "DYE")
            {
                Assert.That(on, Is.SameAs(input));
                continue;
            }

            Assert.That(on, Is.Not.SameAs(input));
            node.Update(input, step, null, true, out var cached);
            Assert.That(cached, Is.SameAs(on));
            var graph = new AssignValue<Vector4>(c.NextSubContext(), target, on);
            var fields = new StageAnalysis<ITextureAttribute>(graph, "Simulation").Fields;
            Assert.That(fields.Single(f => f.Writes).Attribute.Name, Is.EqualTo("Velocity"));
            Assert.That(fields.Single(f => !f.Writes).Attribute.Name, Is.EqualTo("Obstacle"));
        }
    }

    [Test]
    public void MidpointIsWiredBeforeDecayAndVelocityWritesCheckTheCenterCell()
    {
        var root = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../.."));
        var doc = XElement.Load(Path.Combine(root, "vl", "Fuse.Simulation.vl"));
        XElement Graph(string name) =>
            doc.Descendants("Node").Single(n => (string)n.Attribute("Name") == name).Element("Patch");
        foreach (var name in new[] { "Advect3D", "FluidEntity", "FluidEntity (Spectral)" })
        {
            var pin = Graph(name).Elements("Patch").Elements("Pin")
                .Single(p => (string)p.Attribute("Name") == "Midpoint Velocity");
            Assert.That((string)pin.Attribute("DefaultValue"), Is.EqualTo("False"));
        }
        var advection = Graph("Advect3D");
        var midpoint = Node(advection, "MidpointVelocity");
        Assert.That(Source(advection, midpoint, "Linear"), Is.SameAs(Node(advection, "MacCormackDye")));
        var result = midpoint.Elements("Pin").Single(p => (string)p.Attribute("Name") == "Output");
        var consumers = advection.Elements("Link").Select(l => ((string)l.Attribute("Ids")).Split(','))
            .Where(ids => ids[0] == (string)result.Attribute("Id")).Select(ids => ids[^1]).ToHashSet();
        var decay = advection.Element("Canvas").Elements("Node").Single(n => Process(n) == "+" &&
            n.Elements("Pin").Any(p => (string)p.Attribute("Name") == "Input" && consumers.Contains((string)p.Attribute("Id"))));
        var scaled = Source(advection, decay, "Input 2");
        Assert.That(Process(scaled), Is.EqualTo("* (Scalar)"));
        var difference = Source(advection, scaled, "Input");
        Assert.That(Process(difference), Is.EqualTo("-"));
        Assert.That(Source(advection, difference, "Input 2"), Is.SameAs(midpoint));

        foreach (var name in new[] { "Confinement3D", "Project3D" })
        {
            var stage = Graph(name);
            var store = Node(stage, "Set");
            var check = Source(stage, store, "The Source");
            Assert.That(Process(check), Is.EqualTo("CheckObstacle"));
            Assert.That(Process(Source(stage, check, "Obstacle")), Is.EqualTo("Obstacle (Fluid3D)"));
            Assert.That(Process(Source(stage, store, "The Target")), Is.EqualTo("Velocity (Fluid3D)"));
        }
    }

    [Test]
    public void ConfinementDividesByTheClampedLengthOfTheUnbiasedGradient()
    {
        var root = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../.."));
        var doc = XElement.Load(Path.Combine(root, "vl", "Fuse.Simulation.vl"));
        var graph = doc.Descendants("Node").Single(n => (string)n.Attribute("Name") == "Confinement3D").Element("Patch");
        var normal = Source(graph, Node(graph, "Cross"), "Input1");
        Assert.That(Process(normal), Is.EqualTo("/ (Scalar)"));
        var gradient = Source(graph, normal, "Input");
        Assert.That(Process(gradient), Is.EqualTo("* (Scalar)"));
        var maximum = Source(graph, normal, "Scalar");
        Assert.That(Process(maximum), Is.EqualTo("Max"));
        var length = Source(graph, maximum, "Input");
        Assert.That(Process(length), Is.EqualTo("Length"));
        Assert.That(Source(graph, length, "Input"), Is.SameAs(gradient));
        Assert.That(Process(Source(graph, maximum, "Input 2")), Is.EqualTo("Constant"));
    }

    [Test]
    public void MacCormackOnlyCorrectsTheTwoPassiveFieldsAndCachesTheGraph()
    {
        using var host = new ConsoleAppHost(context => null, state => state);
        using var frame = host.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        Check<float>("Density", true);
        Check<Vector4>("DYE", true);
        Check<Vector4>("Velocity", false);
        Check<float>("Temperature", false);

        void Check<T>(string name, bool correct) where T : struct
        {
            var node = new MacCormackDye<T>(c.NextSubContext());
            var target = new TextureAttribute<T>(c.NextSubContext(), name, true);
            var input = new TextureFunction<T>(c.NextSubContext(), "SampleLevel", target,
                [new SamplerInput(c.NextSubContext()), new ConstantValue<Vector3>(Vector3.Zero),
                    new ConstantValue<float>(0)], null);
            var step = new ConstantValue<float>(0.1f);
            node.Update(input, step, null, false, out var off);
            Assert.That(off, Is.SameAs(input));
            node.Update(input, step, null, true, out var on);
            Assert.That(ReferenceEquals(on, input), Is.EqualTo(!correct), name);
            node.Update(input, step, null, true, out var cached);
            Assert.That(cached, Is.SameAs(on));
            if (!correct) return;

            var graph = new AssignValue<T>(c.NextSubContext(), target, on);
            var fields = new StageAnalysis<ITextureAttribute>(graph, "AdvectDye").Fields;
            Assert.That(fields.Where(f => f.Writes).Select(f => f.Attribute.Name), Is.EqualTo(new[] { name }));
            Assert.That(fields.Where(f => !f.Writes).Select(f => f.Attribute.Name),
                Is.EquivalentTo(new[] { "Velocity", "Obstacle" }));
            node.Update(input, step, null, false, out var restored);
            Assert.That(restored, Is.SameAs(input));
        }
    }

    [Test]
    public void NoExtraPassForVelocityOnlyOrInseparableWrites()
    {
        using var host = new ConsoleAppHost(context => null, state => state);
        using var frame = host.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        var split = new SplitFluidAdvection(c.NextSubContext());
        var velocity = new TextureAttribute<Vector4>(c.NextSubContext(), "Velocity", true);
        var dye = new TextureAttribute<Vector4>(c.NextSubContext(), "DYE", true);
        var flow = new AssignValue<Vector4>(c.NextSubContext(), velocity, new ConstantValue<Vector4>(Vector4.Zero));
        var color = new AssignValue<Vector4>(c.NextSubContext(), dye, velocity);
        var mixed = new Group(c.NextSubContext(), [flow, color]);
        foreach (var original in new ShaderNode<GpuVoid>[] { null, flow, new Group(c.NextSubContext(), [flow]),
                     new Group(c.NextSubContext(), [color]), new Group(c.NextSubContext(), [flow, mixed]) })
        {
            split.Update(original, true, out var before, out var after);
            Assert.That(before, Is.SameAs(original));
            Assert.That(after, Is.Null);
        }
    }
}
