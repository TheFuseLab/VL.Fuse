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

    [Test]
    public void OpticalFlowOnlyCorrectsTheDisplayedColors()
    {
        var patch = Patch("Compute/Texture/Example Use Optical Flow");
        var nodes = patch.Element("Canvas").Elements("Node").ToArray();
        var filter = nodes.Single(n => Call(n) == "FuseFlowColor");
        var flow = nodes.Single(n => Call(n) == "OpticalFlow");
        var frame = Input(patch, flow, "Input");
        Assert.That(Call(frame.Parent), Is.EqualTo("ImagePlayer (Stride)"));
        Assert.That(Input(patch, filter, "Input"), Is.SameAs(frame));
        Assert.That(nodes.Any(n => Call(n) == "RenderTexture2D (GridSpace)" &&
            Input(patch, n, "Texture").Parent == filter), Is.True);
        Assert.That(nodes.Any(n => Call(n) == "TextureIn (Fuse)" &&
            Input(patch, n, "Texture").Parent == filter), Is.True);
    }

    [Test]
    public void OpticalFlowColorPreservesBlackAlphaAndHslLightnessBeforeExposure()
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory,
            "../../../../help/Compute/Texture/shaders/FuseFlowColor_TextureFX.sdsl");
        var source = File.ReadAllText(path);
        Stride.Shaders.Parser.StrideShaderParser.Parse(source, Path.GetFileName(path));
        var function = source[source.IndexOf("float4 AdjustFlowColor")..source.IndexOf("float4 Filter")];
        var shader = function + """
            StructuredBuffer<float4> src : register(t0);
            RWStructuredBuffer<float4> dest : register(u0);
            [numthreads(6,1,1)]
            void main(uint3 id : SV_DispatchThreadID)
            {
                dest[id.x] = AdjustFlowColor(src[id.x], 1.5, 2.77);
            }
            """;
        float[] input = [
            0, 0, 0, 1,  0, 0, 0, 0,  0.001f, 0.001f, 0.001f, 0.4f,
            1, 1, 1, 1,  1, 0, 0, 1,  0.25f, 0.5f, 0.75f, 1
        ];
        var result = ShaderTestRunner.RunFloat4(shader, input.Length / 4, input);
        Assert.That(result.All(float.IsFinite), Is.True);
        var expected = (float[])input.Clone();
        expected[^4] = 0.125f;
        expected[^2] = 0.875f;
        for (int i = 0; i < expected.Length; i++)
            if (i % 4 != 3)
                expected[i] *= System.MathF.Pow(2, 2.77f);
        Assert.That(result, Is.EqualTo(expected).Within(1e-5f));
    }

    [TestCase("Compute System/Examples/Example Flow Lines For Optical Flow", "FuseLineMotion")]
    [TestCase("Particles/Simulation/Example Use Optical Flow For Emission", "FuseParticleMotion")]
    [TestCase("Particles/Simulation/Example Steer Particles with Optical Flow", "FuseParticleMotion")]
    [TestCase("Particles/Simulation/HowTo Use Textures as VectorField", "FuseLandMask")]
    [TestCase("Particles/Simulation/HowTo Use Textures as VectorField", "FuseOceanCurrent")]
    public void TexturePreviewsOnlyFeedAViewer(string file, string filter)
    {
        var patch = Patch(file);
        var nodes = patch.Element("Canvas").Elements("Node").ToArray();
        var preview = nodes.Single(n => Call(n) == filter);
        var source = Input(patch, preview, "Input");
        if (filter.EndsWith("Motion"))
        {
            var flow = InputToPad(patch, source);
            Assert.That(Call(flow.Parent), Is.EqualTo("ColorAndOpticalFlow"));
            Assert.That((string)flow.Attribute("Name"), Is.EqualTo("Optical Flow Texture"));
            Assert.That(patch.Descendants("Pad").Any(p =>
                (string)p.Attribute("Comment") == "Output Format" &&
                (string)p.Attribute("Value") == "R32G32B32A32_Float"), Is.True);
        }
        else
        {
            Assert.That(Call(source.Parent), Is.EqualTo("FileTexture"));
            var consumer = filter == "FuseLandMask" ? "TextureIn (Fuse)" : "Texture2DVectorField";
            Assert.That(Input(patch, nodes.Single(n => Call(n) == consumer), "Texture"), Is.SameAs(source));
            Assert.That(Targets(patch, source), Has.Length.EqualTo(2));
        }
        AssertViewerOnly(patch, preview);
    }

    [TestCase("HowTo Use Collision", "4")]
    [TestCase("HowTo Use ConformToSDF", "6.5")]
    public void SdfPreviewRescalesOnlyTheViewer(string file, string scale)
    {
        var patch = Patch("Particles/Simulation/" + file);
        var preview = patch.Descendants("Node").Single(n => (string)n.Attribute("Name") == "PreviewSDF").Element("Patch");
        var nodes = preview.Element("Canvas").Elements("Node").ToArray();
        var multiply = nodes.Single(n => Call(n) == "* (Scalar)");
        var divide = nodes.Single(n => Call(n) == "/ (Scalar)");
        var range = Input(preview, multiply, "Scalar");
        Assert.That((string)range.Attribute("Value"), Is.EqualTo(scale));
        Assert.That(Input(preview, divide, "Scalar"), Is.SameAs(range));
        var invoke = Input(preview, divide, "Input").Parent;
        Assert.That(Call(invoke), Is.EqualTo("Invoke (Fuse,1->1)"));
        Assert.That(Input(preview, invoke, "Arg").Parent, Is.SameAs(multiply));
        var taps = patch.Descendants("Node").Where(n => Call(n) == "PreviewSDF").ToArray();
        Assert.That(taps, Has.Length.EqualTo(3));
        foreach (var tap in taps)
        {
            var field = Input(patch, tap, "Field");
            Assert.That(field.Name.LocalName, Is.EqualTo("Pin"));
            Assert.That(Targets(patch, field), Has.Length.EqualTo(2));
            AssertViewerOnly(patch, tap);
        }
    }

    private static void AssertViewerOnly(XElement patch, XElement preview)
    {
        var output = preview.Elements("Pin").Single(p => (string)p.Attribute("Kind") == "OutputPin");
        var id = Targets(patch, output).Single();
        var viewer = patch.Descendants("Pad").Single(p => (string)p.Attribute("Id") == id);
        Assert.That((string)viewer.Attribute("ShowValueBox"), Is.EqualTo("true"));
        Assert.That(Targets(patch, viewer), Is.Empty);
    }

    private static XElement InputToPad(XElement patch, XElement pad)
    {
        var from = patch.Elements("Link").Select(w => w.Attribute("Ids").Value.Split(','))
            .Single(w => w.Last() == pad.Attribute("Id").Value).First();
        return patch.Descendants().Single(n => (string)n.Attribute("Id") == from);
    }

    private static string[] Targets(XElement patch, XElement source) =>
        patch.Elements("Link").Select(w => w.Attribute("Ids").Value.Split(','))
            .Where(w => w.First() == source.Attribute("Id").Value).Select(w => w.Last()).ToArray();

    [TestCase("Compute System/Examples", "FuseLineMotion", 0f, 24f)]
    [TestCase("Particles/Simulation", "FuseParticleMotion", 0f, 24f)]
    [TestCase("Particles/Simulation", "FuseOceanCurrent", 0.5f, 10f)]
    [TestCase("Particles/Simulation", "FuseLandMask", 0f, 0f)]
    public void PreviewFiltersPreserveVectorSignsAndShowMaskCoverage(string folder, string name, float zero, float gain)
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../help", folder, "shaders", name + "_TextureFX.sdsl");
        var source = File.ReadAllText(path);
        Stride.Shaders.Parser.StrideShaderParser.Parse(source, Path.GetFileName(path));
        var shader = source[source.IndexOf("float4 Filter")..source.LastIndexOf("};")] + """
            StructuredBuffer<float4> src : register(t0);
            RWStructuredBuffer<float4> dest : register(u0);
            [numthreads(5,1,1)]
            void main(uint3 id : SV_DispatchThreadID)
            {
                dest[id.x] = Filter(src[id.x]);
            }
            """;
        const float delta = 0.01f;
        float[] input = [
            zero, zero, 0, 0, zero + delta, zero, 0, 1, zero - delta, zero, 0, 0.5f,
            zero, zero + delta, 0, 0, zero, zero - delta, 0, 1
        ];
        var result = ShaderTestRunner.RunFloat4(shader, 5, input);
        for (int i = 0; i < input.Length; i += 4)
        {
            for (int c = 0; c < 3; c++)
            {
                float expected = gain == 0 ? input[i + 3] :
                    c == 2 ? 0.5f : 0.5f + 0.5f * System.MathF.Tanh((input[i + c] - zero) * gain);
                Assert.That(result[i + c], Is.EqualTo(expected).Within(1e-5f));
            }
            Assert.That(result[i + 3], Is.EqualTo(1f));
        }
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
    public void CylinderProjectsAnglesIntoThePerspectiveAtlasWithAtLeastThreeViews()
    {
        var patch = Patch("Rendering/Projection/Reference CylindricalSliceRenderer");
        var nodes = patch.Element("Canvas").Elements("Node").ToArray();
        XElement Source(XElement node, string pin, string expected)
        {
            var value = Input(patch, node, pin);
            // Named intermediate values are pads on the wire.
            if (value.Name == "Pad")
            {
                var link = patch.Elements("Link").Select(l => ((string)l.Attribute("Ids")).Split(','))
                    .Single(pair => pair.Last() == (string)value.Attribute("Id"));
                value = patch.Descendants("Pin").Single(p => (string)p.Attribute("Id") == link.First());
            }
            Assert.That(Call(value.Parent), Is.EqualTo(expected), pin);
            return value.Parent;
        }

        var sample = nodes.Single(n => Call(n) == "SampleLevel");
        var uv = Source(sample, "Texture Coords", "x+y (join)");
        Assert.That((string)Input(patch, uv, "y").Attribute("Name"), Is.EqualTo("y"));
        var wrap = Source(uv, "x", "Frac");
        var atlas = Source(wrap, "Input", "/");
        var views = Source(atlas, "Input 2", "ToFloat32");
        var minimum = Source(views, "Input", "Max");
        Assert.That((string)minimum.Elements("Pin").Single(p => (string)p.Attribute("Name") == "Input 2")
            .Attribute("DefaultValue"), Is.EqualTo("3"));
        var repeat = nodes.Single(n => Call(n) == "Repeat");
        var camera = repeat.Descendants("Node").Single(n => Call(n) == "CreateCylindricalSliceMatrix2");
        Assert.That(Input(patch, repeat, "Iteration Count").Parent, Is.SameAs(minimum));
        Assert.That(Input(patch, camera, "Number Of Cameras").Parent, Is.SameAs(minimum));

        var offset = Source(atlas, "Input", "+");
        Source(offset, "Input", "Floor");
        var local = Source(offset, "Input 2", "MinusOneOneToZeroOne");
        var ratio = Source(local, "Input", "/");
        var angle = Source(Source(ratio, "Input", "Tan"), "Input", "Lerp");
        var half = Source(ratio, "Input 2", "Tan");
        Assert.That(Input(patch, angle, "Input2"), Is.SameAs(Input(patch, half, "Input")));
        var negative = Source(angle, "Input1", "- (Negate)");
        Assert.That(Input(patch, negative, "Input"), Is.SameAs(Input(patch, half, "Input")));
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
        Assert.That(Call(Input(patch, draw, "Depth Stencil State").Parent), Is.EqualTo("None"));
        var stage = draw.Elements("Pin").Single(p => (string)p.Attribute("Name") == "Render Stage");
        Assert.That((string)stage.Attribute("DefaultValue"), Is.EqualTo("Transparent"));
    }
}
