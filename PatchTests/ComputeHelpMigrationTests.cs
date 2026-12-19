using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using NUnit.Framework;

namespace PatchTests;

[TestFixture]
public class ComputeHelpMigrationTests
{
    private static readonly string Help = Path.GetFullPath(
        Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../help"));
    private static readonly XNamespace Property = "property";

    [Test]
    public void ComputeExamplesResolvePublicStagesAndKeepLinksAndOperationsIntact()
    {
        int examples = 0;
        foreach (var file in Directory.EnumerateFiles(Help, "*.vl", SearchOption.AllDirectories))
        {
            if (!File.ReadLines(file).Any(line => line.Contains("Name=\"ComputeSystem\""))) continue;
            var doc = XElement.Load(file);
            var nodes = doc.Descendants(Property + "NodeReference")
                .Select(reference => (Reference: reference, Name: (string)reference.Elements("Choice").LastOrDefault()?.Attribute("Name")))
                .ToArray();
            if (!nodes.Any(n => n.Name == "ComputeSystem")) continue;
            examples++;

            Assert.That(doc.Elements("NugetDependency").Count(n => (string)n.Attribute("Location") == "VL.Fuse"),
                Is.EqualTo(1), file);
            Assert.That(doc.Elements("DocumentDependency").Select(n => Path.GetFileName((string)n.Attribute("Location")))
                .Where(name => name.StartsWith("Fuse.", StringComparison.Ordinal)), Is.Empty, file);
            var ids = doc.DescendantsAndSelf().Attributes("Id").Select(id => id.Value).ToArray();
            var known = ids.ToHashSet();
            Assert.That(known.Count, Is.EqualTo(ids.Length), file);
            var links = doc.Descendants("Link").Select(l => l.Attribute("Ids").Value.Split(',')).ToArray();
            var references = links.SelectMany(edge => edge)
                .Concat(doc.Descendants().Attributes("SlotId").Select(a => a.Value))
                .Concat(doc.Descendants("Patch").Attributes("ParticipatingElements")
                    .SelectMany(a => a.Value.Split(',', StringSplitOptions.RemoveEmptyEntries)));
            Assert.That(references.Where(id => !known.Contains(id)), Is.Empty, file);

            foreach (var (reference, name) in nodes)
            {
                if (name is not ("ComputeSystem" or "Group (ComputeStage)" or "TextureResource"
                    or "StructuredBufferResource" or "ComputeStage" or "ComputeStage (Texture)"
                    or "ComputeStage (StructuredBuffer)")) continue;
                Assert.That((string)reference.Attribute("LastDependency"), Is.EqualTo("VL.Fuse.vl"), file);
                Assert.That((string)reference.Attribute("LastCategoryFullName"), Is.EqualTo("Fuse.Compute"), file);
                if (name == "ComputeStage")
                {
                    // Only the overview and the isolated F1 reference illustrate the generic stage.
                    var intro = Path.GetFileName(file) == "Explanation What is ComputeSystem.vl";
                    if (intro)
                        Assert.That((string)reference.Parent.Element(Property + "HelpFocus"), Is.EqualTo("High"));
                    else
                    {
                        Assert.That(Path.GetFileName(file), Is.EqualTo("Reference Overview Compute System.vl"), file);
                        Assert.That(links, Is.Empty, file);
                    }
                    var pins = reference.Parent.Elements("Pin").Select(p => (string)p.Attribute("Id")).ToHashSet();
                    Assert.That(links.SelectMany(edge => edge).Where(pins.Contains), Is.Empty, file);
                }
            }
        }
        Assert.That(examples, Is.Positive);
    }

    [Test]
    public void OneLoopResourceFeedsTheStageOnUpdate()
    {
        var doc = XElement.Load(Path.Combine(Help, "Particles/Emission/Reference One Loop Emission.vl"));
        var body = doc.Descendants("Node").Single(n => (string)n.Attribute("Name") == "OneLoopEmissionIntegration")
            .Element("Patch");
        var update = body.Elements("Patch").Single(p => (string)p.Attribute("Name") == "Update");
        var stage = body.Element("Canvas").Elements("Node").Single(n =>
            (string)n.Element(Property + "NodeReference")?.Elements("Choice").LastOrDefault()?.Attribute("Name")
                == "ComputeStage (StructuredBuffer)");
        string Resource(XElement node) => node.Elements("Pin").Single(p => (string)p.Attribute("Name") == "Resource")
            .Attribute("Id").Value;
        var links = body.Elements("Link").Select(l => l.Attribute("Ids").Value.Split(',')).ToArray();
        var input = links.Single(l => l[0] == Resource(update))[^1];
        Assert.That(links.Single(l => l[^1] == Resource(stage))[0], Is.EqualTo(input));
    }

    private static string Call(XElement node) => (string)node.Element(Property + "NodeReference")?
        .Elements("Choice").LastOrDefault()?.Attribute("Name");

    private static XElement Source(XElement node, string pin)
    {
        var doc = node.Document;
        var id = node.Elements("Pin").Single(p => (string)p.Attribute("Name") == pin).Attribute("Id").Value;
        var edge = doc.Descendants("Link").Select(l => l.Attribute("Ids").Value.Split(',')).Single(l => l[^1] == id);
        return doc.Descendants().Single(n => (string)n.Attribute("Id") == edge[0]);
    }

    private static XElement Application(string relative) => XDocument.Load(Path.Combine(Help, relative + ".vl"))
        .Descendants("Node").Single(n => (string)n.Attribute("Name") == "Application")
        .Element("Patch").Element("Canvas");

    [Test]
    public void AnimatedPointCloudWritesPositionBeforeIntegrationAndFlagsAfterIt()
    {
        var canvas = Application("IO/PLY/HowTo Animate Pointcloud");
        var stage = canvas.Elements("Node").Single(n => Call(n) == "IntegrationStage");
        Assert.That((string)stage.Elements("Pin").Single(p => (string)p.Attribute("Name") == "Integration Mode")
            .Attribute("DefaultValue"), Is.EqualTo("DirectVelocity"));
        var band = canvas.Elements("Node").Single(n => Call(n) == "Distance");
        var height = Source(band, "Input1").Parent;
        Assert.That(Call(height), Is.EqualTo("y"));
        Assert.That(Call(Source(height, "Input").Parent), Is.EqualTo("PLYPosition3"));
        Assert.That(Call(Source(band, "Input2").Parent), Is.EqualTo("LFO (MinMax)"));
        var position = Source(stage, "Pre Integration").Parent;
        Assert.That(Call(Source(position, "The Target").Parent), Is.EqualTo("Position (Particle)"));
        var post = Source(stage, "Post Integration").Parent;
        Assert.That(Call(post), Is.EqualTo("Group (GpuVoid)"));
        Assert.That(Call(Source(Source(post, "Input 2").Parent, "The Target").Parent), Is.EqualTo("Id (Particle)"));
        var recycler = canvas.Elements("Node").Single(n => Call(n) == "ProbabilityRecycler");
        var group = canvas.Elements("Node").Single(n => Call(n) == "Group (ComputeStage)" &&
            Source(n, "Compute Stage 2").Parent == stage);
        Assert.That(Source(group, "Compute Stage").Parent, Is.SameAs(recycler));
    }

    [Test]
    public void ProbesCombineAccelerationAndAvoidanceBeforeLimitingVelocity()
    {
        var canvas = Application("Particles/Steering/HowTo Set Probes");
        var stage = canvas.Elements("Node").Single(n => Call(n) == "IntegrationStage");
        var velocity = Source(stage, "Pre Integration").Parent;
        Assert.That(Call(Source(velocity, "The Target").Parent), Is.EqualTo("Velocity (Particle)"));
        var limit = Source(velocity, "The Source").Parent;
        Assert.That(Call(limit), Is.EqualTo("Limit"));
        var sum = Source(limit, "Input").Parent;
        Assert.That(Call(sum), Is.EqualTo("+"));
        var terms = new[] { "Input", "Input 2", "Input 3" }.Select(pin => Source(sum, pin).Parent).ToArray();
        Assert.That(terms.Select(Call), Is.EquivalentTo(new[] { "Velocity (Particle)", "ObstacleAvoidance", "* (Scalar)" }));
        var acceleration = terms.Single(n => Call(n) == "* (Scalar)");
        Assert.That(Call(Source(acceleration, "Scalar").Parent), Is.EqualTo("DeltaTime (Global)"));
        Assert.That(Call(Source(acceleration, "Input").Parent), Is.EqualTo("* (Scalar)"));
        Assert.That(Call(Source(Source(stage, "Post Integration").Parent, "Input 4").Parent), Is.EqualTo("SetProbes"));
    }

    [TestCase("Particles/Trails/Reference Trails")]
    [TestCase("Particles/Steering/Example Wanderer Trails")]
    public void TrailsUseThePackageSimulationAndItsOwnResources(string relative)
    {
        var canvas = Application(relative);
        var nodes = canvas.Elements("Node").ToArray();
        var sim = nodes.Single(n => Call(n) == "TrailsSimulation");
        var reference = sim.Element(Property + "NodeReference");
        Assert.That((string)reference.Attribute("LastCategoryFullName"), Is.EqualTo("Fuse.Particles"));
        Assert.That((string)reference.Attribute("LastDependency"), Is.EqualTo("VL.Fuse.vl"));
        Assert.That(Call(Source(sim, "Follow Emission").Parent), Is.EqualTo("Region (1->1)"));
        var system = nodes.Single(n => Call(n) == "ComputeSystem");
        Assert.That(Source(system, "Compute Stage").Parent, Is.SameAs(sim));
        var lines = nodes.Single(n => Call(n) == "LineStripComputeRenderer");
        Assert.That(Source(lines, "Resource").Parent, Is.SameAs(sim));
        var views = nodes.Where(n => Call(n) is "BufferToRenderEntityGroup" or "BufferToRenderEntity")
            .Select(n => Source(n, "Resource")).ToArray();
        Assert.That(views.All(v => v.Parent == sim), Is.True);
        Assert.That(views.Select(v => (string)v.Attribute("Name")), Is.EquivalentTo(new[] { "Lead Resource", "FollowResource" }));
        if (relative.EndsWith("Wanderer Trails", StringComparison.Ordinal))
        {
            Assert.That(Source(system, "Compute Stage 2").Parent, Is.SameAs(lines));
            Assert.That((float)Source(lines, "Max Distance").Attribute("Value"), Is.EqualTo(0.25f));
            var samples = views.Single(v => (string)v.Attribute("Name") == "FollowResource");
            var sampleView = nodes.Single(n => Call(n) == "BufferToRenderEntityGroup" &&
                Source(n, "Resource") == samples);
            Assert.That((string)Source(sampleView, "Enabled").Attribute("Value"), Is.EqualTo("True"));
        }
    }

    [Test]
    public void DebugViewLimitsBothReadbacksAndDrawsTheActualPositionAtAnIdBasedLocation()
    {
        var doc = XDocument.Load(Path.Combine(Help, "Particles/General/HowTo Debug Buffers.vl"));
        var nodes = doc.Descendants("Node").ToArray();
        XElement Node(string name) => nodes.Single(n => Call(n) == name);
        var resource = Node("StructuredBufferResource");
        var limit = Node("Min");
        Assert.That(Source(limit, "Input"), Is.SameAs(Source(resource, "Element Count")));
        var readers = nodes.Where(n => Call(n) == "ReadBack").ToArray();
        Assert.That(readers.Length, Is.EqualTo(2));
        foreach (var reader in readers)
            Assert.That(Source(reader, "Element Count").Parent, Is.SameAs(limit));

        var sprite = Node("Sprite (Effect)");
        Assert.That(Source(sprite, "Color").Parent, Is.SameAs(Node("DebugValue")));
        Assert.That(Call(Source(Node("DebugValue"), "Input").Parent), Is.EqualTo("Position (Particle)"));
        var join = Source(sprite, "Position").Parent;
        Assert.That(Call(join), Is.EqualTo("x+y+z (join)"));
        var spacing = Source(join, "x").Parent;
        var centered = Source(spacing, "Input").Parent;
        var convert = Source(centered, "Input").Parent;
        Assert.That(Call(Source(convert, "x").Parent), Is.EqualTo("Id (Particle)"));
    }

    [TestCase("HowTo Use MSDF Font with ComputeSystem")]
    [TestCase("HowTo Use MSDF Font with ComputeSystem Rotated")]
    public void TransparentGlyphQuadsBlendWithoutDepthOcclusion(string name)
    {
        var doc = XDocument.Load(Path.Combine(Help, "Rendering/Font", name + ".vl"));
        var draw = doc.Descendants("Node").Where(n => Call(n) == "BufferToRenderEntity")
            .Single(n => Call(Source(n, "Draw Shader").Parent).StartsWith("TextQuad"));
        Assert.That(Call(Source(draw, "Depth Stencil State").Parent), Is.EqualTo("None"));
        Assert.That(Call(Source(draw, "Blend State").Parent), Is.EqualTo("AlphaBlend"));
    }

    [TestCase("IO/Alembic/Example Connect Surface Points")]
    [TestCase("IO/Alembic/Example Spawn Boxes")]
    [TestCase("IO/Alembic/Example Spawn Hair")]
    [TestCase("IO/Alembic/Example Spawn Particles")]
    [TestCase("IO/PLY/HowTo Render a PLY Pointcloud Multiple Times")]
    public void ModelPreviewUsesTheCameraInTheApplicationCanvas(string file)
    {
        var doc = XDocument.Load(Path.Combine(Help, file + ".vl"));
        var canvas = doc.Descendants("Node").Single(n => (string)n.Attribute("Name") == "Application")
            .Element("Patch").Element("Canvas");
        var window = canvas.Elements("Node").Single(n => Call(n) == "HelpWindow (3D View)");
        var camera = Source(window, "Camera").Parent;
        Assert.That(Call(camera), Is.EqualTo("OrbitCamera"));
        Assert.That(camera.Parent, Is.SameAs(canvas));
    }

    [Test]
    public void BoxGridCullingSharesTheProjectionWarpAndViewportWithTheRenderer()
    {
        var doc = XDocument.Load(Path.Combine(Help, "IO/PLY/Reference OctreePly BoxGrid.vl"));
        var canvas = doc.Descendants("Node").Single(n => (string)n.Attribute("Name") == "Application")
            .Element("Patch").Element("Canvas");
        XElement Node(string name) => canvas.Elements("Node").Single(n => Call(n) == name);
        // A second SceneWindow sharing this camera and root would draw a duplicate view.
        var scene = Node("SceneWindow");
        var projection = Node("TextureWindow");
        var tree = Source(scene, "Input").Parent;
        var atlas = Source(projection, "Input").Parent;
        var points = Source(atlas, "Input").Parent;
        Assert.That(Call(tree), Is.EqualTo("RootScene"));
        Assert.That(Call(atlas), Is.EqualTo("ProjectionTexture (360 To BoxGrid)"));
        Assert.That(Call(points), Is.EqualTo("RootScene"));
        Assert.That(points, Is.Not.SameAs(tree));
        Assert.That(Call(Source(points, "Child").Parent), Is.EqualTo("BufferToRenderEntityGroup"));
        Assert.That(Source(Node("WindowState"), "Input").Parent, Is.SameAs(scene));
        var grid = Node("OctreePlyCullBoxGrid");
        var frustum = Node("OctreePlyCull");
        var project = Node("ProjectPointWithSize");
        foreach (var (pin, other, otherPin) in new[]
        {
            ("Projection", project, "Projection"),
            ("View Warp", project, "ViewWarp"),
            ("Viewport Height", frustum, "Viewport Height")
        })
        {
            var slot = (string)Source(other, otherPin).Attribute("SlotId");
            Assert.That(slot, Is.Not.Null);
            Assert.That((string)Source(grid, pin).Attribute("SlotId"), Is.EqualTo(slot));
        }
    }
}
