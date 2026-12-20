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

    [TestCase("Fuse.Particles.vl", "IntegrationPass", null)]
    [TestCase("Fuse.Simulation.vl", "FluidOperator (Grid Space)", null)]
    [TestCase("Fuse.Simulation.vl", "CheckObstacle", "Fuse.Simulation.Fluid.3D.Pressure3D")]
    public void ImplementationProcessesAreInternal(string file, string name, string category)
    {
        var doc = XElement.Load(Path.Combine(Root, "vl", file));
        var node = doc.Descendants("Node").Single(n => (string)n.Attribute("Name") == name
            && (category == null || (string)n.Attribute("Category") == category));
        Assert.That((string)node.Attribute("Aspects"), Is.EqualTo("Internal"));
        Assert.That((string)node.Element("Patch").Element("ProcessDefinition").Attribute("Aspects"),
            Is.EqualTo("Internal"));
    }

    [Test]
    public void LegacyPressureCheckForwardsTheOriginalPinsToTheInternalSolver()
    {
        var doc = XElement.Load(Path.Combine(Root, "vl", "Fuse.Simulation.vl"));
        var patch = doc.Descendants("Node").Single(n => (string)n.Attribute("Name") == "CheckObstacle" &&
            (string)n.Attribute("Category") == "Main.Pressure3D").Element("Patch");
        Assert.That((string)patch.Element("ProcessDefinition").Attribute("Aspects"), Is.EqualTo("Obsolete"));
        var call = patch.Element("Canvas").Elements("Node").Single();
        var reference = call.Element(Property + "NodeReference");
        Assert.That((string)reference.Attribute("LastCategoryFullName"), Is.EqualTo("Fuse.Simulation.Fluid.3D.Pressure3D"));
        Assert.That((string)reference.Elements("Choice").Last().Attribute("Name"), Is.EqualTo("CheckObstacle"));
        var pins = patch.Elements("Patch").Single(q => (string)q.Attribute("Name") == "Update").Elements("Pin").ToArray();
        Assert.That(pins.Select(q => (string)q.Attribute("Name")),
            Is.EqualTo(new[] { "Obstacle", "Input", "Default", "Output", "Mask" }));
        var edges = patch.Elements("Link").Select(q => ((string)q.Attribute("Ids")).Split(','))
            .ToDictionary(ids => ids[0], ids => ids[^1]);
        foreach (var pin in pins)
        {
            var inner = call.Elements("Pin").Single(q => (string)q.Attribute("Name") == (string)pin.Attribute("Name"));
            var pair = (string)pin.Attribute("Kind") == "InputPin" ? (pin, inner) : (inner, pin);
            Assert.That(edges[edges[(string)pair.Item1.Attribute("Id")]], Is.EqualTo((string)pair.Item2.Attribute("Id")));
        }
    }

    [TestCase("FluidOperator", "Obsolete", 3)]
    [TestCase("FluidOperator (Grid Space)", "Internal", 4)]
    public void FluidOperatorPreservesTheSavedDelegateArity(string name, string aspect, int arity)
    {
        var doc = XElement.Load(Path.Combine(Root, "vl", "Fuse.Simulation.vl"));
        var patch = doc.Descendants("Node").Single(n => (string)n.Attribute("Name") == name).Element("Patch");
        Assert.That((string)patch.Element("ProcessDefinition").Attribute("Aspects"), Is.EqualTo(aspect));
        var invoke = patch.Descendants(Property + "NodeReference").Single(r =>
            (string)r.Attribute("LastCategoryFullName") == $"Primitive.Delegates.Delegate ({arity} -> 1)");
        Assert.That(invoke.Parent.Elements("Pin").Count(p => ((string)p.Attribute("Name")).StartsWith("Arg ")),
            Is.EqualTo(arity));
        var update = patch.Elements("Patch").Single(q => (string)q.Attribute("Name") == "Update");
        Assert.That(update.Elements("Pin").Select(q => (string)q.Attribute("Name")), Is.EqualTo(new[] { "Create", "Update" }));
    }

    [TestCase("Introduction/Explanation What is ComputeSystem", "ComputeSystem")]
    [TestCase("Introduction/Explanation What is ComputeSystem", "ComputeStage")]
    [TestCase("Introduction/Explanation What is ComputeSystem", "ComputeStage (StructuredBuffer)")]
    [TestCase("Fluid/3d/Explanation Fluid Introduction", "Fluid3D")]
    public void PackageEntryPointsHaveOnePrimaryExample(string path, string name)
    {
        var doc = XElement.Load(Path.Combine(Root, "help", path + ".vl"));
        var focus = doc.Descendants("Node").Where(n => (string)n.Element(Property + "HelpFocus") == "High");
        Assert.That(focus.Count(n => (string)n.Element(Property + "NodeReference")?
            .Elements("Choice").LastOrDefault()?.Attribute("Name") == name), Is.EqualTo(1));
    }

    [Test]
    public void TextureProviderUsesTheTypedFormatAndKeepsResolutionPins()
    {
        var canvas = XElement.Load(Path.Combine(Root, "vl", "Fuse.Compute.vl")).Element("Patch").Element("Canvas");
        var provider = Definition(canvas, "ComputeTexture").Element("Patch");
        var format = provider.Elements("Patch").Single(p => (string)p.Attribute("Name") == "TextureFormat (Internal)");
        var calls = provider.Element("Canvas").Elements("Node");
        var getFormat = calls.Single(n => n.Element(Property + "NodeReference").Elements("Choice")
            .Any(c => (string)c.Attribute("Name") == "GetPixelFormat"));
        string Pin(XElement owner, string name) =>
            (string)owner.Elements("Pin").Single(p => (string)p.Attribute("Name") == name).Attribute("Id");
        var links = provider.Elements("Link").Select(l => ((string)l.Attribute("Ids")).Split(',')).ToArray();
        void AssertConnected(string source, string target)
        {
            var controls = provider.Element("Canvas").Elements("ControlPoint").Select(c => (string)c.Attribute("Id"));
            for (var i = 0; i < links.Length; i++)
            {
                source = links.Single(l => l[0] == source).Last();
                if (!controls.Contains(source)) break;
            }
            Assert.That(source, Is.EqualTo(target));
        }
        AssertConnected(Pin(format, "The Value"), Pin(getFormat, "Abstract Shader Node"));
        AssertConnected(Pin(getFormat, "Result"), Pin(format, "Output"));

        var resolution = Definition(canvas, "Resolution (Attribute)").Element("Patch");
        var update = resolution.Elements("Patch").Single(p => (string)p.Attribute("Name") == "Update");
        Assert.That(update.Elements("Pin").Select(p => (string)p.Attribute("Name")),
            Is.EqualTo(new[] { "Attribute", "Resolution" }));
        var adapter = resolution.Descendants(Property + "NodeReference")
            .Single(r => r.Elements("Choice").Any(c => (string)c.Attribute("Name") == "TextureResolution"));
        Assert.That((string)adapter.Attribute("LastDependency"), Is.EqualTo("Fuse.Compute.Experimental.vl"));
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

        // The public Spectral object supports IRenderer.Draw. It must use the same execution
        // scope and error handling as the renderer that the automatic scheduler queues.
        var body = spectral.Element("Patch");
        var runtime = body.Element("Canvas").Elements("Node").Single(n => Choice(n) == "ComputeRuntime");
        var draw = body.Descendants("Node").Single(n => Choice(n) == "Draw");
        Assert.That((string)draw.Element(Property + "NodeReference").Attribute("LastCategoryFullName"),
            Is.EqualTo("Stride.API.Rendering.IRenderer"));
        var pads = body.Element("Canvas").Elements("Pad").ToDictionary(n => (string)n.Attribute("Id"));
        var links = body.Elements("Link").Select(l => ((string)l.Attribute("Ids")).Split(',')).ToArray();
        var write = pads[links.Single(l => l[0] == Pin(runtime, "Output"))[^1]];
        var read = pads[links.Single(l => l[^1] == Pin(draw, "Input"))[0]];
        Assert.That((string)write.Attribute("SlotId"), Is.Not.Null.And.EqualTo((string)read.Attribute("SlotId")));
    }

    [Test]
    public void EmptyDeclarationPassKeepsThePreviousStructuredLayout()
    {
        var canvas = XElement.Load(Path.Combine(Root, "vl", "Fuse.Compute.vl")).Element("Patch").Element("Canvas");
        var resource = Definition(canvas, "StructuredBufferResource").Element("Patch");
        var slot = (string)resource.Elements("Slot").Single(x => (string)x.Attribute("Name") == "Has Declarations").Attribute("Id");
        var items = resource.Descendants().Where(x => x.Attribute("Id") != null).ToDictionary(x => (string)x.Attribute("Id"));
        var links = resource.Elements("Link").Select(l => ((string)l.Attribute("Ids")).Split(',')).ToArray();
        XElement[] Actions(string operation) => resource.Elements("Patch")
            .Single(p => (string)p.Attribute("Name") == operation).Attribute("ParticipatingElements").Value
            .Split(',').Select(id => items[id]).ToArray();

        foreach (var (operation, expected) in new[] { ("Prepare", false), ("HandleAttribute", true) })
        {
            var assignment = Actions(operation).Where(a => a.Name == "Link")
                .Select(l => l.Attribute("Ids").Value.Split(',')).Single(l => (string)items[l[^1]].Attribute("SlotId") == slot);
            Assert.That(bool.Parse(items[assignment[0]].Attribute("Value").Value), Is.EqualTo(expected));
        }
        var guard = Actions("Finish").Single(n => Choice(n) == "If");
        var flag = links.Single(l => l[^1] == Pin(guard, "Condition"))[0];
        Assert.That((string)items[flag].Attribute("SlotId"), Is.EqualTo(slot));
        var finish = resource.Descendants("Node").Single(n => Choice(n) == "FinishAttributeMap");
        Assert.That(finish.Ancestors("Node"), Does.Contain(guard));
    }

    private static string Choice(XElement node) =>
        (string)node.Element(Property + "NodeReference")?.Elements("Choice").LastOrDefault()?.Attribute("Name");

    private static string Pin(XElement node, string name) =>
        (string)node.Elements("Pin").Single(p => (string)p.Attribute("Name") == name).Attribute("Id");

    [Test]
    public void StructuredStageTracksResolvedResourcesAndReadsTheirDispatchWidth()
    {
        var file = XElement.Load(Path.Combine(Root, "vl", "compute", "Fuse.Compute.Experimental.vl"));
        var stage = Definition(file.Element("Patch").Element("Canvas"), "StructuredStage").Element("Patch");
        var nodes = stage.Descendants("Node").ToArray();
        XElement Node(string name) => nodes.Single(n => Choice(n) == name);
        var links = stage.Elements("Link").Select(l => ((string)l.Attribute("Ids")).Split(',')).ToArray();
        string Driver(string id) => links.Single(l => l[^1] == id)[0];
        var kernel = Node("StructuredKernel");
        var input = Pin(stage.Elements("Patch").Single(p => (string)p.Attribute("Name") == "Update"), "Resource");
        Assert.That(Driver(Driver(Pin(kernel, "Resource Identity"))), Is.EqualTo(input));
        var split = Node("Split");
        Assert.That(Driver(Pin(split, "Input")), Is.EqualTo(Pin(Node("GetDispatchInfo"), "Dispatch Info")));
        var read = stage.Elements("Patch").Single(p => (string)p.Attribute("Name") == "GetThreadGroupSize");
        Assert.That(Driver(Pin(read, "Thread Group Size")), Is.EqualTo(Pin(split, "Thread Group Size")));
    }
}
