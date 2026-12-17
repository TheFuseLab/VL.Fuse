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

    [TestCase("Constrain", "Mirror")]
    [TestCase("Wrap", "Wrap")]
    public void RangeModesUseMapWithMatchingBounds(string process, string mode)
    {
        var core = XDocument.Load(Source("Fuse.Core.vl"));
        XElement Definition(string name) =>
            core.Descendants("Node").Single(n => (string)n.Attribute("Name") == name);

        var patch = Definition(process).Element("Patch");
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

        var output = Driver(update, "Output").Parent;
        if (process == "Constrain")
        {
            Assert.That(Operation(output), Is.EqualTo("Switch"));
            Assert.That(Driver(output, "Index"), Is.SameAs(Argument("Mode")));
            Assert.That(Driver(output, "Input"), Is.SameAs(Argument("Input")));
            Assert.That(Operation(Driver(output, "Input 2").Parent), Is.EqualTo("Clamp"));
            var wrap = Driver(output, "Input 3").Parent;
            Assert.That(Operation(wrap), Is.EqualTo("Wrap"));
            foreach (var pin in new[] { "Input", "Min", "Max" })
                Assert.That(Driver(wrap, pin), Is.SameAs(Argument(pin)));
            output = Driver(output, "Input 4").Parent;
        }

        Assert.That(Operation(output), Is.EqualTo("Map"));
        Assert.That((string)Driver(output, "Constrain").Attribute("Value"), Is.EqualTo(mode));
        Assert.That(Driver(output, "Input"), Is.SameAs(Argument("Input")));
        foreach (var side in new[] { "Input", "Output" })
        {
            Assert.That(Driver(output, side + " Minimum"), Is.SameAs(Argument("Min")));
            Assert.That(Driver(output, side + " Maximum"), Is.SameAs(Argument("Max")));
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

    private static void CheckScalarMapping(string function, (float x, float min, float max)[] inputs,
        Func<double, double> reference)
    {
        var shader = MappingFunctions() + $$"""
            StructuredBuffer<float4> cases : register(t0);
            RWStructuredBuffer<float4> results : register(u0);
            [numthreads(1,1,1)]
            void main(uint3 id : SV_DispatchThreadID)
            {
                float4 p = cases[id.x];
                results[id.x] = float4(
                    {{function}}(p.x, p.y, p.z, p.y, p.z),
                    {{function}}(p.x, p.y, p.z, 7, -3),
                    0, 0);
            }
            """;
        var data = inputs.SelectMany(p => new[] { p.x, p.min, p.max, 0f }).ToArray();
        var actual = ShaderTestRunner.RunFloat4(shader, inputs.Length, data, inputs.Length);
        for (int i = 0; i < inputs.Length; ++i)
        {
            var (x, min, max) = inputs[i];
            double normalized = min == max ? 0 : ((double)x - min) / ((double)max - min);
            double fraction = reference(normalized);
            string message = $"Input {x} in [{min}, {max}]";
            Assert.That(actual[4 * i], Is.EqualTo(min + fraction * (max - min)).Within(Math.Abs(max - min) * 1e-6), message);
            Assert.That(actual[4 * i + 1], Is.EqualTo(7 - 10 * fraction).Within(1e-5), message);
        }
    }

    [Test]
    public void MirrorReflectsAtBothBoundsAndRepeatsInBothDirections()
    {
        // Start, end and reflection points recur at every whole interval.
        float[] phases = [-7, -4.25f, -3, -2, -1.25f, -1, -0.75f, -0.001f, 0,
            0.001f, 0.25f, 0.5f, 0.999f, 1, 1.001f, 1.25f, 2, 2.75f, 3, 4, 7.5f];
        (float min, float max)[] ranges =
            [(0, 1), (-2, 3), (-5, -2), (3, -2), (0, 1e-8f), (2, 2), (-0.27f, 0.62f), (-0.27f, 0.3f)];
        var inputs = (from r in ranges from t in phases
                      select (x: r.min == r.max ? t : r.min + t * (r.max - r.min), r.min, r.max)).ToArray();
        CheckScalarMapping("mapMirror", inputs, normalized =>
        {
            double fraction = Math.Abs(normalized % 2);
            return fraction > 1 ? 2 - fraction : fraction;
        });
    }

    [Test]
    public void WrapReturnsTheLowerBoundForCollapsedRangesAndRepeatsAcrossZero()
    {
        float[] phases = [-4.25f, -1.25f, -0.75f, -0.001f, 0, 0.001f,
            0.25f, 0.5f, 0.999f, 1, 1.001f, 1.25f, 2.75f, 7.5f];
        (float min, float max)[] ranges =
            [(0.3f, 0.3f), (0, 0), (-2, -2), (0, 1), (-2, 3), (3, -2), (0, 1e-8f),
             (-0.27f, 0.62f), (-0.27f, 0.3f), (-0.15f, 0.15f)];
        // Use the exact bounds at the discontinuities, even for decimal ranges.
        var inputs = (from r in ranges
                      from t in phases
                      let x = t switch
                      {
                          0 => r.min,
                          1 => r.max,
                          _ when r.min == r.max => t,
                          _ => r.min + t * (r.max - r.min)
                      }
                      select (x, r.min, r.max)).Concat(new (float x, float min, float max)[]
                      {
                          (-7, 0, 1), (-2, 0, 1), (2, 0, 1), (-12, -2, 3), (13, -2, 3)
                      }).ToArray();
        CheckScalarMapping("mapWrap", inputs, normalized => normalized - Math.Floor(normalized));
    }

    [TestCase("mapMirror")]
    [TestCase("mapWrap")]
    public void RangeModesHandleZeroWidthPerComponent(string function)
    {
        var shader = MappingFunctions() + $$"""
            StructuredBuffer<float4> cases : register(t0);
            RWStructuredBuffer<float4> results : register(u0);
            [numthreads(1,1,1)]
            void main(uint3 id : SV_DispatchThreadID)
            {
                float4 p = cases[id.x];
                float4 lo = float4(-2, 1, 0, -4);
                float4 hi = float4(3, 1, 1, -1);
                results[0] = {{function}}(p, lo, hi, lo, hi);
                results[1] = float4({{function}}(p.xy, lo.xy, hi.xy, lo.xy, hi.xy), 0, 0);
                results[2] = float4({{function}}(p.yzw, lo.yzw, hi.yzw, lo.yzw, hi.yzw), 0);
            }
            """;
        var actual = ShaderTestRunner.RunFloat4(shader, 3, [-3, 42, 3, -0.5f]);
        float[] expected = function == "mapMirror"
            ? [-1, 1, 1, -1.5f, -1, 1, 0, 0, 1, 1, -1.5f, 0]
            : [2, 1, 0, -3.5f, 2, 1, 0, 0, 1, 0, -3.5f, 0];
        Assert.That(actual, Is.EqualTo(expected).Within(1e-6));
    }
}
