using System.IO;
using System.Linq;
using System.Xml.Linq;
using NUnit.Framework;

namespace PatchTests;

[TestFixture]
public class StripEmitterTests
{
    private XElement patch;

    [OneTimeSetUp]
    public void LoadWeightedLineStrips()
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory,
            "../../../../help/Compute System/Rendering/HowTo Render Line Strips with weights.vl");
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
        var factors = new[] { Source(product, "Input"), Source(product, "Input 2") };
        Assert.That(factors, Is.EquivalentTo(new[] { Source(emitter, "Strips"), Source(emitter, "Strip Length") }));
    }

    [TestCase("BufferToEntity")]
    [TestCase("BufferToRenderEntity")]
    public void RendererUsesMatchingResourceAndIndices(string rendererName)
    {
        var renderer = Node(rendererName);
        Assert.That(Source(renderer, "Resource"), Is.SameAs(Pin(Node("StructuredBufferResource"), "Output")));
        // The emitter itself provides GetIndices, as does its explicit Indices output.
        var emitter = Node("StripEmitter");
        Assert.That(Source(renderer, "Indices"),
            Is.SameAs(Pin(emitter, "Output")).Or.SameAs(Pin(emitter, "Indices")));
    }
}
