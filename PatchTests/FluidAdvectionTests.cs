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
        string Process(XElement node) => (string)node.Element(XName.Get("NodeReference", "property"))
            ?.Elements("Choice").LastOrDefault()?.Attribute("Name");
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
