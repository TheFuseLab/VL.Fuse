using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using NUnit.Framework;

namespace PatchTests;

[TestFixture]
public class ConstrainTests
{
    private static string Source(string file) =>
        Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../vl", file);

    [Test]
    public void ConstrainRoutesEachModeToItsOwnBranch()
    {
        var core = XDocument.Load(Source("Fuse.Core.vl"));
        XElement Definition(string name) =>
            core.Descendants("Node").Single(n => (string)n.Attribute("Name") == name);

        var patch = Definition("Constrain").Element("Patch");
        var update = patch.Elements("Patch").Single(p => (string)p.Attribute("Name") == "Update");
        var elements = patch.Descendants().Where(e => e.Attribute("Id") != null)
            .ToDictionary(e => e.Attribute("Id").Value);
        var links = patch.Elements("Link").Select(l => l.Attribute("Ids").Value.Split(','))
            .ToDictionary(ids => ids[^1], ids => ids[0]);

        // Follow the wires through the cache boundary, independently of layout and IDs.
        XElement Driver(XElement node, string pin)
        {
            var target = node.Elements("Pin").Single(p => (string)p.Attribute("Name") == pin);
            do
            {
                target = elements[links[target.Attribute("Id").Value]];
            } while (target.Name == "ControlPoint");
            return target;
        }

        string Operation(XElement node) => (string)node.Element(XName.Get("NodeReference", "property"))?
            .Elements("Choice").LastOrDefault()?.Attribute("Name");

        XElement Argument(string name) => update.Elements("Pin").Single(p => (string)p.Attribute("Name") == name);

        var selector = patch.Descendants("Node").Single(n => Operation(n) == "Switch");
        Assert.That(Driver(selector, "Index"), Is.SameAs(Argument("Mode")));
        Assert.That(Driver(selector, "Input"), Is.SameAs(Argument("Input")));
        Assert.That(Operation(Driver(selector, "Input 2").Parent), Is.EqualTo("Clamp"));
        Assert.That(Operation(Driver(selector, "Input 3").Parent), Is.EqualTo("Wrap"));

        var mirror = Driver(selector, "Input 4").Parent;
        Assert.That(Operation(mirror), Is.EqualTo("Map"));
        Assert.That((string)Driver(mirror, "Constrain").Attribute("Value"), Is.EqualTo("Mirror"));
        Assert.That(Driver(mirror, "Input"), Is.SameAs(Driver(selector, "Input")));
        foreach (var side in new[] { "Input", "Output" })
        {
            Assert.That(Driver(mirror, side + " Minimum"), Is.SameAs(Argument("Min")));
            Assert.That(Driver(mirror, side + " Maximum"), Is.SameAs(Argument("Max")));
        }
        Assert.That(Definition("Map").Descendants("Item").Select(item => item.Value),
            Is.EqualTo(new[] { "map", "mapClamp", "mapWrap", "mapMirror" }));
    }

    private static string MappingFunctions()
    {
        var source = File.ReadAllText(Source("shaders/math/FuseCoreMathMap.sdsl"));
        int start = source.IndexOf("float map(", StringComparison.Ordinal);
        int end = source.IndexOf("Easing Functions", start, StringComparison.Ordinal);
        return source[start..end] + Environment.NewLine;
    }

    [Test]
    public void MirrorReflectsAtBothBoundsAndRepeatsInBothDirections()
    {
        var shader = MappingFunctions() + """
            StructuredBuffer<float4> cases : register(t0);
            RWStructuredBuffer<float4> results : register(u0);
            [numthreads(1,1,1)]
            void main(uint3 id : SV_DispatchThreadID)
            {
                float4 p = cases[id.x];
                results[id.x] = float4(
                    mapMirror(p.x, p.y, p.z, p.y, p.z),
                    mapMirror(p.x, p.y, p.z, 7, -3),
                    0, 0);
            }
            """;
        // Start, end and reflection points recur at every whole interval.
        float[] phases = [-7, -4.25f, -3, -2, -1.25f, -1, -0.75f, -0.001f, 0,
            0.001f, 0.25f, 0.5f, 0.999f, 1, 1.001f, 1.25f, 2, 2.75f, 3, 4, 7.5f];
        (float min, float max)[] ranges =
            [(0, 1), (-2, 3), (-5, -2), (3, -2), (0, 1e-8f), (2, 2), (-0.27f, 0.62f), (-0.27f, 0.3f)];
        var inputs = (from r in ranges from t in phases
                      select (x: r.min == r.max ? t : r.min + t * (r.max - r.min), r.min, r.max)).ToArray();
        var data = inputs.SelectMany(p => new[] { p.x, p.min, p.max, 0f }).ToArray();
        var actual = ShaderTestRunner.RunFloat4(shader, inputs.Length, data, inputs.Length);
        for (int i = 0; i < inputs.Length; ++i)
        {
            var (x, min, max) = inputs[i];
            double normalized = min == max ? 0 : ((double)x - min) / ((double)max - min);
            double fraction = Math.Abs(normalized % 2);
            if (fraction > 1) fraction = 2 - fraction;
            string message = $"Input {x} in [{min}, {max}]";
            Assert.That(actual[4 * i], Is.EqualTo(min + fraction * (max - min)).Within(Math.Abs(max - min) * 1e-6), message);
            Assert.That(actual[4 * i + 1], Is.EqualTo(7 - 10 * fraction).Within(1e-5), message);
        }
    }

    [Test]
    public void MirrorHandlesZeroWidthPerComponent()
    {
        var shader = MappingFunctions() + """
            StructuredBuffer<float4> cases : register(t0);
            RWStructuredBuffer<float4> results : register(u0);
            [numthreads(1,1,1)]
            void main(uint3 id : SV_DispatchThreadID)
            {
                float4 p = cases[id.x];
                float4 lo = float4(-2, 1, 0, -4);
                float4 hi = float4(3, 1, 1, -1);
                results[0] = mapMirror(p, lo, hi, lo, hi);
                results[1] = float4(mapMirror(p.xy, lo.xy, hi.xy, lo.xy, hi.xy), 0, 0);
                results[2] = float4(mapMirror(p.yzw, lo.yzw, hi.yzw, lo.yzw, hi.yzw), 0);
            }
            """;
        var actual = ShaderTestRunner.RunFloat4(shader, 3, [-3, 42, 3, -0.5f]);
        float[] expected = [-1, 1, 1, -1.5f, -1, 1, 0, 0, 1, 1, -1.5f, 0];
        Assert.That(actual, Is.EqualTo(expected).Within(1e-6));
    }
}
