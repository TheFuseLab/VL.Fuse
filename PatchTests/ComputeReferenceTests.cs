using System.IO;
using System.Linq;
using System.Xml.Linq;
using NUnit.Framework;

namespace PatchTests;

[TestFixture]
public class ComputeReferenceTests
{
    private static string Call(XElement node) => (string)node.Element(XName.Get("NodeReference", "property"))?
        .Elements("Choice").LastOrDefault()?.Attribute("Name");

    [TestCase("Math/Reference RandomBoxSurface")]
    [TestCase("Util/Reference Copy Resource")]
    [TestCase("Util/Reference IDW")]
    public void ReferencePreservesDataFlow(string example)
    {
        var doc = XElement.Load(Path.Combine(TestContext.CurrentContext.TestDirectory,
            "../../../..", "help/Compute System", example + ".vl"));
        var dependency = doc.Elements("NugetDependency").Single(d => (string)d.Attribute("Location") == "VL.Fuse");
        Assert.That(dependency.Attribute("Version"), Is.Null);
        var ids = doc.DescendantsAndSelf().Attributes("Id").ToDictionary(a => a.Value, a => a.Parent);
        var links = doc.Descendants("Link").Select(l => l.Attribute("Ids").Value.Split(',')).ToArray();
        Assert.That(links.SelectMany(l => l).Except(ids.Keys), Is.Empty);
        var nodes = doc.Descendants("Node").ToArray();
        XElement Node(string name) => nodes.Single(x => Call(x) == name);
        XElement Pad(string name) => doc.Descendants("Pad").Single(x => (string)x.Attribute("Comment") == name);
        XElement Sender(XElement input)
        {
            var sender = ids[links.Single(l => ids[l[^1]] == input)[0]];
            return sender.Name == "ControlPoint" ? Sender(sender) : sender;
        }
        XElement Output(XElement node, string pin) =>
            Sender(node.Elements("Pin").Single(x => (string)x.Attribute("Name") == pin));
        XElement Source(XElement node, string pin)
        {
            var sender = Output(node, pin);
            return sender.Name == "Pin" ? sender.Parent : sender;
        }

        const string stage = "ComputeStage (StructuredBuffer)";
        var system = Node("ComputeSystem");
        var first = Source(system, "Compute Stage");
        Assert.That(nodes.Any(n => Call(n) == "ComputeStage"), Is.False);
        Assert.That(Call(first), Is.EqualTo(stage));
        var resource = Source(first, "Resource");
        var writes = Source(first, "ShaderNode");
        Assert.That(Call(writes), Is.EqualTo("Group (GpuVoid)"));

        if (example.EndsWith("RandomBoxSurface"))
        {
            var position = Source(writes, "Input");
            var normal = Source(writes, "Input 2");
            var box = Node("RandomBoxSurface");
            var sum = Source(position, "The Source");
            Assert.That(Call(sum), Is.EqualTo("+"));
            Assert.That(Source(sum, "Input"), Is.SameAs(box));
            Assert.That(Source(Source(sum, "Input 2"), "Radius"), Is.SameAs(Pad("Radius")));
            Assert.That(Source(normal, "The Source"), Is.SameAs(box));
            Assert.That((string)Output(normal, "The Source").Attribute("Name"), Is.EqualTo("Normal"));
            Assert.That(Call(Source(normal, "The Target")), Is.EqualTo("Target (Particle)"));
            var draw = Node("BufferToRenderEntityGroup");
            Assert.That(Source(draw, "Resource"), Is.SameAs(resource));
            var line = Source(draw, "Input 2");
            var end = Source(line, "Target");
            Assert.That(Call(end), Is.EqualTo("+"));
            Assert.That(Source(end, "Input"), Is.SameAs(Source(line, "Position")));
            Assert.That(Call(Source(end, "Input 2")), Is.EqualTo("Target (Particle)"));
            return;
        }

        var second = Source(system, "Compute Stage 2");
        if (example.EndsWith("Copy Resource"))
        {
            var copy = Node("CopyResource (Buffer)");
            var target = Source(copy, "Target Resource");
            var count = Source(resource, "Element Count");
            Assert.That(Call(second), Is.EqualTo("Group (ComputeStage,Spectral)"));
            Assert.That(Source(second, "Compute Stages"), Is.SameAs(copy));
            Assert.That(Source(copy, "Source Resource"), Is.SameAs(resource));
            Assert.That(target, Is.Not.SameAs(resource));
            Assert.That(Source(Node("BufferToRenderEntity"), "Resource"), Is.SameAs(target));
            var capacity = Sender(Source(target, "Element Count")).Parent;
            Assert.That(Call(capacity), Is.EqualTo("*"));
            Assert.That(Source(capacity, "Input"), Is.SameAs(count));
            Assert.That(Source(capacity, "Input 2"), Is.SameAs(Source(Node("RandomSpread (2d)"), "Count")));
            var offset = Source(copy, "Offset");
            Assert.That(Call(offset), Is.EqualTo("*"));
            Assert.That((string)Output(offset, "Input").Attribute("Name"), Is.EqualTo("Index"));
            Assert.That(Source(offset, "Input 2"), Is.SameAs(count));
            return;
        }

        Assert.That(Call(second), Is.EqualTo("Group (ComputeStage)"));
        var samples = Source(second, "Resource");
        var sampler = Source(second, "Compute Stage");
        var buffer = Source(second, "Compute Stage 2");
        var texture = Source(system, "Compute Stage 3");
        Assert.That(Call(sampler), Is.EqualTo(stage));
        Assert.That(Call(Source(sampler, "ShaderNode")), Is.EqualTo("Set"));
        Assert.That(buffer, Is.SameAs(Node("IDW (Buffer)")));
        Assert.That(texture, Is.SameAs(Node("IDW (Texture)")));
        Assert.That(Source(buffer, "SamplePoints"), Is.SameAs(samples));
        Assert.That(Call(Sender(resource).Parent), Is.EqualTo("StructuredBufferResource"));
        foreach (var consumer in new[] { buffer, texture })
            Assert.That((string)Source(consumer, "Reference Points").Attribute("SlotId"),
                Is.EqualTo(resource.Attribute("SlotId").Value));

        var grid = Source(texture, "GridSpace");
        var resolution = (string)Source(grid, "Grid Resolution Create").Attribute("Value");
        Assert.That(int.Parse(resolution.Split(',')[2]), Is.GreaterThan(1),
            "SampleTexture3DBox needs a volume, even for a flat field.");
        var render = nodes.Single(x => Call(x) == "BufferToRenderEntity" && Source(x, "Resource") == samples);
        var ready = Source(Source(render, "Enabled"), "Input");
        Assert.That(Call(ready), Is.EqualTo("AND"));
        Assert.That(Call(Source(ready, "Input")), Is.EqualTo("="));
        Assert.That(Call(Source(ready, "Input 2")), Is.EqualTo(">"));
        Assert.That(Source(Source(ready, "Input"), "Input 2"), Is.SameAs(samples));
        Assert.That(Source(Source(ready, "Input 2"), "Input"), Is.SameAs(samples));
        var volume = Source(Node("Raymarch (Volume)"), "Enabled");
        var outline = Source(Node("GridSpaceHelper (3D)"), "Enable");
        var toggle = ids[links.Single(l => ids[l[0]] == Pad("Show volume"))[^1]];
        Assert.That((string)toggle.Attribute("SlotId"), Is.EqualTo(volume.Attribute("SlotId").Value));
        Assert.That((string)outline.Attribute("SlotId"), Is.EqualTo(volume.Attribute("SlotId").Value));
    }
}
