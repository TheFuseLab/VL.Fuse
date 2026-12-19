using System.IO;
using System.Linq;
using System.Xml.Linq;
using NUnit.Framework;

namespace PatchTests;

[TestFixture]
public class SelectionHelpTests
{
    private static readonly string Root = Path.GetFullPath(
        Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../.."));
    private static readonly XNamespace Property = "property";
    private const string Stage = "ComputeStage (StructuredBuffer)";

    private static string Call(XElement node) => (string)node.Element(Property + "NodeReference")?
        .Elements("Choice").LastOrDefault()?.Attribute("Name");

    private static string Pin(XElement node, string name) =>
        node.Elements("Pin").Single(p => (string)p.Attribute("Name") == name).Attribute("Id").Value;

    private static string[][] Wires(XElement patch) =>
        patch.Elements("Link").Select(w => w.Attribute("Ids").Value.Split(',')).ToArray();

    [TestCase("Fuse.Compute.vl", "IndicesDispatchInfo", "UpdateDispatchArgsBuffer")]
    [TestCase("Fuse.Core.vl", "UpdateDispatchArgsBuffer (Internal)", "CalcDispatchArgs1D")]
    public void DispatchArgumentsResolveToThePackagedHelpers(string file, string owner, string helper)
    {
        var definition = XElement.Load(Path.Combine(Root, "vl", file)).Descendants("Node")
            .Single(n => (string)n.Attribute("Name") == owner);
        var reference = definition.Descendants("Node").Single(n => Call(n) == helper)
            .Element(Property + "NodeReference");
        Assert.That((string)reference.Attribute("LastCategoryFullName"), Is.EqualTo("Fuse.Compute"));
        Assert.That((string)reference.Attribute("LastDependency"), Is.EqualTo("Fuse.Core.vl"));
    }

    [Test]
    public void StructuredStageForwardsTheAdapterContract()
    {
        XElement Definition(string file, string name) => XElement.Load(Path.Combine(Root, "vl", file))
            .Descendants("Node").Single(n => (string)n.Attribute("Name") == name).Element("Patch");
        XElement Update(XElement patch) => patch.Elements("Patch").Single(n => (string)n.Attribute("Name") == "Update");
        var adapter = Definition("compute/Fuse.Compute.Compatibility.vl", "ComputeStage");
        var wrapper = Definition("Fuse.Compute.vl", Stage);
        var call = wrapper.Element("Canvas").Elements("Node").Single();
        Assert.That(Call(call), Is.EqualTo("ComputeStage"));
        Assert.That((string)call.Element(Property + "NodeReference").Attribute("LastCategoryFullName"),
            Is.EqualTo("Fuse.Compute.Compatibility"));
        var wires = Wires(wrapper);
        var pins = Update(wrapper).Elements("Pin").ToArray();
        var expected = Update(adapter).Elements("Pin").ToArray();
        Assert.That(pins.Length, Is.EqualTo(expected.Length));
        for (var i = 0; i < pins.Length; i++)
        {
            var name = pins[i].Attribute("Name").Value;
            var outer = pins[i].Attribute("Id").Value;
            var inner = Pin(call, name);
            var (start, end) = (string)pins[i].Attribute("Kind") == "InputPin" ? (outer, inner) : (inner, outer);
            Assert.That(wires.Any(a => a[0] == start && wires.Any(b => b[0] == a[^1] && b[^1] == end)), Is.True, name);
            foreach (var pin in new[] { pins[i], expected[i] })
                pin.Attributes().Where(a => a.Name == "Id" || a.Name == "Bounds").Remove();
            Assert.That(XNode.DeepEquals(pins[i], expected[i]), Is.True, name);
        }
    }

    [TestCase("Draw Selection Indirect", "IndicesSelectStage", "write,IndicesSelectStage")]
    [TestCase("Select Elements with AppendBuffer", "AppendBuffer (FrameReset)", "write,append")]
    [TestCase("Indirect Selection", "IndexBuffer (FrameReset)", "write,append,dispatch")]
    [TestCase("Select Indices", "Select (Indices)", "write,ToComputeStage (IRenderer),dispatch,reset")]
    public void SelectionKeepsItsExecutionOrderAndControls(string title, string focus, string order)
    {
        var doc = XElement.Load(Path.Combine(Root, "help/Compute System/Selection", $"HowTo {title}.vl"));
        Assert.That(doc.Elements("DocumentDependency"), Is.Empty);
        var package = doc.Elements("NugetDependency").Single(d => (string)d.Attribute("Location") == "VL.Fuse");
        Assert.That(package.Attribute("Version"), Is.Null);
        var patch = doc.Descendants("Node").Single(n => (string)n.Attribute("Name") == "Application").Element("Patch");
        var canvas = patch.Element("Canvas");
        var nodes = canvas.Elements("Node").ToArray();
        XElement Node(string name) => nodes.Single(n => Call(n) == name);
        var wires = Wires(patch);
        var ids = doc.Descendants().Attributes("Id").Select(a => a.Value).ToHashSet();
        Assert.That(wires.SelectMany(w => w).Except(ids), Is.Empty);
        string Source(XElement node, string pin) => wires.Single(w => w[^1] == Pin(node, pin))[0];
        Assert.That((string)Node(focus).Element(Property + "HelpFocus"), Is.EqualTo("High"));
        Assert.That(nodes.Any(n => Call(n) == "ComputeStage"), Is.False);
        var group = Node("Group (ComputeStage)");
        Assert.That(Source(group, "Resource"), Is.EqualTo(Pin(Node("StructuredBufferResource"), "Output")));
        Assert.That(Source(Node("ComputeSystem"), "Compute Stage"), Is.EqualTo(Pin(group, "Output")));
        Assert.That(Source(Node("HelpWindow (3D View)"), "Camera"), Is.EqualTo(Pin(Node("OrbitCamera"), "Output")));
        var sequence = order.Split(',');
        Assert.That(group.Elements("Pin").Count(p => p.Attribute("Name").Value.StartsWith("Compute Stage")),
            Is.EqualTo(sequence.Length));
        var stages = nodes.Where(n => Call(n) == Stage).ToArray();
        Assert.That(stages.Length, Is.EqualTo(sequence.Count(s => s is "write" or "append" or "dispatch" or "reset")));
        if (sequence.Contains("dispatch"))
        {
            var indices = Source(Node("IndicesDispatcher"), "Indices");
            Assert.That(nodes.Where(n => Call(n) == "BufferToRenderEntity")
                .Count(n => wires.Any(w => w[0] == indices && w[^1] == Pin(n, "Indices"))), Is.EqualTo(1));
        }
        for (var i = 0; i < sequence.Length; i++)
        {
            var output = Source(group, i == 0 ? "Compute Stage" : $"Compute Stage {i + 1}");
            var stage = stages.SingleOrDefault(n => Pin(n, "Output") == output);
            if (sequence[i] is "IndicesSelectStage" or "ToComputeStage (IRenderer)")
            {
                Assert.That(output, Is.EqualTo(Pin(Node(sequence[i]), "Output")));
                continue;
            }
            Assert.That(stage, Is.Not.Null, sequence[i]);
            Assert.That((string)stage.Element(Property + "NodeReference").Attribute("LastCategoryFullName"),
                Is.EqualTo("Fuse.Compute"));
            var graph = Source(stage, "ShaderNode");
            var source = canvas.Descendants().Single(n => (string)n.Attribute("Id") == graph);
            var producer = source.Ancestors("Node").First();
            if (sequence[i] == "append")
                Assert.That(Call(producer), Is.EqualTo("If (Fuse)"));
            else
                Assert.That(Call(producer), Is.AnyOf("Set", "Group (GpuVoid)"));
            if (sequence[i] == "dispatch")
                Assert.That(Source(stage, "Index Provider"), Is.EqualTo(Pin(Node("IndicesDispatcher"), "Output")));
            if (sequence[i] == "reset")
                Assert.That(Source(stage, "Enabled"), Is.EqualTo((string)canvas.Elements("Pad")
                    .Single(p => (string)p.Attribute("Comment") == "Reset age").Attribute("Id")));
        }
    }
}
