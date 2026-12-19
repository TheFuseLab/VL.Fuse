using System.IO;
using System.Linq;
using System.Xml.Linq;
using NUnit.Framework;

namespace PatchTests;

[TestFixture("HowTo Displace Lines", 500000)]
[TestFixture("HowTo Render Line Strips with weights", 500000)]
[TestFixture("HowTo Use Line Strips", 800000)]
public class StripEmitterTests(string example, int capacity)
{
    private XElement patch;

    [OneTimeSetUp]
    public void LoadLineStrips()
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory,
            "../../../../help/Compute System/Rendering", example + ".vl");
        patch = XDocument.Load(path).Descendants("Node")
            .Single(n => (string)n.Attribute("Name") == "Application").Element("Patch");
    }

    private static string NodeName(XElement node) => (string)node
        .Element(XName.Get("NodeReference", "property"))?.Elements("Choice").Last().Attribute("Name");

    private XElement Node(string name) =>
        patch.Element("Canvas").Elements("Node").Single(n => NodeName(n) == name);

    private static XElement Pin(XElement node, string name) =>
        node.Elements("Pin").Single(p => (string)p.Attribute("Name") == name);

    private XElement Source(XElement node, string input)
    {
        var target = (string)Pin(node, input).Attribute("Id");
        // Intermediate IDs are wire control points.
        var link = patch.Elements("Link").Select(l => ((string)l.Attribute("Ids")).Split(','))
            .Single(ids => ids[^1] == target);
        return patch.Descendants().Single(e => (string)e.Attribute("Id") == link[0]);
    }

    [Test]
    public void CapacityTracksBothEmitterInputs()
    {
        var emitter = Node("StripEmitter");
        var count = Source(Node("StructuredBufferResource"), "Element Count");
        // A constant of 500000 would fit the defaults but break on the next edit.
        Assert.That(count.Name.LocalName, Is.EqualTo("Pin"));
        var product = count.Parent;
        Assert.That(NodeName(product), Is.EqualTo("*"));
        Assert.That(count, Is.SameAs(Pin(product, "Output")));
        // In Displace Lines the emitter and product read separate pads of the same two slots.
        XElement Control(XElement pad)
        {
            if (pad.Attribute("SlotId") is not { } slot) return pad;
            var readers = patch.Element("Canvas").Elements("Pad")
                .Where(e => (string)e.Attribute("SlotId") == slot.Value).Select(e => (string)e.Attribute("Id"));
            var wire = patch.Elements("Link").Select(l => ((string)l.Attribute("Ids")).Split(','))
                .Single(ids => readers.Contains(ids[^1]));
            return patch.Element("Canvas").Elements("Pad").Single(e => (string)e.Attribute("Id") == wire[0]);
        }

        var factors = new[] { Source(product, "Input"), Source(product, "Input 2") };
        var dimensions = new[] { Source(emitter, "Strips"), Source(emitter, "Strip Length") };
        Assert.That(factors.Select(Control), Is.EquivalentTo(dimensions.Select(Control)));
        Assert.That(factors.Select(Control).Aggregate(1, (n, pad) => checked(n * (int)pad.Attribute("Value"))),
            Is.EqualTo(capacity));
    }

    [Test]
    public void EmissionRunsBeforeAttributeWrites()
    {
        var group = Node("Group (ComputeStage)");
        var stage = Node("ComputeStage (StructuredBuffer)");
        Assert.That(Source(Node("ComputeSystem"), "Compute Stage").Parent, Is.SameAs(group));
        Assert.That(Source(group, "Resource").Parent, Is.SameAs(Node("StructuredBufferResource")));
        Assert.That(Source(group, "Compute Stage").Parent, Is.SameAs(Node("StripEmitter")));
        Assert.That(Source(group, "Compute Stage 2").Parent, Is.SameAs(stage));
        var writes = Source(stage, "ShaderNode").Parent;
        Assert.That(NodeName(writes), Is.EqualTo("Group (GpuVoid)"));
        if (example == "HowTo Displace Lines")
        {
            Assert.That(NodeName(Source(writes, "Input 3").Parent), Is.EqualTo("Set"));
            return;
        }

        var integration = Node("Integrate");
        Assert.That(Source(writes, "Input").Parent, Is.SameAs(integration));
        Assert.That((string)Source(integration, "Integration Mode").Attribute("Value"), Is.EqualTo("EulerAccel"));
        Assert.That(NodeName(Source(writes, "Input 2").Parent),
            Is.EqualTo(example == "HowTo Use Line Strips" ? "Set" : "Group (GpuVoid)"));
    }

    [Test]
    public void RenderersUseMatchingResourceAndIndices()
    {
        var emitter = Node("StripEmitter");
        var renderers = patch.Element("Canvas").Elements("Node")
            .Where(n => NodeName(n) is "BufferToEntity" or "BufferToRenderEntity").ToArray();
        Assert.That(renderers.Length, Is.EqualTo(example.Contains("weights") ? 2 : 1));
        foreach (var renderer in renderers)
        {
            Assert.That(Source(renderer, "Resource"), Is.SameAs(Pin(Node("StructuredBufferResource"), "Output")));
            Assert.That(Source(renderer, "Indices"),
                Is.SameAs(Pin(emitter, "Output")).Or.SameAs(Pin(emitter, "Indices")));
            Assert.That((string)Source(renderer, "Topology").Attribute("Value"), Is.EqualTo("LineList"));
        }
        if (renderers.Length == 2)
        {
            var toggle = Source(Node("Group"), "Child").Parent;
            Assert.That(Source(toggle, "Input").Parent, Is.SameAs(Node("BufferToEntity")));
            Assert.That(Source(toggle, "Input 2").Parent, Is.SameAs(Node("BufferToRenderEntity")));
        }
    }
}
