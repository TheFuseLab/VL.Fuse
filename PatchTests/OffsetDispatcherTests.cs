using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using NUnit.Framework;

namespace PatchTests;

[TestFixture]
public class OffsetDispatcherTests
{
    private static readonly string Root = Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../..");
    private static XElement Patch(string path, string name) =>
        XDocument.Load(Path.Combine(Root, path)).Descendants("Node")
            .Single(q => (string)q.Attribute("Name") == name).Element("Patch");
    private static string Id(XElement e) => (string)e.Attribute("Id");
    private static string Name(XElement e) => (string)e.Element(XName.Get("NodeReference", "property"))
        ?.Elements("Choice").Last().Attribute("Name");
    private static XElement Pin(XElement node, string key) =>
        node.Elements("Pin").Single(p => (string)p.Attribute("Name") == key);
    private static XElement Node(XElement patch, string name) =>
        patch.Element("Canvas").Elements("Node").Single(n => Name(n) == name);

    private static Dictionary<string, XElement> Inputs(XElement patch)
    {
        var items = patch.Descendants().Where(q => Id(q) != null).ToDictionary(Id);
        return patch.Elements("Link").Where(q => (bool?)q.Attribute("IsFeedback") != true)
            .Select(q => ((string)q.Attribute("Ids")).Split(','))
            .ToDictionary(ids => ids[^1], ids => items[ids[0]]);
    }

    [TestCase("OffsetDispatcher", "Offset,Dispatch Count,Element Count,Thread Group Size")]
    [TestCase("RandomDispatcher", "Constant Random,Element Count,Thread Group Size")]
    [TestCase("AppendBufferDispatcher", "Input,Element Count")]
    public void DispatcherProcessesKeepTheirVlInputs(string name, string expected)
    {
        var patch = Patch("vl/Fuse.Compute.vl", name);
        var update = patch.Elements("Patch").Single(q => (string)q.Attribute("Name") == "Update");
        Assert.That(update.Elements("Pin").Select(q => (string)q.Attribute("Name")), Is.EqualTo(expected.Split(',')));
    }

    [Test]
    public void OffsetGuardsTheLaneCountBeforeDispatch()
    {
        var patch = Patch("vl/Fuse.Compute.vl", "OffsetDispatcher");
        var inputs = Inputs(patch);
        var guard = Node(patch, "OffsetLaneCount");
        var info = Node(patch, "Buffer1DDispatchInfo");
        Assert.That(inputs[Id(Pin(info, "Element Count"))], Is.SameAs(Pin(guard, "Lane Count")));
        foreach (var key in new[] { "Element Count", "Offset", "Stride" })
        {
            var control = inputs[Id(Pin(guard, key))];
            Assert.That((string)inputs[Id(control)].Attribute("Name"), Is.EqualTo(key == "Stride" ? "Dispatch Count" : key));
        }
    }

    [Test]
    public void RandomUpdatesOnceAndSharesOneAddressForReadsAndWrites()
    {
        var patch = Patch("vl/Fuse.Compute.vl", "RandomDispatcher");
        var inputs = Inputs(patch);
        var update = patch.Elements("Patch").Single(q => (string)q.Attribute("Name") == "Update");
        var index = patch.Elements("Patch").Single(q => (string)q.Attribute("Name") == "Index");
        var constant = inputs[Id(Pin(Node(patch, "Random"), "Constant"))];
        Assert.That(inputs[Id(constant)], Is.SameAs(Pin(update, "Constant Random")));
        var write = patch.Elements("Link").Single(l => Id(l) == (string)update.Attribute("ParticipatingElements"));
        var target = ((string)write.Attribute("Ids")).Split(',').Last();
        var pad = patch.Descendants("Pad").Single(p => Id(p) == target);
        Assert.That(inputs[target].Parent, Is.SameAs(Node(patch, "x+y+z (join)(int)")));
        XElement Address(string pin) => inputs[Id(inputs[Id(Pin(index, pin))])];
        var read = Address("The Read Index");
        Assert.That(Address("The Write Index"), Is.SameAs(read));
        Assert.That((string)read.Attribute("SlotId"), Is.Not.Null.And.EqualTo((string)pad.Attribute("SlotId")));
    }

    [TestCase("Reference OctreePly")]
    [TestCase("Reference OctreePly BoxGrid")]
    public void FullBufferPassStartsAtZero(string example)
    {
        var patch = Patch($"help/IO/PLY/{example}.vl", "Application");
        var inputs = Inputs(patch);
        var dispatcher = Node(patch, "OffsetDispatcher");
        Assert.That(inputs.ContainsKey(Id(Pin(dispatcher, "Offset"))), Is.False);
        Assert.That((string)Pin(dispatcher, "Offset").Attribute("DefaultValue"), Is.EqualTo("0"));
        Assert.That(inputs.ContainsKey(Id(Pin(dispatcher, "Dispatch Count"))), Is.False);
        var count = inputs[Id(Pin(dispatcher, "Element Count"))];
        var stage = Node(patch, "ComputeStage (StructuredBuffer)");
        Assert.That(inputs[Id(Pin(stage, "Index Provider"))].Parent, Is.SameAs(dispatcher));
        var target = inputs[Id(Pin(stage, "Resource"))].Parent;
        Assert.That(inputs[Id(Pin(target, "Element Count"))], Is.SameAs(count));
        foreach (var cull in patch.Descendants("Node").Where(q => Name(q)?.StartsWith("OctreePlyCull") == true))
            Assert.That(inputs[Id(Pin(cull, "Max Count"))], Is.SameAs(count));
    }

    private XElement strip;
    private Dictionary<string, XElement> wires;

    [OneTimeSetUp]
    public void LoadEmitter()
    {
        strip = Patch("vl/Fuse.Particles.vl", "StripEmitter");
        wires = Inputs(strip);
    }

    [Test]
    public void ReadTheBoundResourceSizeOnEachUpdate()
    {
        XElement Source(XElement node, string key) => wires[Id(Pin(node, key))].Parent;
        var count = Node(strip, "GetElementCount");
        var handle = Source(count, "Input");
        Assert.That(Name(handle), Is.EqualTo("FrameDelay"), "Keep the resource reference, never a cached length.");
        var cast = wires[Id(handle.Elements("Pin").Single(p => (string)p.Attribute("Name") == "Value"
            && (string)p.Attribute("Kind") == "InputPin"))].Parent;
        Assert.That(Name(cast), Is.EqualTo("CastAs"));
        var lookup = Source(cast, "Input");
        Assert.That(Name(lookup), Is.EqualTo("GetResource"));
        var stage = Source(lookup, "Input");
        Assert.That(Source(stage, "Index Provider"), Is.SameAs(Node(strip, "OffsetDispatcher")));
    }

    [TestCase(true, false, false, true)]
    [TestCase(false, true, false, true)]
    [TestCase(false, false, true, true)]
    [TestCase(false, false, false, false)]
    public void RebuildIndicesAfterOneShotEmission(bool emit, bool resized, bool lengthChanged, bool rebuild)
    {
        var indices = Node(strip, "CreateStripIndices");
        var count = wires[Id(Pin(indices, "Index Count"))];
        var length = wires[Id(Pin(indices, "Strip Length"))];

        bool Value(XElement q)
        {
            if (wires.TryGetValue(Id(q), out var src)) return Value(src);
            var node = q.Parent;
            if (node.Name == "Patch" && (string)q.Attribute("Name") == "Enabled") return emit;
            if (Name(node) == "OR") return Value(Pin(node, "Input")) || Value(Pin(node, "Input 2"));
            if (Name(node) == "Changed" && (string)q.Attribute("Name") == "Result")
            {
                var watched = wires[Id(Pin(node, "Value"))];
                if (watched == count) return resized;
                if (watched == length) return lengthChanged;
            }
            throw new InvalidDataException(q.ToString());
        }

        Assert.That(Value(Pin(indices, "Enabled")), Is.EqualTo(rebuild));
        // Rebuilding topology must never emit a new particle on a disabled stage.
        Assert.That(Value(Pin(Node(strip, "ComputeStage"), "Enabled")), Is.EqualTo(emit));
    }

    [TestCase(3, 5, 14, 2)]
    [TestCase(3, 5, 15, 3)]
    [TestCase(3, 5, 20, 3)]
    [TestCase(3, 5, 4, 0)]
    [TestCase(3, 5, 0, 0)]
    [TestCase(3, 1, 2, 2)]
    [TestCase(1000, 500, 200000, 400)]
    [TestCase(1000, 500, 500000, 1000)]
    [TestCase(int.MinValue, 5, 15, 0)]
    [TestCase(3, int.MinValue, 15, 0)]
    [TestCase(3, 0, 15, 0)]
    [TestCase(int.MaxValue, int.MaxValue, int.MaxValue, 0)]
    [TestCase(int.MaxValue, 1, int.MaxValue, 536870911)]
    public void OnlyCompleteStripsFit(int strips, int length, int capacity, int expected)
    {
        var emitter = Node(strip, "OffsetDispatcher");
        var slots = strip.Element("Canvas").Elements("Pad").Where(q => q.Attribute("SlotId") != null)
            .ToLookup(q => (string)q.Attribute("SlotId"));
        var head = strip.Elements("Slot").Single(q => (string)q.Attribute("Name") == "index");
        int Read(XElement q)
        {
            if (q.Attribute("SlotId") is { } slot)
            {
                if (slot.Value == Id(head)) return 499; // Previous head after shortening a 500-point strip.
                return Read(wires[Id(slots[slot.Value].Single(p => wires.ContainsKey(Id(p))))]);
            }
            if (wires.TryGetValue(Id(q), out var src)) return Read(src);
            if ((q.Attribute("DefaultValue") ?? q.Attribute("Value")) is { } value) return int.Parse(value.Value);
            var node = q.Parent;
            int Input(string key = "Input") => Read(Pin(node, key));
            if (node.Name == "Patch")
                return (string)q.Attribute("Name") switch
                {
                    "Strips" => strips,
                    "Strip Length" => length,
                    _ => throw new InvalidDataException(q.ToString())
                };
            return Name(node) switch
            {
                "GetElementCount" => capacity,
                "Min" => Math.Min(Input(), Input("Input 2")),
                "Max" => Math.Max(Input(), Input("Input 2")),
                "DIV" => Input() / Input("Input 2"),
                "MOD" => Input() % Input("Input 2"),
                "*" => checked(Input() * Input("Input 2")),
                ">" => Input() > Input("Input 2") ? 1 : 0,
                "Switch (Boolean)" => Input("Condition") == 0 ? Input() : Input("Input 2"),
                _ => throw new InvalidDataException(q.ToString())
            };
        }

        int count = Read(Pin(emitter, "Element Count"));
        int stride = Read(Pin(emitter, "Dispatch Count"));
        int offset = Read(Pin(emitter, "Offset"));
        Assert.That(count, Is.EqualTo(expected));
        Assert.That(stride, Is.EqualTo(Math.Max(1, length)));
        Assert.That(offset, Is.InRange(0, stride - 1));
        if (count > 0) Assert.That(checked((count - 1) * stride + offset), Is.LessThan(capacity));
        int points = checked(count * stride);
        Assert.That(Read(Pin(Node(strip, "SetStripInfo"), "Element Count")), Is.EqualTo(points));
        var tangents = strip.Descendants("Node").Single(n => Name(n) == "SetTangents");
        Assert.That(Read(Pin(tangents, "Element Count")), Is.EqualTo(points));
        Assert.That(Read(Pin(Node(strip, "CreateStripIndices"), "Index Count")), Is.EqualTo(checked(points * 2)));
        Assert.That(Read(Pin(Node(strip, "Indices"), "Count")), Is.EqualTo(checked(points * 2)));
    }
}
