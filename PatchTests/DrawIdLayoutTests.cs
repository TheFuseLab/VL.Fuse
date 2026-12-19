using System.IO;
using System.Linq;
using System.Xml.Linq;
using Fuse.Compute;
using NUnit.Framework;

namespace PatchTests;

[TestFixture]
public class DrawIdLayoutTests
{
    [TestCase(17, 1, 8, 17, 8)]
    [TestCase(17, 0, 4, 17, 4)]
    [TestCase(17, 4, 0, 17, 0)]
    [TestCase(17, 4, -2, 17, 0)]
    [TestCase(-1, 1, 1, 0, 1)]
    [TestCase(-1, 257, 8, 2056, 8)]
    [TestCase(134217727, 1, 1, 134217727, 1)]
    [TestCase(134217728, 1, 1, 0, 1)]
    [TestCase(17, 16777215, 8, 134217720, 8)]
    [TestCase(17, 16777216, 8, 0, 8)]
    [TestCase(17, 65537, 65537, 0, 65537)]
    [TestCase(17, int.MaxValue, int.MaxValue, 0, int.MaxValue)]
    public void ResolveCountWithoutWrappingEitherElementsOrBytes(int size, int groups, int groupSize,
        int expectedCount, int expectedWidth)
    {
        DrawIdLayout.ResolveDrawIdLayout(size, groups, groupSize, out var count, out var width);
        Assert.That(count, Is.EqualTo(expectedCount));
        Assert.That(width, Is.EqualTo(expectedWidth));
    }

    [Test]
    public void IdBufferUsesOneLayoutForAllocationAndBothCoordinates()
    {
        var doc = XElement.Load(Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../vl/Fuse.Compute.vl"));
        var patch = doc.Descendants("Node").Single(n => (string)n.Attribute("Name") == "IDBuffer").Element("Patch");
        var nodes = patch.Element("Canvas").Elements("Node").ToArray();
        XElement Node(string name) => nodes.Single(n => (string)n.Element(XName.Get("NodeReference", "property"))?
            .Elements("Choice").LastOrDefault()?.Attribute("Name") == name);
        var ids = patch.Descendants().Attributes("Id").ToDictionary(id => id.Value, id => id.Parent);
        var inputs = patch.Elements("Link").Select(l => l.Attribute("Ids").Value.Split(','))
            .ToDictionary(ids => ids[^1], ids => ids[0]);
        XElement Pin(XElement node, string key) => node.Elements("Pin").Single(p => (string)p.Attribute("Name") == key);
        XElement Source(XElement node, string key)
        {
            var id = Pin(node, key).Attribute("Id").Value;
            while (inputs.TryGetValue(id, out var from))
            {
                if (ids[from].Name == "Pin") return ids[from];
                id = from;
            }
            return ids[id];
        }

        var layout = Node("ResolveDrawIdLayout");
        var update = patch.Elements("Patch").Single(p => (string)p.Attribute("Name") == "Update");
        foreach (var key in new[] { "Size", "Groups", "Group Size" })
            Assert.That(Source(layout, key), Is.SameAs(Pin(update, key)));
        var resource = Node("StructuredBufferResource");
        Assert.That(Source(resource, "Element Count"), Is.SameAs(Pin(layout, "Element Count")));
        Assert.That(Source(Node("/"), "Input 2"), Is.SameAs(Pin(layout, "Width")));
        Assert.That(Source(Node("Mod"), "Mod"), Is.SameAs(Pin(layout, "Width")));
        var pass = Node("ComputeStage (StructuredBuffer)");
        Assert.That(Source(pass, "Resource"), Is.SameAs(Pin(resource, "Output")));
        Assert.That(Source(pass, "ShaderNode").Parent, Is.SameAs(Node("Set")));
        Assert.That(Source(Node("Set"), "The Target").Parent, Is.SameAs(Node("DrawID")));
        Assert.That(Source(Node("GetComputeStage"), "Input"), Is.SameAs(Pin(pass, "Output")));
        var getStage = patch.Elements("Patch").Single(p => (string)p.Attribute("Name") == "GetComputeStage");
        var getResource = patch.Elements("Patch").Single(p => (string)p.Attribute("Name") == "GetComputeResource");
        Assert.That(Source(getStage, "Output").Parent, Is.SameAs(Node("GetComputeStage")));
        Assert.That(Source(getResource, "Output").Parent, Is.SameAs(resource));
    }
}
