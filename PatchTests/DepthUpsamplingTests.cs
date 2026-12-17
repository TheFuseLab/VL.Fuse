using System.IO;
using System.Linq;
using System.Xml.Linq;
using NUnit.Framework;

namespace PatchTests;

[TestFixture]
public class DepthUpsamplingTests
{
    private XElement graph;
    private XElement update;

    [SetUp]
    public void ReadPostProcess()
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../vl/Fuse.Draw.vl");
        graph = XDocument.Load(path).Descendants("Node")
            .Single(n => (string)n.Attribute("Name") == "DepthBasedPostProcess");
        update = graph.Element("Patch").Elements("Patch").Single(p => (string)p.Attribute("Name") == "Update");
    }

    private static XElement Pin(XElement n, string name) =>
        n.Elements("Pin").Single(p => (string)p.Attribute("Name") == name);

    private static bool IsNode(XElement n, string type) =>
        n.Elements().SelectMany(e => e.Elements("Choice")).Any(c => (string)c.Attribute("Name") == type);

    private XElement Node(string type) => graph.Descendants("Node").Single(n => IsNode(n, type));

    // An If output receives the active result and a feedback link from its default input.
    private XElement Source(XElement target, bool fallback = false)
    {
        var link = graph.Descendants("Link").Single(l =>
            ((string)l.Attribute("Ids")).Split(',')[^1] == (string)target.Attribute("Id")
            && ((bool?)l.Attribute("IsFeedback") ?? false) == fallback);
        var id = ((string)link.Attribute("Ids")).Split(',')[0];
        var source = graph.Descendants().Single(e => (string)e.Attribute("Id") == id);
        return source.Name == "ControlPoint" && (string)source.Attribute("Alignment") != "Bottom"
            ? Source(source) : source;
    }

    private XElement Source(XElement node, string input, string type, string output = "Output")
    {
        var pin = Source(Pin(node, input));
        Assert.That((string)pin.Attribute("Name"), Is.EqualTo(output));
        Assert.That(IsNode(pin.Parent, type), Is.True, $"Expected {type} feeding {input}");
        return pin.Parent;
    }

    private XElement Composite => Source(Pin(Node("RenderTexture (Fuse)"), "Input"));

    private XElement VolumeTarget => graph.Descendants("Node").Single(n =>
        IsNode(n, "RenderTexture") && Source(Pin(n, "Input")) == Pin(update, "Renderer"));

    [Test]
    public void DisabledPassUsesTheSceneWithoutUpdatingTheVolume()
    {
        var gate = Composite.Parent;
        Assert.That(IsNode(gate, "If"), Is.True);
        var enabled = Source(Pin(gate, "Condition"));
        var writer = graph.Descendants("Pad").Single(p =>
            (string)p.Attribute("SlotId") == (string)enabled.Attribute("SlotId") &&
            graph.Descendants("Link").Any(l => ((string)l.Attribute("Ids")).EndsWith("," + p.Attribute("Id").Value)));
        Assert.That(Source(writer), Is.SameAs(Pin(update, "Enabled")));
        var background = Source(Composite, fallback: true);
        var scene = Source(background.Parent, "Texture", "TextureIn (Fuse)");
        Assert.That(Source(Pin(scene, "Texture")), Is.SameAs(Pin(update, "Forward Pass Color")));
        Assert.That(background.Ancestors(), Does.Not.Contain(gate));
        Assert.That(Node("DepthBasedUpsampling").Ancestors(), Does.Contain(gate));
        Assert.That(VolumeTarget.Ancestors(), Does.Contain(gate));
    }

    [Test]
    public void FullSizeSkipsOnlyUpsamplingAndAlwaysUsesTheSceneResolution()
    {
        var sum = Source(Composite).Parent;
        var sample = Source(sum, "Input", "SampleLevel");
        var foreground = Source(sample, "Texture", "TextureIn (Fuse)");
        var selection = Source(Pin(foreground, "Texture"));
        var test = Source(selection.Parent, "Condition", "!=", "Result");
        Assert.That(Source(Pin(test, "Input")), Is.SameAs(Pin(update, "Down Sample Factor")));
        Assert.That((float)Pin(test, "Input 2").Attribute("DefaultValue"), Is.EqualTo(1));
        Assert.That(Source(selection, fallback: true), Is.SameAs(Pin(VolumeTarget, "Color")));
        var upsample = Node("DepthBasedUpsampling");
        Assert.That(Source(selection), Is.SameAs(Pin(upsample, "Texture")));
        var low = Source(upsample, "Raymarching Low Res", "TextureIn (Fuse)");
        Assert.That(Source(Pin(low, "Texture")), Is.SameAs(Pin(VolumeTarget, "Color")));
        var sizes = Node("GetResolutions");
        Assert.That(Source(Pin(sizes, "Scene Texture")), Is.SameAs(Pin(update, "Forward Pass Color")));
        Assert.That(Source(Pin(sizes, "Volume Render Size Factor")), Is.SameAs(Pin(update, "Down Sample Factor")));
        Assert.That(Source(Pin(VolumeTarget, "Size")), Is.SameAs(Pin(sizes, "Volume resolution")));
        Assert.That(Source(Pin(Node("RenderTexture (Fuse)"), "Size")), Is.SameAs(Pin(sizes, "Scene resolution")));
        Assert.That(sizes.Ancestors(), Does.Not.Contain(Composite.Parent));
    }

    [Test]
    public void SceneEntityDisplaysTheSameTextureWithoutDrawingTheVolumeTwice()
    {
        var target = Node("RenderTexture (Fuse)");
        var output = Source(Pin(update, "Output"));
        var entity = Source(output).Parent;
        Assert.That(IsNode(entity, "RenderEntity"), Is.True);
        var quad = Source(entity, "Input", "FullscreenQuadRenderer");
        Assert.That(Source(Pin(quad, "Texture")), Is.SameAs(Pin(target, "Texture")));
        Assert.That(Source(Pin(update, "Texture")), Is.SameAs(Pin(target, "Texture")));
        Assert.That(Source(Pin(update, "Layer")), Is.SameAs(Pin(target, "Layer")));
        Assert.That(Source(Pin(target, "Auto Render")), Is.SameAs(Pin(update, "Auto Render")));
        var combined = Source(output.Parent, "Condition", "NOT");
        Assert.That(Source(Pin(combined, "Input")), Is.SameAs(Pin(update, "Use Only Raymarching Entity")));
    }

    [Test]
    public void StandaloneEntitySelectsTheDirectRendererOnlyAtFullSizeWhenEnabled()
    {
        var gate = Source(Pin(update, "Raymarching Entity"));
        Assert.That(gate.Parent, Is.SameAs(Composite.Parent));
        var selection = Source(gate);
        Assert.That(selection.Parent, Is.SameAs(Node("DepthBasedUpsampling").Ancestors("Node").First()));
        var reduced = Source(selection).Parent;
        var quad = Source(reduced, "Input", "FullscreenQuadRenderer");
        Assert.That(Source(Pin(quad, "Texture")), Is.SameAs(Pin(Node("DepthBasedUpsampling"), "Texture")));
        var direct = Source(gate, fallback: true);
        Assert.That(Source(selection, fallback: true), Is.SameAs(direct));
        Assert.That(Source(Pin(direct.Parent, "Input")), Is.SameAs(Pin(update, "Renderer")));
        var condition = Source(direct.Parent, "Enabled", "AND");
        var enabled = Source(Pin(gate.Parent, "Condition")).Attribute("SlotId").Value;
        Assert.That((string)Source(Pin(condition, "Input")).Attribute("SlotId"), Is.EqualTo(enabled));
        var fullSize = Source(condition, "Input 2", "=", "Result");
        Assert.That(Source(Pin(fullSize, "Input")), Is.SameAs(Pin(update, "Down Sample Factor")));
        Assert.That((float)Pin(fullSize, "Input 2").Attribute("DefaultValue"), Is.EqualTo(1));
    }

    [Test]
    public void CompositesBothRgbaSamplesWithoutReplacingAlpha()
    {
        // Premultiplied source-over must operate on all four channels.
        var sum = Source(Composite).Parent;
        Assert.That(IsNode(sum, "+"), Is.True);
        var foreground = Source(sum, "Input", "SampleLevel");
        var scale = Source(sum, "Input 2", "* (Scalar)");
        var background = Source(scale, "Input", "SampleLevel");
        var inverse = Source(scale, "Scalar", "OneMinus");
        var split = Source(inverse, "Input", "xyz-w (split)", "w");
        Assert.That(Source(split, "value", "SampleLevel"), Is.SameAs(foreground));
        Assert.That(background, Is.Not.SameAs(foreground));
        Assert.That(Pin(background, "Output"), Is.SameAs(Source(Composite, fallback: true)));
    }

    [Test]
    public void ComparesCameraSpaceDistancesAcrossDepthEdges()
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../vl/shaders/FuseCommonDraw.sdsl");
        var source = File.ReadAllText(path);
        var shader = source[source.IndexOf("float4 UpsampleViewDepth")..source.IndexOf("float4 FetchLowResDepths")]
            + source[source.IndexOf("void UpdateNearestSample")..source.IndexOf("float4 LowResUpsample")] + @"
            RWStructuredBuffer<float4> outputValues : register(u0);
            [numthreads(1,1,1)]
            void main()
            {
                // Both cameras cover distances 2 through 10. At 5 the closer sample is 2,
                // even though its device depth is farther away than the sample at 10.
                float4x4 p = float4x4(1,0,0,0, 0,1,0,0, 0,0,-1.25,-1, 0,0,-2.5,0);
                float4 z = UpsampleViewDepth(float4(0,0.625,0.75,1), p);
                outputValues[0] = z;
                float dist = 1.e8f;
                float2 uv = 0;
                UpdateNearestSample(dist, uv, z.w, float2(1,0), z.z);
                UpdateNearestSample(dist, uv, z.x, float2(0,1), z.z);
                p._33 = -1;
                p._43 = -0.5;
                float sky = UpsampleViewDepth(1, p).x;
                outputValues[1] = float4(uv, dist, sky < 1.e30f && sky > 1.e8f ? 1 : 0);
                p._33 = -0.125;
                p._34 = 0;
                p._43 = -0.25;
                p._44 = 1;
                outputValues[2] = UpsampleViewDepth(float4(0,0.25,0.375,1), p);
            }";
        float[] expected = [2,4,5,10, 0,1,3,1, 2,4,5,10];
        Assert.That(ShaderTestRunner.RunFloat4(shader, 3), Is.EqualTo(expected).Within(1e-5f));
    }
}
