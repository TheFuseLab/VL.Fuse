using System.IO;
using System.Linq;
using System.Xml.Linq;
using NUnit.Framework;

namespace PatchTests;

[TestFixture]
public class BufferHelpTests
{
    private static readonly string Root = Path.GetFullPath(
        Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../.."));
    private static readonly XNamespace Property = "property";

    private static string Call(XElement node) => (string)node.Element(Property + "NodeReference")?
        .Elements("Choice").LastOrDefault()?.Attribute("Name");

    [TestCase("Buffer/HowTo Use GetSlice", "Colors", "10", "10000")]
    [TestCase("General/HowTo Draw Static Buffers", "Sprite size", "0.02", "2000")]
    [TestCase("General/Reference AttributeToBuffer", "Radius", "4.92", "200000")]
    [TestCase("General/HowTo Create a Mesh", "Resolution", "360", "720")]
    [TestCase("General/HowTo Move to target", "Period", "10", "200000")]
    [TestCase("General/Example Dynamically Blend Shapes", "Period", "10", "1000000")]
    [TestCase("Math/HowTo  Use Spline", "Scatter radius", "0.17", "10000")]
    [TestCase("SDF/HowTo Find Closest Position On SDF", "Field", "2", "128")]
    [TestCase("SDF/HowTo Project Position On SDF", "Blue Center", "0, 1.09, 0", "24")]
    public void StructuredBufferExamplesKeepTheirGraphAndExperiment(
        string path, string control, string initial, string count)
    {
        var doc = XElement.Load(Path.Combine(Root, "help/Compute System", path + ".vl"));
        var dependency = doc.Elements("NugetDependency").Single(d => (string)d.Attribute("Location") == "VL.Fuse");
        Assert.That(dependency.Attribute("Version"), Is.Null);
        Assert.That(doc.Elements("DocumentDependency"), Is.Empty);
        var ids = doc.DescendantsAndSelf().Attributes("Id").ToDictionary(a => a.Value, a => a.Parent);
        var wires = doc.Descendants("Link").Select(w => w.Attribute("Ids").Value.Split(',')).ToArray();
        Assert.That(wires.SelectMany(w => w).Except(ids.Keys), Is.Empty);
        var nodes = doc.Descendants("Node").ToArray();
        XElement Node(string name) => nodes.Single(n => Call(n) == name);
        XElement Source(XElement node, string pin)
        {
            var id = node.Elements("Pin").Single(p => (string)p.Attribute("Name") == pin).Attribute("Id").Value;
            var from = ids[wires.Single(w => w[^1] == id)[0]];
            return from.Name == "Pin" ? from.Parent : from;
        }
        var stage = Node("ComputeStage (StructuredBuffer)");
        var system = Node("ComputeSystem");
        var resource = Node("StructuredBufferResource");
        var pads = doc.Descendants("Pad").ToArray();
        var knob = pads.Single(p => (string)p.Attribute("Comment") == control);
        Assert.That((string)knob.Attribute("Value"), Is.EqualTo(initial));
        Assert.That((string)Source(resource, "Element Count").Attribute("Value"), Is.EqualTo(count));
        Assert.That(nodes.Any(n => Call(n) == "ComputeStage"), Is.False);
        Assert.That(Call(Source(stage, "ShaderNode")), Is.AnyOf("Set", "Group (GpuVoid)"));
        Assert.That(Source(Node("HelpWindow (3D View)"), "Camera"), Is.SameAs(Node("OrbitCamera")));
        var visual = nodes.SingleOrDefault(n => (string)n.Attribute("Name") == "Visual");
        var renderer = Node(control is "Field" or "Blue Center" ? "BufferToRenderEntityGroup"
            : visual == null ? "BufferToRenderEntity" : "BufferToEntity");
        var shared = Source(renderer, "Resource");
        if (visual == null)
            Assert.That(shared, Is.SameAs(resource));
        else
        {
            Assert.That(stage.Ancestors("Node"), Does.Contain(visual));
            var slot = shared.Attribute("SlotId").Value;
            shared = pads.Single(p => (string)p.Attribute("SlotId") == slot && p != shared);
            Assert.That(wires.Any(w => ids[w[0]].Parent == resource && ids[w[^1]] == shared), Is.True);
        }
        var entry = Source(system, "Compute Stage");
        if (control == "Radius")
        {
            Assert.That(entry, Is.SameAs(Node("Group (ComputeStage)")));
            Assert.That(Source(entry, "Resource"), Is.SameAs(resource));
            Assert.That(Source(entry, "Compute Stage"), Is.SameAs(stage));
            var copy = Node("AttributeToBuffer (Stage)");
            Assert.That(Source(entry, "Compute Stage 2"), Is.SameAs(copy));
            Assert.That(Source(Node("ReadBackVec3"), "Buffer"), Is.SameAs(copy));
            Assert.That(Source(Node("DiskRandom (Compute)"), control), Is.SameAs(knob));
            return;
        }
        Assert.That(entry, Is.SameAs(stage));
        Assert.That(Source(stage, "Resource"), Is.SameAs(shared));
        switch (control)
        {
            case "Field":
            case "Blue Center":
                var closest = control == "Field";
                var solver = Node(closest ? "ClosestPointOnSDF (3D)" : "ProjectPointOnSDF");
                var field = Source(solver, "~SDF");
                Assert.That(Source(Node("RayMarch (Basic)"), "~SDF"), Is.SameAs(field));
                var writes = Source(stage, "ShaderNode");
                XElement Write(string input, string attribute)
                {
                    var set = Source(writes, input);
                    Assert.That(Call(set), Is.EqualTo("Set"));
                    Assert.That(Call(Source(set, "The Target")), Is.EqualTo(attribute));
                    return Source(set, "The Source");
                }
                var sample = Write("Input", "Position (Particle)");
                Assert.That(sample, Is.SameAs(Node("SphereRandom (Compute)")));
                Assert.That(Write("Input 2", closest ? "Target (Particle)" : "FromRed"), Is.SameAs(solver));
                var segment = Source(renderer, "Input 3");
                Assert.That(Call(segment), Is.EqualTo("LineFromTo (Effect)"));
                Assert.That(Call(Source(segment, "Position")), Is.EqualTo("Position (Particle)"));
                Assert.That(Call(Source(segment, "Target")), Is.EqualTo(closest ? "Target (Particle)" : "FromRed"));
                if (closest)
                {
                    Assert.That(Source(field, "Index"), Is.SameAs(knob));
                    Assert.That(Source(solver, "Position"), Is.SameAs(sample));
                    Assert.That(Source(Source(renderer, "Input"), "Color"),
                        Is.Not.SameAs(Source(Source(renderer, "Input 2"), "Color")));
                    break;
                }
                Assert.That(Call(Source(solver, "Ray Origin")), Is.EqualTo("Position (Particle)"));
                XElement Direction(XElement vector)
                {
                    Assert.That(Call(vector), Is.EqualTo("Normalize"));
                    var delta = Source(vector, "Input");
                    Assert.That(Call(delta), Is.EqualTo("-"));
                    return delta;
                }
                var ray = Direction(Source(solver, "Ray Direction"));
                Assert.That((string)Source(ray, "Input").Attribute("Comment"), Is.EqualTo("Red Center"));
                Assert.That(Source(ray, "Input 2"), Is.SameAs(sample));
                var endpoint = Write("Input 3", "ToBlue");
                Assert.That(Call(endpoint), Is.EqualTo("+"));
                var hit = Source(endpoint, "Input");
                Assert.That(Call(hit), Is.EqualTo("FromRed"));
                var step = Source(endpoint, "Input 2");
                Assert.That(Call(step), Is.EqualTo("* (Scalar)"));
                var away = Direction(Source(step, "Input"));
                Assert.That(Source(away, "Input"), Is.SameAs(hit));
                Assert.That(Source(away, "Input 2"), Is.SameAs(knob));
                var length = Source(step, "Scalar");
                Assert.That(Call(length), Is.EqualTo("Distance"));
                Assert.That(Source(length, "Input1"), Is.SameAs(sample));
                Assert.That(Source(length, "Input2"), Is.SameAs(solver));
                Assert.That(Call(Source(Source(renderer, "Input 7"), "Target")), Is.EqualTo("ToBlue"));
                break;
            case "Scatter radius":
                var spline = Node("Spline");
                var points = new[] { "Start", "Anchor 1", "Anchor 2", "End" }
                    .Select(pin => Source(spline, pin)).ToArray();
                Assert.That(points.Distinct().Count(), Is.EqualTo(4));
                foreach (var point in points)
                {
                    Assert.That(Call(point), Is.EqualTo("GetItem (Buffer)"));
                    Assert.That(Source(point, "Buffer"), Is.SameAs(Node("BufferIn")));
                }
                Assert.That(Source(spline, "t"), Is.SameAs(Source(Node("HSVtoRGBSmooth (Channels)"), "hue")));
                Assert.That(Source(Node("SphereRandom (Compute)"), "Radius"), Is.SameAs(knob));
                break;
            case "Colors":
                Assert.That(Source(Node("ReadBackVec4"), "Element Count"), Is.SameAs(knob));
                Assert.That(Source(Node("ResamplePoint"), "Count"), Is.SameAs(knob));
                Assert.That(Source(Node("ReadBackVec3"), "Element Count"), Is.Not.SameAs(knob));
                Assert.That(nodes.Count(n => Call(n) == "GetSlice (Buffer)"), Is.EqualTo(2));
                break;
            case "Sprite size":
                var sprite = Source(renderer, "Draw Shader");
                Assert.That(Call(sprite), Is.EqualTo("Sprite (Effect)"));
                Assert.That(Source(sprite, "Size"), Is.SameAs(knob));
                break;
            case "Resolution":
                var vertexCount = Source(resource, "Element Count");
                var multiply = ids[wires.Single(w => ids[w[^1]] == vertexCount)[0]].Parent;
                Assert.That(Call(multiply), Is.EqualTo("*"));
                Assert.That((string)Source(multiply, "Input 2").Attribute("Value"), Is.EqualTo("2"));
                var resolution = Source(multiply, "Input").Attribute("SlotId").Value;
                Assert.That(wires.Any(w => ids[w[0]] == knob && (string)ids[w[^1]].Attribute("SlotId") == resolution), Is.True);
                Assert.That((string)Source(renderer, "Topology").Attribute("Value"), Is.EqualTo("TriangleStrip"));
                Assert.That((string)Source(Node("StructuredBufferAttribute"), "Name").Attribute("Value"), Is.EqualTo("NORMAL"));
                Assert.That(Call(Source(renderer, "Rasterizer State")), Is.EqualTo("CullNone"));
                break;
            case "Period":
                Assert.That(nodes.Count(n => Call(n) == "LFO" && n.Elements("Pin").Any(p =>
                    (string)p.Attribute("Name") == "Period" &&
                    wires.Any(w => ids[w[0]] == knob && ids[w[^1]] == p))), Is.EqualTo(1));
                break;
        }
    }
}
