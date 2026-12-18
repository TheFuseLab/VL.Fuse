using System.IO;
using System.Linq;
using System.Xml.Linq;
using NUnit.Framework;

namespace PatchTests;

[TestFixture]
public class TextureHelpTests
{
    private static readonly string Root = Path.GetFullPath(
        Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../.."));
    private static readonly XNamespace Property = "property";

    private static string Call(XElement node) => (string)node.Element(Property + "NodeReference")?
        .Elements("Choice").LastOrDefault()?.Attribute("Name");

    [TestCase("Write To Texture", 2, 2)]
    [TestCase("Use Average", 1, 1)]
    [TestCase("Use Sample", 1, 1)]
    [TestCase("Use Average To Diffuse", 2, 1)]
    [TestCase("Use Average To Diffuse 3D", 2, 1)]
    [TestCase("Game of Life", 3, 1)]
    [TestCase("Reaction Diffusion", 2, 1)]
    [TestCase("Fake Fluid", 1, 1)]
    [TestCase("Fluid Simulation", 9, 1)]
    public void TextureHelpUsesEditablePublicStages(string title, int stageCount, int resources)
    {
        var path = Path.Combine(Root, "help/Compute System/Texture", $"HowTo {title}.vl");
        var doc = XElement.Load(path);
        Assert.That(doc.Elements("DocumentDependency"), Is.Empty);
        var package = doc.Elements("NugetDependency").Single(d => (string)d.Attribute("Location") == "VL.Fuse");
        Assert.That(package.Attribute("Version"), Is.Null);
        var nodes = doc.Descendants("Node").ToArray();
        var stages = nodes.Where(n => Call(n) == "ComputeStage (Texture)").ToArray();
        Assert.That(stages, Has.Length.EqualTo(stageCount));
        Assert.That(nodes.Count(n => Call(n) == "TextureResource"), Is.EqualTo(resources));
        Assert.That(nodes.Count(n => Call(n) == "ComputeSystem"), Is.EqualTo(1));
        Assert.That(nodes.Count(n => Call(n) == "Group (ComputeStage)"), Is.AtLeast(resources));
        Assert.That(nodes.Any(n => Call(n) is "ComputeStage" or "TextureStage" or "StageBindings"), Is.False);
        foreach (var node in nodes.Where(n => Call(n) is "ComputeStage (Texture)" or "TextureResource"
                     or "Group (ComputeStage)" or "ComputeSystem"))
        {
            var reference = node.Element(Property + "NodeReference");
            Assert.That((string)reference.Attribute("LastDependency"), Is.EqualTo("VL.Fuse.vl"));
            Assert.That((string)reference.Attribute("LastCategoryFullName"), Is.EqualTo("Fuse.Compute"));
        }

        var ids = doc.DescendantsAndSelf().Attributes("Id").Select(a => a.Value).ToHashSet();
        var wires = doc.Descendants("Link").Select(w => w.Attribute("Ids").Value.Split(',')).ToArray();
        Assert.That(wires.SelectMany(w => w).Except(ids), Is.Empty, "Dangling link or bend");
        foreach (var stage in stages)
        {
            string Pin(string name) => stage.Elements("Pin").Single(p => p.Attribute("Name").Value == name)
                .Attribute("Id").Value;
            Assert.That(wires.Any(w => w[^1] == Pin("ShaderNode")), Is.True);
            Assert.That(wires.Any(w => w[0] == Pin("Output")), Is.True);
        }
        var app = nodes.Single(n => (string)n.Attribute("Name") == "Application").Element("Patch").Element("Canvas");
        Assert.That(app.Elements("Node").Any(n => (string)n.Element(Property + "HelpFocus") == "High"), Is.True);
        var question = app.Elements("Pad").Single(p => (string)p.Attribute("Value") is { } v && v.EndsWith("?"));
        Assert.That(Bounds(question)[0], Is.GreaterThanOrEqualTo(64), "Keep clear of the Create/Update indicators.");
        Assert.That(app.Elements("Overlay").Any(), Is.True);
        var boundary = stages.Where(n => n.Elements("Pin").Any(p => (string)p.Attribute("Name") == "Boundary Only 2D"
            && (bool?)p.Attribute("DefaultValue") == true));
        Assert.That(boundary.Count(), Is.EqualTo(title == "Fluid Simulation" ? 1 : 0));
    }

    private static int[] Bounds(XElement element) =>
        element.Attribute("Bounds").Value.Split(',').Select(int.Parse).ToArray();

    [TestCase("Use Average", "Average")]
    [TestCase("Use Sample", "Sampled")]
    public void BothTexturePreviewsFitTheOpeningView(string title, string result)
    {
        var doc = XElement.Load(Path.Combine(Root, "help/Compute System/Texture", $"HowTo {title}.vl"));
        var canvas = doc.Descendants("Node").Single(n => (string)n.Attribute("Name") == "Application")
            .Element("Patch").Element("Canvas");
        int[] Preview(string name) => Bounds(canvas.Elements("Pad").Single(p => (string)p.Attribute("Comment") == name));
        var left = Preview("Source");
        var right = Preview(result);
        Assert.That(left[0] + left[2], Is.LessThan(right[0]));
        Assert.That(left.Skip(1), Is.EqualTo(right.Skip(1)), "Both previews should have the same baseline and size.");
        // 948 x 927 editor with tab strip and frame.
        Assert.That(right[0] + right[2], Is.LessThanOrEqualTo(930));
        Assert.That(right[1] + right[3], Is.LessThanOrEqualTo(860));
    }

    [TestCase("Use Average To Diffuse 3D", "Decay", "-", "Input 2")]
    [TestCase("Fake Fluid", "Tessellation", "Plane", "Tessellation")]
    [TestCase("Fluid Simulation", "Dye Advection Strength", "ApplyFluid2D", "Advection Strength")]
    public void ExperimentControlFeedsItsOriginalInput(string title, string label, string node, string pin)
    {
        var doc = XElement.Load(Path.Combine(Root, "help/Compute System/Texture", $"HowTo {title}.vl"));
        var app = doc.Descendants("Node").Single(n => (string)n.Attribute("Name") == "Application").Element("Patch");
        var canvas = app.Element("Canvas");
        var control = canvas.Elements("Pad").Single(p => (string)p.Attribute("Comment") == label);
        Assert.That(Bounds(control)[1], Is.LessThan(300));
        var wires = app.Elements("Link").Select(w => w.Attribute("Ids").Value.Split(',')).ToArray();
        var writer = wires.Single(w => w[0] == control.Attribute("Id").Value)[^1];
        var slot = canvas.Elements("Pad").Single(p => (string)p.Attribute("Id") == writer).Attribute("SlotId").Value;
        Assert.That(app.Elements("Slot").Count(s => (string)s.Attribute("Id") == slot), Is.EqualTo(1));
        var reader = canvas.Elements("Pad").Single(p => (string)p.Attribute("SlotId") == slot
            && (string)p.Attribute("Id") != writer);
        var target = canvas.Elements("Node").Single(n => Call(n) == node)
            .Elements("Pin").Single(p => (string)p.Attribute("Name") == pin);
        Assert.That(wires.Single(w => w[^1] == target.Attribute("Id").Value)[0], Is.EqualTo(reader.Attribute("Id").Value));
    }

    [TestCase("Game of Life")]
    [TestCase("Reaction Diffusion")]
    [TestCase("Use Average To Diffuse")]
    public void InitialSeedCanBeRepeated(string title)
    {
        var doc = XElement.Load(Path.Combine(Root, "help/Compute System/Texture", $"HowTo {title}.vl"));
        var seed = doc.Descendants("Pad").Single(p => (string)p.Attribute("Comment") == "Seed");
        var onOpen = doc.Descendants("Node").Single(n => Call(n) == "OnOpen");
        var wires = doc.Descendants("Link").Select(w => w.Attribute("Ids").Value.Split(',')).ToArray();
        string Pin(XElement n, string name) =>
            n.Elements("Pin").Single(p => (string)p.Attribute("Name") == name).Attribute("Id").Value;
        Assert.That(wires.Any(w => w[0] == seed.Attribute("Id").Value && w[^1] == Pin(onOpen, "Simulate")), Is.True);
        var target = wires.Single(w => w[0] == Pin(onOpen, "Output"))[^1];
        Assert.That(doc.Descendants("Node").Any(n => Call(n) == "ComputeStage (Texture)"
            && Pin(n, "Enabled") == target), Is.True);
    }

    private static System.Func<XElement, string, XElement> SourceOf(XElement doc)
    {
        var wires = doc.Descendants("Link").Select(w => w.Attribute("Ids").Value.Split(','))
            .ToLookup(w => w[^1], w => w[0]);
        var pins = doc.Descendants("Pin").ToDictionary(p => p.Attribute("Id").Value);
        return (node, name) =>
        {
            var input = node.Elements("Pin").Single(p => p.Attribute("Name").Value == name);
            return pins[wires[input.Attribute("Id").Value].Single()].Parent;
        };
    }

    [Test]
    public void VolumeTrailCameraFacesTheSimulation()
    {
        var doc = XElement.Load(Path.Combine(Root, "help/Compute System/Texture/HowTo Use Average To Diffuse 3D.vl"));
        var window = doc.Descendants("Node").Single(n => Call(n) == "HelpWindow (3D View)");
        var camera = SourceOf(doc)(window, "Camera");
        Assert.That(Call(camera), Is.EqualTo("OrbitCamera"));
        var distance = camera.Elements("Pin").Single(p => (string)p.Attribute("Name") == "Initial Distance");
        // Stride uses a signed offset. A positive offset puts the entire trail behind the camera.
        Assert.That((float)distance.Attribute("DefaultValue"), Is.LessThan(0f));
    }

    [TestCase("Game of Life", 1)]
    [TestCase("Write To Texture", 2)]
    public void TexturePreviewsReadThePublishedResourceAndHaveOpaqueAlpha(string title, int count)
    {
        var doc = XElement.Load(Path.Combine(Root, "help/Compute System/Texture", $"HowTo {title}.vl"));
        var app = doc.Descendants("Node").Single(n => (string)n.Attribute("Name") == "Application").Element("Patch");
        var nodes = app.Element("Canvas").Elements("Node").ToArray();
        var source = SourceOf(doc);
        var previews = nodes.Where(n => Call(n) == "RenderTexture (Fuse)").ToArray();
        Assert.That(previews, Has.Length.EqualTo(count));
        var inputs = previews.Select(n => source(n, "Input")).ToArray();
        foreach (var color in inputs)
        {
            Assert.That(Call(color), Is.EqualTo("xyz+w (join)"));
            Assert.That((float)color.Elements("Pin").Single(p => (string)p.Attribute("Name") == "w")
                .Attribute("DefaultValue"), Is.EqualTo(1f));
        }

        var reads = inputs.Select(n => source(n, "xyz")).ToArray();
        var views = reads.Select(n => source(n, "Texture")).ToArray();
        Assert.That(views.Select(Call), Is.All.EqualTo("GetTexture"));
        Assert.That(views.Select(n => source(n, "Resource")),
            Is.EquivalentTo(nodes.Where(n => Call(n) == "TextureResource")));
        if (title == "Game of Life")
        {
            Assert.That(Call(reads.Single()), Is.EqualTo("TextureGet"));
            Assert.That(Call(source(views.Single(), "Attribute")), Is.EqualTo("CellData"));
            return;
        }

        Assert.That(reads.Select(Call), Is.All.EqualTo("SampleLevel"));
        var plane = reads.Single(n => Call(source(source(n, "Texture"), "Attribute")) == "NoiseData");
        Assert.That(Call(source(plane, "Texture Coords")), Is.EqualTo("TexCoord"));
        var volume = reads.Single(n => Call(source(source(n, "Texture"), "Attribute")) == "NoiseData3D");
        var coords = source(volume, "Texture Coords");
        Assert.That(Call(coords), Is.EqualTo("xy+z (join)"));
        Assert.That(Call(source(coords, "xy")), Is.EqualTo("TexCoord"));
        var depth = coords.Elements("Pin").Single(p => (string)p.Attribute("Name") == "z");
        var pad = app.Element("Canvas").Elements("Pad").Single(p => (string)p.Attribute("Comment") == "Z");
        Assert.That((float)pad.Attribute("Value"), Is.EqualTo(0.5f));
        Assert.That(app.Elements("Link").Any(w => (string)w.Attribute("Ids") ==
            $"{pad.Attribute("Id").Value},{depth.Attribute("Id").Value}"), Is.True);
    }


    [Test]
    public void LifeSeedsBinaryCellsBeforeCountingNeighbors()
    {
        var doc = XElement.Load(Path.Combine(Root, "help/Compute System/Texture/HowTo Game of Life.vl"));
        var source = SourceOf(doc);
        var group = doc.Descendants("Node").Single(n => Call(n) == "Group (ComputeStage)");
        var stage = source(group, "Compute Stage");
        Assert.That(Call(source(stage, "Enabled")), Is.EqualTo("OnOpen"));
        var write = source(stage, "ShaderNode");
        var integer = source(write, "The Source");
        Assert.That(Call(integer), Is.EqualTo("To"));
        Assert.That(Call(source(integer, "x")), Is.EqualTo("Step"));
    }

    [Test]
    public void FakeFluidKeepsTheNormalPositiveOnFlatEmptyCells()
    {
        var doc = XElement.Load(Path.Combine(Root, "help/Compute System/Texture/HowTo Fake Fluid.vl"));

        var source = SourceOf(doc);
        var normalize = doc.Descendants("Node").Single(n => Call(n) == "Normalize");
        var vector = source(normalize, "Input");
        Assert.That(Call(vector), Is.EqualTo("xy+z (join)"));
        var floor = source(vector, "z");
        Assert.That(Call(floor), Is.EqualTo("Max"));
        Assert.That(Call(source(floor, "Input")), Is.EqualTo("*"));
        var epsilon = source(floor, "Input 2");
        Assert.That(Call(epsilon), Is.EqualTo("EPSILON"));
        var digits = epsilon.Elements("Pin").Single(p => (string)p.Attribute("Name") == "Digits");
        Assert.That((int)digits.Attribute("DefaultValue"), Is.EqualTo(6));
    }
}
