using System.IO;
using System.Linq;
using System.Xml.Linq;
using NUnit.Framework;

namespace PatchTests;

[TestFixture]
public class RenderingHelpTests
{
    private static readonly XNamespace Property = "property";

    private static string Call(XElement node) => (string)node.Element(Property + "NodeReference")?
        .Elements("Choice").LastOrDefault()?.Attribute("Name");

    [Test]
    public void DrawShaderModesKeepSpriteScaleLocalAndFeedLineColorDirectly()
    {
        var doc = XElement.Load(Path.Combine(TestContext.CurrentContext.TestDirectory,
            "../../../../help/Particles/Rendering/HowTo Render Particles With DrawShader.vl"));
        var ids = doc.DescendantsAndSelf().Attributes("Id").ToDictionary(a => a.Value, a => a.Parent);
        var links = doc.Descendants("Link").Select(w => w.Attribute("Ids").Value.Split(',')).ToArray();
        Assert.That(links.SelectMany(w => w).Except(ids.Keys), Is.Empty);
        XElement Node(string name) => doc.Descendants("Node").Single(n => Call(n) == name);
        XElement Source(XElement node, string pin)
        {
            var id = node.Elements("Pin").Single(p => (string)p.Attribute("Name") == pin).Attribute("Id").Value;
            var from = ids[links.Single(w => w[^1] == id)[0]];
            return from.Name == "Pin" ? from.Parent : from;
        }

        var modes = Source(Node("BufferToRenderEntity"), "Draw Shader");
        Assert.That(Call(modes), Is.EqualTo("Switch"));
        Assert.That((string)Source(modes, "Index").Attribute("Value"), Is.EqualTo("1"));
        string[] names = { "Point", "Sprite", "SphereImposter", "LineFromTo", "LineFromToWidth", "Box" };
        for (var i = 0; i < names.Length; i++)
            Assert.That(Call(Source(modes, i == 0 ? "Input" : $"Input {i + 1}")), Is.EqualTo(names[i] + " (Effect)"));

        // A slot here can leave the line effect requesting a missing COLOR input on frame one.
        var color = Source(Node("LineFromTo (Effect)"), "Color");
        Assert.That(Call(color), Is.EqualTo("Switch"));
        Assert.That((string)Source(color, "Index").Attribute("Comment"), Is.EqualTo("Sprite image"));
        var size = Source(Node("Sprite (Effect)"), "Size");
        Assert.That(Call(size), Is.EqualTo("* (Scalar)"));
        Assert.That(Call(Source(size, "Input")), Is.EqualTo("Size (Particle)"));
        Assert.That((string)Source(size, "Scalar").Attribute("Value"), Is.EqualTo("0.6"));
        Assert.That((string)Source(Node("StructuredBufferResource"), "Element Count").Attribute("Value"),
            Is.EqualTo("100000"));
    }

    [TestCase("HowTo Use Instanced Renderer", "Instance count", "10000", "InstancedRenderer")]
    [TestCase("HowTo Render Sphere Imposters", "Max size", "0.03", "SphereImposter (MaterialExtension)")]
    [TestCase("Reference Use TextureRenderer", "Resolution scale", "1", "TextureRenderer")]
    [TestCase("Example Slice 360 with TextureRenderer", "Horizontal Rotation", "0.5", "Slice360Projector")]
    public void RenderersConsumeTheUpdatedBuffer(string file, string control, string initial, string focus)
    {
        var doc = XElement.Load(Path.Combine(TestContext.CurrentContext.TestDirectory,
            "../../../../help/Compute System/Rendering", file + ".vl"));
        var package = doc.Elements("NugetDependency").Single(d => (string)d.Attribute("Location") == "VL.Fuse");
        Assert.That(package.Attribute("Version"), Is.Null);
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

        Assert.That(Call(nodes.Single(n => (string)n.Element(Property + "HelpFocus") == "High")), Is.EqualTo(focus));
        Assert.That(nodes.Any(n => Call(n) == "ComputeStage"), Is.False);
        var controlPad = doc.Descendants("Pad").Single(p => (string)p.Attribute("Comment") == control);
        Assert.That((string)controlPad.Attribute("Value"), Is.EqualTo(initial));
        var resource = Node("StructuredBufferResource");
        var stage = Node("ComputeStage (StructuredBuffer)");
        var system = Node("ComputeSystem");
        var entry = Source(system, "Compute Stage");
        Assert.That(Source(entry, "Resource"), Is.SameAs(resource));
        var textures = nodes.Where(n => Call(n) == "TextureRenderer").ToArray();
        if (textures.Length == 0)
        {
            Assert.That(entry, Is.SameAs(stage));
            Assert.That(Call(Source(stage, "ShaderNode")), Is.EqualTo("Group (GpuVoid)"));
            Assert.That(Source(Node("HelpWindow (3D View)"), "Camera"), Is.SameAs(Node("OrbitCamera")));
            var mesh = focus == "InstancedRenderer";
            var renderer = Node(mesh ? focus : "BufferToEntity");
            Assert.That(Source(renderer, "Resource"), Is.SameAs(resource));
            if (mesh)
            {
                Assert.That(Source(resource, "Element Count"), Is.SameAs(controlPad));
                Assert.That(Source(renderer, "Compute System"), Is.SameAs(system));
                Assert.That(Call(Source(renderer, "Mesh")), Is.EqualTo("TorusMesh"));
            }
            else
            {
                Assert.That(Source(renderer, "Material"), Is.SameAs(Node(focus)));
                Assert.That(Call(Source(Node(focus), "Size")), Is.EqualTo("Size (Particle)"));
                Assert.That(Source(Node("Random"), "Max"), Is.SameAs(controlPad));
            }
            return;
        }

        var slice = focus == "Slice360Projector";
        Assert.That(textures.Length, Is.EqualTo(slice ? 2 : 1));
        Assert.That(entry, Is.SameAs(Node("Group (ComputeStage)")));
        Assert.That(Source(entry, "Compute Stage"), Is.SameAs(Node("ProbabilityRecycler")));
        Assert.That(Source(entry, "Compute Stage 2"), Is.SameAs(stage));
        Assert.That(Call(Source(stage, "ShaderNode")), Is.EqualTo(slice ? "Group (GpuVoid)" : "Integrate"));
        foreach (var renderer in textures)
        {
            Assert.That(Source(renderer, "Resource"), Is.SameAs(resource));
            Assert.That(Call(Source(renderer, "Skip")), Is.EqualTo("IsAlive"));
        }
        var screen = Source(Node("FullscreenQuadRenderer (Depth)"), "Texture");
        Assert.That(Source(entry, slice ? "Compute Stage 4" : "Compute Stage 3"), Is.SameAs(screen));
        Assert.That(Source(screen, "CameraComponent"), Is.SameAs(Node("OrbitCamera")));
        XElement input;
        if (slice)
        {
            var projection = Source(Node("SliceCartesianTo360Texture"), "Texture");
            Assert.That(Source(entry, "Compute Stage 3"), Is.SameAs(projection));
            var camera = Source(projection, "CameraComponent");
            Assert.That(camera, Is.SameAs(Node("Slice360Camera")));
            Assert.That(Source(Node(focus), "Camera"), Is.SameAs(camera));
            input = Source(camera, control);
        }
        else
            input = Source(Source(screen, "resolution"), "Input 2");

        var slot = input.Attribute("SlotId").Value;
        Assert.That(wires.Any(w => ids[w[0]] == controlPad && (string)ids[w[^1]].Attribute("SlotId") == slot), Is.True);
    }
}
