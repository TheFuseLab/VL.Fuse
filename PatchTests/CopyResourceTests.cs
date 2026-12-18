using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using NUnit.Framework;

namespace PatchTests;

[TestFixture]
public class CopyResourceTests
{
    private XElement patch;
    private Dictionary<string, XElement> inputs;
    private Dictionary<string, XElement> feedback;

    [OneTimeSetUp]
    public void LoadCopyGraph()
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../vl/Fuse.Compute.vl");
        var doc = XDocument.Load(path);
        patch = doc.Descendants("Node")
            .Single(n => (string)n.Attribute("Name") == "CopyResource (Buffer)").Element("Patch");
        var dispatcher = doc.Descendants("Node").Single(n => (string)n.Attribute("Name") == "OffsetDispatcher");
        var update = dispatcher.Element("Patch").Elements("Patch").Single(q => (string)q.Attribute("Name") == "Update");
        Assert.That((string)Pin(update, "Dispatch Count").Attribute("DefaultValue"), Is.EqualTo("1"),
            "The remaining capacity assumes a unit stride.");
        var elements = patch.Descendants().Where(n => n.Attribute("Id") != null).ToDictionary(Id);
        inputs = new();
        feedback = new();
        foreach (var link in patch.Elements("Link"))
        {
            var ids = ((string)link.Attribute("Ids")).Split(',');
            var map = (bool?)link.Attribute("IsFeedback") == true ? feedback : inputs;
            map.Add(ids[^1], elements[ids[0]]);
        }
    }

    private static string Id(XElement item) => (string)item.Attribute("Id");
    private static string Name(XElement node) => (string)node
        .Element(XName.Get("NodeReference", "property"))?.Elements("Choice").Last().Attribute("Name");
    private XElement Node(string name) => patch.Descendants("Node").Single(n => Name(n) == name);
    private static XElement Pin(XElement node, string name) =>
        node.Elements("Pin").Single(p => (string)p.Attribute("Name") == name);

    // Evaluate the saved VL arithmetic, including the default branch of the Copy Count region.
    // Resource handles stand for their logical lengths. No out-of-range dispatch is submitted.
    private int Evaluate(XElement pin, int source, int target, int offset, int count, bool enabled = true,
        XElement samplePin = null, int sample = 0)
    {
        int Read(XElement q)
        {
            if (q == samplePin) return sample;
            if (q.Name == "Pad")
            {
                if (q.Attribute("SlotId") is { } slot)
                {
                    var writer = patch.Descendants("Pad").Single(p =>
                        (string)p.Attribute("SlotId") == slot.Value && inputs.ContainsKey(Id(p)));
                    return Read(inputs[Id(writer)]);
                }
                return int.Parse((string)q.Attribute("Value"));
            }
            var node = q.Parent;
            int Input(string name = "Input") => Read(Pin(node, name));
            if (feedback.TryGetValue(Id(q), out var fallback) && Input("Condition") == 0)
                return inputs.ContainsKey(Id(fallback)) ? Read(fallback) : 0;
            if (inputs.TryGetValue(Id(q), out var output)) return Read(output);
            if (node.Name == "Patch")
                return (string)q.Attribute("Name") switch
                {
                    "Source Resource" => source,
                    "Target Resource" => target,
                    "Offset" => offset,
                    "Copy Count" => count,
                    "Enabled" => enabled ? 1 : 0,
                    var name => throw new InvalidDataException(name)
                };
            if (q.Attribute("DefaultValue") is { } value) return int.Parse(value.Value);
            return Name(node) switch
            {
                "IsAssigned" => 1,
                "GetComputeResource" or "CastAs" or "GetElementCount" or "GPUIn" => Input(),
                "Clamp" => Math.Clamp(Input(), Input("Min"), Input("Max")),
                "Min" => Math.Min(Input(), Input("Input 2")),
                "Max" => Math.Max(Input(), Input("Input 2")),
                "-" => checked(Input() - Input("Input 2")),
                ">" => Input() > Input("Input 2") ? 1 : 0,
                ">=" => Input() >= Input("Input 2") ? 1 : 0,
                "AND" => Input() & Input("Input 2"),
                "Switch (Boolean)" => Input("Condition") == 0 ? Input() : Input("Input 2"),
                _ => throw new InvalidDataException(q.ToString())
            };
        }
        return Read(pin);
    }

    [TestCase(2000, 20000, 18000, 0, 2000)]
    [TestCase(2000, 20000, 20000, 0, 0)]
    [TestCase(2000, 19999, 18000, 0, 1999)]
    [TestCase(4, 8, 7, 0, 1)]
    [TestCase(4, 8, 9, 0, 0)]
    [TestCase(4, 8, -1, 0, 0)]
    [TestCase(4, 8, int.MinValue, 0, 0)]
    [TestCase(4, 8, int.MaxValue, 0, 0)]
    [TestCase(0, 8, 0, 5, 0)]
    [TestCase(0, 8, 0, 0, 0)]
    [TestCase(8, 0, 0, 3, 0)]
    [TestCase(1, 1, 0, 0, 1)]
    [TestCase(8, 8, 0, -1, 0)]
    [TestCase(8, 8, 0, 3, 3)]
    [TestCase(1, 8, 0, 7, 7)]
    [TestCase(1, 8, 6, 7, 2)]
    [TestCase(8, int.MaxValue, int.MaxValue - 1, int.MaxValue, 1)]
    public void OnlyDispatchLanesThatFit(int source, int target, int offset, int count, int expected)
    {
        var dispatcher = Node("OffsetDispatcher");
        var stage = Node("ComputeStage");
        Assert.That(inputs[Id(Pin(stage, "Index Provider"))].Parent, Is.SameAs(dispatcher));
        Assert.That(inputs.ContainsKey(Id(Pin(dispatcher, "Dispatch Count"))), Is.False);
        Assert.That(Evaluate(Pin(dispatcher, "Offset"), source, target, offset, count), Is.EqualTo(offset));
        Assert.That(Evaluate(Pin(dispatcher, "Element Count"), source, target, offset, count), Is.EqualTo(expected));
        var active = Pin(stage, "Enabled");
        Assert.That(Evaluate(active, source, target, offset, count), Is.EqualTo(expected > 0 ? 1 : 0));
        Assert.That(Evaluate(active, source, target, offset, count, false), Is.Zero);
    }

    [Test]
    public void DispatchIndexIsExactAcrossFloatPrecisionBoundary()
    {
        var root = Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../vl");
        var core = XDocument.Load(Path.Combine(root, "Fuse.Core.vl"));
        var index = core.Descendants("Node").Single(n => (string)n.Attribute("Name") == "DispatchThreadIdX");
        var cast = index.Descendants("Node").Single(n => Name(n) == "MixinFunction");
        Assert.That((string)Pin(cast, "Function Name").Attribute("DefaultValue"), Is.EqualTo("dispatchIndex"));
        var mixin = (string)Pin(cast, "Mixins").Attribute("DefaultValue");
        var source = File.ReadAllText(Path.Combine(root, "shaders", mixin + ".sdsl"));
        var start = source.IndexOf("int dispatchIndex(", StringComparison.Ordinal);
        var shader = source[start..(source.IndexOf('}', start) + 1)] + """
            StructuredBuffer<int> lanes : register(t0);
            RWStructuredBuffer<float4> result : register(u0);
            [numthreads(8, 1, 1)]
            void main(uint3 id : SV_DispatchThreadID)
            {
                int lane = lanes[id.x];
                int actual = dispatchIndex((uint)lane);
                result[id.x] = float4(actual - lane, actual < lane, actual > lane, 0);
            }
            """;
        int[] lanes = [0, 1, 511, 512, 16777215, 16777216, 16777217, 33553919];
        Assert.That(ShaderTestRunner.RunInt32Input(shader, lanes.Length, lanes), Is.All.Zero);
    }

    [TestCase(1, 1, 0)]
    [TestCase(7, -1, 0)]
    [TestCase(7, 3, 3)]
    [TestCase(7, 7, 6)]
    [TestCase(7, int.MaxValue, 6)]
    public void BoundBothRandomAndSequentialIndicesBeforeTheSourceRead(int length, int sample, int expected)
    {
        XElement Source(XElement node, string input) => inputs[Id(Pin(node, input))];
        var read = Node("GetObject");
        var clamp = Source(read, "Index").Parent;
        Assert.That(Name(clamp), Is.EqualTo("Clamp"));
        Assert.That((string)Pin(clamp, "Min").Attribute("DefaultValue"), Is.EqualTo("0"));
        var index = Source(clamp, "Input");
        Assert.That(Name(index.Parent), Is.EqualTo("If"));
        Assert.That((string)inputs[Id(Source(index.Parent, "Condition"))].Attribute("Name"), Is.EqualTo("Use Random Ids"));
        Assert.That(feedback.ContainsKey(Id(index)), Is.True);
        var max = Source(clamp, "Max").Parent;
        Assert.That(Name(max), Is.EqualTo("GPUIn"));
        var last = Evaluate(Pin(max, "Input"), length, 32, 0, 8);
        Assert.That(last, Is.EqualTo(length - 1));
        Assert.That(Evaluate(Pin(read, "Index"), length, 32, 0, 8, samplePin: index, sample: sample),
            Is.EqualTo(expected));
    }
}
