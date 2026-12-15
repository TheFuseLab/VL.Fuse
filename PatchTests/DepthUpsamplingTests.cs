using System.IO;
using System.Linq;
using System.Xml.Linq;
using NUnit.Framework;

namespace PatchTests;

[TestFixture]
public class DepthUpsamplingTests
{
    [Test]
    public void CompositesBothRgbaSamplesWithoutReplacingAlpha()
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../vl/Fuse.Draw.vl");
        var graph = XDocument.Load(path).Descendants("Node")
            .Single(n => (string)n.Attribute("Name") == "DepthBasedPostProcess");
        var pins = graph.Descendants("Pin").ToDictionary(p => (string)p.Attribute("Id"));
        var links = graph.Descendants("Link").Select(l => ((string)l.Attribute("Ids")).Split(',')).ToArray();

        bool IsNode(XElement n, string type) =>
            n.Elements().SelectMany(e => e.Elements("Choice")).Any(c => (string)c.Attribute("Name") == type);

        XElement Source(XElement node, string input, string type, string output = "Output")
        {
            var id = (string)node.Elements("Pin").Single(p => (string)p.Attribute("Name") == input).Attribute("Id");
            var pin = pins[links.Single(l => l[^1] == id)[0]];
            Assert.That((string)pin.Attribute("Name"), Is.EqualTo(output));
            Assert.That(IsNode(pin.Parent, type), Is.True, $"Expected {type} feeding {input}");
            return pin.Parent;
        }

        // Premultiplied source-over must operate on all four channels.
        var target = graph.Descendants("Node").Single(n => IsNode(n, "RenderTexture (Fuse)"));
        var sum = Source(target, "Input", "+");
        var foreground = Source(sum, "Input", "SampleLevel");
        var scale = Source(sum, "Input 2", "* (Scalar)");
        var background = Source(scale, "Input", "SampleLevel");
        var inverse = Source(scale, "Scalar", "OneMinus");
        var split = Source(inverse, "Input", "xyz-w (split)", "w");
        Assert.That(Source(split, "value", "SampleLevel"), Is.SameAs(foreground));
        Assert.That(background, Is.Not.SameAs(foreground));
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
