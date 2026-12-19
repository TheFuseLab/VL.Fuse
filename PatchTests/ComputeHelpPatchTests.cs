using System.IO;
using System.Linq;
using System.Xml.Linq;
using NUnit.Framework;

namespace PatchTests;

[TestFixture]
public class ComputeHelpPatchTests
{
    private static XElement Patch(string file)
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../help", file + ".vl");
        return XDocument.Load(path).Descendants("Node").Single(n => (string)n.Attribute("Name") == "Application").Element("Patch");
    }

    private static string Call(XElement node) => (string)node.Element(XName.Get("NodeReference", "property"))?
        .Elements("Choice").LastOrDefault()?.Attribute("Name");

    private static XElement Input(XElement patch, XElement node, string pin)
    {
        var id = (string)node.Elements("Pin").Single(p => (string)p.Attribute("Name") == pin).Attribute("Id");
        var source = patch.Elements("Link").Select(l => ((string)l.Attribute("Ids")).Split(','))
            .Single(pair => pair.Last() == id).First();
        return patch.Descendants().Single(e => (string)e.Attribute("Id") == source);
    }

    [Test]
    public void FlowLinesSizeTheirBufferFromTheSameGridUsedToPlaceTheSamples()
    {
        var patch = Patch("Compute System/Examples/Example Flow Lines For Optical Flow");
        var nodes = patch.Element("Canvas").Elements("Node").ToArray();
        var resource = nodes.Single(n => Call(n) == "StructuredBufferResource");
        var size = Input(patch, resource, "Element Count").Parent;
        Assert.That(Call(size), Is.EqualTo("GridTotalCount (3D)"));
        var lookup = nodes.Single(n => Call(n) == "IDToPosition (3D)");
        var grid = (string)Input(patch, lookup, "Input").Attribute("SlotId");
        Assert.That(grid, Is.Not.Null);
        Assert.That((string)Input(patch, size, "Input").Attribute("SlotId"), Is.EqualTo(grid));
    }

    [Test]
    public void OpticalFlowUsesTheSelectedAdvectionForBothThePreviewAndTheParticleField()
    {
        var patch = Patch("Compute/Texture/Example Use Optical Flow");
        var nodes = patch.Element("Canvas").Elements("Node").ToArray();
        var selected = nodes.Where(n => Call(n) == "Switch (Boolean)" && n.Elements("Pin").Any(p => (string)p.Attribute("Name") == "Input"))
            .Single(n => Call(Input(patch, n, "Input").Parent) == "Advect");
        Assert.That(Call(Input(patch, selected, "Input 2").Parent), Is.EqualTo("AdvectAdditive"));
        Assert.That(nodes.Where(n => Call(n) == "Texture2DVectorField")
            .Count(n => Input(patch, n, "Texture").Parent == selected), Is.EqualTo(1));
        Assert.That(nodes.Any(n => Call(n) == "TextureIn (Fuse)" &&
            Input(patch, n, "Texture").Parent == selected), Is.True);
    }

    [TestCase("Reference CylindricalSliceRenderer")]
    [TestCase("Reference EquirectangularSliceRenderer")]
    public void PanoramaComparisonAlignsTheSeamAndComparesTheSameChannel(string example)
    {
        var patch = Patch("Rendering/Projection/" + example);
        var nodes = patch.Element("Canvas").Elements("Node").ToArray();
        var projector = nodes.Single(n => Call(n) == "Slice360Projector");
        var wrap = Input(patch, projector, "TexCoord").Parent;
        Assert.That(Call(wrap), Is.EqualTo("Frac"));
        var shift = Input(patch, wrap, "Input").Parent;
        Assert.That(Call(shift), Is.EqualTo("+"));
        Assert.That(Call(Input(patch, shift, "Input").Parent), Is.EqualTo("TexCoord"));
        Assert.That((string)Input(patch, shift, "Input 2").Attribute("Value"), Is.EqualTo("0.5, 0"));

        var sample = nodes.Single(n => Call(n) == "Sample");
        var splits = nodes.Where(n => Call(n) == "x-y-z-w (split)").ToArray();
        var reference = splits.Single(n => Input(patch, n, "value").Parent == sample);
        var projected = splits.Single(n => Input(patch, n, "value").Parent == projector);
        var compare = nodes.Single(n => Call(n) == "x+y+z+w (join)");
        var red = Input(patch, compare, "x");
        var green = Input(patch, compare, "y");
        Assert.That(red.Parent, Is.SameAs(reference));
        Assert.That(green.Parent, Is.SameAs(projected));
        Assert.That((string)red.Attribute("Name"), Is.EqualTo((string)green.Attribute("Name")));
        Assert.That((string)Input(patch, compare, "w").Attribute("Value"), Is.EqualTo("1"));
    }

    [Test]
    public void RepeatedPointCloudUsesTheSceneCameraInTheApplicationPatch()
    {
        var patch = Patch("IO/PLY/HowTo Render a PLY Pointcloud Multiple Times");
        var window = patch.Element("Canvas").Elements("Node").Single(n => Call(n) == "HelpWindow (3D View)");
        var camera = Input(patch, window, "Camera").Parent;
        Assert.That(Call(camera), Is.EqualTo("OrbitCamera"));
        Assert.That(camera.Parent, Is.SameAs(patch.Element("Canvas")));
    }

    [Test]
    public void BoxGridCullingSharesTheProjectionWarpAndViewportWithTheRenderer()
    {
        var patch = Patch("IO/PLY/Reference OctreePly BoxGrid");
        var nodes = patch.Element("Canvas").Elements("Node").ToArray();
        var grid = nodes.Single(n => Call(n) == "OctreePlyCullBoxGrid");
        var frustum = nodes.Single(n => Call(n) == "OctreePlyCull");
        var project = nodes.Single(n => Call(n) == "ProjectPointWithSize");
        foreach (var (pin, other, otherPin) in new[]
        {
            ("Projection", project, "Projection"),
            ("View Warp", project, "ViewWarp"),
            ("Viewport Height", frustum, "Viewport Height")
        })
        {
            var slot = (string)Input(patch, other, otherPin).Attribute("SlotId");
            Assert.That(slot, Is.Not.Null);
            Assert.That((string)Input(patch, grid, pin).Attribute("SlotId"), Is.EqualTo(slot));
        }
    }

    [TestCase("HowTo Use MSDF Font with ComputeSystem", "TextQuad (Effect)")]
    [TestCase("HowTo Use MSDF Font with ComputeSystem Rotated", "TextQuad (Effect,Rotation)")]
    public void TextUsesAlphaBlendingWithoutWritingOverlappingQuadsToDepth(string example, string effect)
    {
        var patch = Patch("Rendering/Font/" + example);
        var nodes = patch.Element("Canvas").Elements("Node").ToArray();
        var draw = nodes.Single(n => Call(n) == "BufferToRenderEntity" && Call(Input(patch, n, "Draw Shader").Parent) == effect);
        Assert.That(Call(Input(patch, draw, "Blend State").Parent), Is.EqualTo("AlphaBlend"));
        Assert.That(Call(Input(patch, draw, "Depth Stencil State").Parent), Is.EqualTo("DepthRead"));
        var stage = draw.Elements("Pin").Single(p => (string)p.Attribute("Name") == "Render Stage");
        Assert.That((string)stage.Attribute("DefaultValue"), Is.EqualTo("Transparent"));
    }
}
