using System.IO;
using System.Linq;
using System.Xml.Linq;
using NUnit.Framework;

namespace PatchTests;

[TestFixture]
public class ComputePublicApiTests
{
    private static readonly string Root = Path.GetFullPath(
        Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../.."));
    private static readonly XNamespace Property = "property";

    private static XElement Definition(XElement canvas, string name) =>
        canvas.Elements("Node").Single(n => (string)n.Attribute("Name") == name);

    [Test]
    public void PackageForwardsOneComputeSurfaceAndKeepsAdaptersPrivate()
    {
        var root = XElement.Load(Path.Combine(Root, "VL.Fuse.vl"));
        var forwarded = root.Elements("DocumentDependency").Where(d => (bool?)d.Attribute("IsForward") == true)
            .Select(d => Path.GetFullPath((string)d.Attribute("Location"), Root)).ToArray();
        Assert.That(forwarded, Does.Contain(Path.Combine(Root, "vl", "Fuse.Compute.vl")));
        Assert.That(forwarded, Does.Contain(Path.Combine(Root, "vl", "Fuse.Simulation.vl")));
        Assert.That(forwarded.Any(path => Path.GetDirectoryName(path) == Path.Combine(Root, "vl", "compute")), Is.False);
        foreach (var file in new[] { "Fuse.Compute.vl", "Fuse.Simulation.vl" })
        {
            var dependencies = XElement.Load(Path.Combine(Root, "vl", file)).Elements("DocumentDependency");
            Assert.That(dependencies.Where(d => ((string)d.Attribute("Location")).StartsWith("./compute/"))
                .Any(d => (bool?)d.Attribute("IsForward") == true), Is.False);
        }
    }

    [Test]
    public void FluidSolverExposesOneProcessAndKeepsItsHelpersOutOfTheBrowser()
    {
        var simulation = XElement.Load(Path.Combine(Root, "vl", "Fuse.Simulation.vl"));
        XElement Process(string name) => simulation.Descendants("Node")
            .Single(n => (string)n.Attribute("Name") == name)
            .Element("Patch").Element("ProcessDefinition");

        Assert.That((string)Process("Fluid3D").Attribute("Aspects"), Is.Not.EqualTo("Internal"));
        foreach (var name in new[] { "ResolveFluidTimeStep", "FluidSubsteps", "ComposeFluidValue" })
        {
            var process = Process(name);
            Assert.That((string)process.Attribute("Aspects"), Is.EqualTo("Internal"), name);
            Assert.That((string)process.Parent.Parent.Attribute("Aspects"), Is.EqualTo("Internal"), name);
        }
    }

    [Test]
    public void ComputeSystemPreservesTheConcreteOutputAndSchedulesOnlyOnce()
    {
        var canvas = XElement.Load(Path.Combine(Root, "vl", "Fuse.Compute.vl")).Element("Patch").Element("Canvas");
        Assert.That((string)canvas.Attribute("DefaultCategory"), Is.EqualTo("Fuse.Compute"));
        foreach (var name in new[] { "ComputeStage", "Group (ComputeStage)", "StructuredBufferResource", "TextureResource" })
            Assert.That(Definition(canvas, name), Is.Not.Null);

        var process = Definition(canvas, "ComputeSystem").Element("Patch");
        var create = process.Elements("Patch").Single(p => (string)p.Attribute("Name") == "Create");
        var update = process.Elements("Patch").Single(p => (string)p.Attribute("Name") == "Update");
        var attributes = create.Elements("Pin").Single();
        Assert.That((string)attributes.Attribute("Name"), Is.EqualTo("AttributeValues"));
        Assert.That((string)attributes.Attribute("Visibility"), Is.EqualTo("Optional"));
        Assert.That(update.Elements("Pin").Select(pin => (string)pin.Attribute("Name")),
            Is.EqualTo(new[] { "Compute Stage", "External Scheduler", "Enabled", "Output", "Has Changed" }));
        var stages = update.Elements("Pin").First();
        Assert.That((bool)stages.Attribute("IsPinGroup"), Is.True);
        Assert.That((int)stages.Attribute("PinGroupDefaultCount"), Is.EqualTo(1));
        var instance = process.Element("Canvas").Elements("Node").Single();
        Assert.That((string)instance.Element(Property + "NodeReference").Elements("Choice").Last().Attribute("Name"),
            Is.EqualTo("ComputeSystem (Spectral)"));
        Assert.That(instance.Elements("Pin").Any(pin => (string)pin.Attribute("Kind") == "StateOutputPin"), Is.True);

        var spectral = Definition(canvas, "ComputeSystem (Spectral Advanced)");
        var calls = spectral.Descendants(Property + "NodeReference").Elements("Choice")
            .Where(c => (string)c.Attribute("Kind") == "ProcessAppFlag").Select(c => (string)c.Attribute("Name")).ToArray();
        Assert.That(calls.Count(name => name == "ComputeRuntime"), Is.EqualTo(1));
        Assert.That(calls, Does.Contain("StageBindings (Spectral)"));
        Assert.That(calls, Does.Not.Contain("RendererScheduler"));
    }
}
