using System.IO;
using System.Linq;
using System.Xml.Linq;
using NUnit.Framework;

namespace PatchTests;

[TestFixture]
public class ComputeMapAndFlowTests
{
    private static XElement Load(string example) => XElement.Load(Path.Combine(
        TestContext.CurrentContext.TestDirectory, "../../../..", "help/Compute System", example + ".vl"));

    private static string Call(XElement node) => (string)node.Element(XName.Get("NodeReference", "property"))?
        .Elements("Choice").LastOrDefault()?.Attribute("Name");

    [Test]
    public void OverviewShowsAllThreeStageChoicesWithoutSchedulingAnExample()
    {
        var doc = Load("Reference Overview Compute System");
        var calls = doc.Descendants("Node").Select(Call).ToArray();
        foreach (var name in new[] { "ComputeStage", "ComputeStage (Texture)", "ComputeStage (StructuredBuffer)",
                     "Group (ComputeStage)", "ComputeSystem", "StructuredBufferResource", "TextureResource" })
            Assert.That(calls.Count(n => n == name), Is.EqualTo(1), name);
        Assert.That(doc.Descendants("Link"), Is.Empty);
    }

    [Test]
    public void OpticalFlowUsesOneVectorPerGridCell()
    {
        var doc = Load("Examples/Example Flow Lines For Optical Flow");
        var app = doc.Descendants("Node").Single(n => (string)n.Attribute("Name") == "Application").Element("Patch");
        var canvas = app.Element("Canvas");
        XElement Node(string name) => canvas.Elements("Node").Single(n => Call(n) == name);
        var ids = app.Descendants().Attributes("Id").ToDictionary(a => a.Value, a => a.Parent);
        var links = app.Elements("Link").Select(l => l.Attribute("Ids").Value.Split(',')).ToArray();
        XElement Source(XElement target, string pin)
        {
            var id = target.Elements("Pin").Single(p => (string)p.Attribute("Name") == pin).Attribute("Id").Value;
            return ids[links.Single(l => l[^1] == id)[0]];
        }
        var grid = Node("GridSpace (3D)");
        var gridSlot = ids[links.Single(l => ids[l[0]].Parent == grid)[^1]].Attribute("SlotId").Value;
        var resolution = Node("GridResolution (3D)");
        foreach (var pad in new[] { Source(resolution, "Input"), Source(Node("IDToPosition (3D)"), "Input"),
                     Source(Node("SampleTexture2DBox (GridSpace)"), "Grid Space") })
            Assert.That((string)pad.Attribute("SlotId"), Is.EqualTo(gridSlot));

        var resource = Node("StructuredBufferResource");
        var count = Source(resource, "Element Count");
        Assert.That(count.Attribute("Value"), Is.Null);
        var cells = ids[links.Single(l => ids[l[^1]] == count)[0]];
        Assert.That(cells.Parent, Is.SameAs(resolution));
        Assert.That((string)cells.Attribute("Name"), Is.EqualTo("Count Cells"));
        var stage = Source(Node("ComputeSystem"), "Compute Stage").Parent;
        Assert.That(Call(stage), Is.EqualTo("ComputeStage (StructuredBuffer)"));
        Assert.That(Source(stage, "Resource").Parent, Is.SameAs(resource));
        Assert.That(Source(Node("BufferToRenderEntityGroup"), "Resource").Parent, Is.SameAs(resource));
        Assert.That((string)Node("ColorAndOpticalFlow").Element(XName.Get("NodeReference", "property"))
            .Attribute("LastDependency"), Is.EqualTo("Example Flow Lines For Optical Flow.vl"));
    }
}
