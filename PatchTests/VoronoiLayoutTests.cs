using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using NUnit.Framework;

namespace PatchTests;

[TestFixture]
public class VoronoiLayoutTests
{
    private XElement patch;
    private Dictionary<string, XElement> sources;
    private static string Id(XElement item) => (string)item.Attribute("Id");
    private static string Name(XElement node) => (string)node.Element(XName.Get("NodeReference", "property"))
        ?.Elements("Choice").Last().Attribute("Name");
    private static XElement Pin(XElement node, string name) =>
        node.Elements("Pin").Single(pin => (string)pin.Attribute("Name") == name);
    private IEnumerable<XElement> Nodes(string name) =>
        patch.Element("Canvas").Elements("Node").Where(node => Name(node) == name);
    private XElement Input(XElement node, string pin) => Source(Pin(node, pin));

    [OneTimeSetUp]
    public void ReadLayout()
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../vl/Fuse.Compute.vl");
        patch = XDocument.Load(path).Descendants("Node")
            .Single(q => (string)q.Attribute("Name") == "VoronoiTracking").Element("Patch");
        var items = patch.Descendants().Where(q => Id(q) != null).ToDictionary(Id);
        sources = patch.Elements("Link").Select(q => ((string)q.Attribute("Ids")).Split(','))
            .ToDictionary(ids => ids[^1], ids => items[ids[0]]);
        // Follow reads of shared slots back to the single writer.
        foreach (var slot in patch.Element("Canvas").Elements("Pad").Where(q => q.Attribute("SlotId") != null)
                     .GroupBy(q => (string)q.Attribute("SlotId")))
        {
            var writer = slot.Single(q => sources.ContainsKey(Id(q)));
            foreach (var read in slot.Where(q => q != writer)) sources.Add(Id(read), writer);
        }
    }

    private XElement Source(XElement value)
    {
        while (sources.TryGetValue(Id(value), out var next)) value = next;
        return value;
    }

    [TestCase(int.MinValue, 0, 1)]
    [TestCase(-1, 2000, 1)]
    [TestCase(0, 1, 1)]
    [TestCase(1, 1000, 1)]
    [TestCase(8, 10000, 8)]
    [TestCase(16, 2000, 16)]
    [TestCase(64, 8388607, 64)]
    [TestCase(65, 8388608, 63)]
    [TestCase(int.MaxValue, 10000, 64)]
    public void BuffersAndConsumersUseTheSameWidth(int requested, int particles, int expected)
    {
        var update = Nodes("UpdateNeighborhood").Single();
        var width = Input(update, "Max Neighbors");
        var count = Input(update, "Element Count");
        var input = Pin(patch.Elements("Patch").Single(q => (string)q.Attribute("Name") == "Update"), "Max Neighbors");
        int Evaluate(XElement value)
        {
            if (value == count) return particles;
            if (value == input) return requested;
            if (value.Attribute("DefaultValue") != null) return (int)value.Attribute("DefaultValue");
            var op = value.Parent;
            int a = Evaluate(Input(op, "Input")), b = Evaluate(Input(op, "Input 2"));
            return Name(op) switch
            {
                "Max" => Math.Max(a, b), "Min" => Math.Min(a, b), "DIV" => a / b, "*" => checked(a * b),
                _ => throw new InvalidDataException(op.ToString())
            };
        }

        Assert.That(Evaluate(width), Is.EqualTo(expected));
        var getter = patch.Elements("Patch").Single(q => (string)q.Attribute("Name") == "GetMaxNeighbors");
        Assert.That(Input(getter, "Max Neighbors"), Is.SameAs(width));
        var buffers = Nodes("ComputeBuffer").ToList();
        Assert.That(buffers, Has.Count.EqualTo(2));
        foreach (var buffer in buffers)
        {
            int entries = Evaluate(Input(buffer, "Element Count"));
            Assert.That(entries, Is.EqualTo(checked(particles * expected)));
            Assert.That(entries, Is.LessThanOrEqualTo(int.MaxValue / sizeof(int)));
        }
    }

    [Test]
    public void ResetHistoryOnEitherDimensionEvenWhenTotalCapacityIsUnchanged()
    {
        var update = Nodes("UpdateNeighborhood").Single();
        var select = Input(update, "Neighbor Count").Parent;
        Assert.That(Name(select), Is.EqualTo("Switch (Boolean)"));
        Assert.That((int)Input(select, "In True").Attribute("Value"), Is.Zero);
        Assert.That(Name(Input(select, "In False").Parent), Is.EqualTo("NeighborCount"));
        var reset = Input(select, "In Check").Parent;
        Assert.That(Name(reset), Is.EqualTo("OR"));
        var changes = new[] { Input(reset, "Input"), Input(reset, "Input 2") };
        foreach (var change in changes)
        {
            Assert.That(Name(change.Parent), Is.EqualTo("Changed"));
            Assert.That(change, Is.SameAs(Pin(change.Parent, "Result")));
            Assert.That((string)Pin(change.Parent, "Changed On Create").Attribute("DefaultValue"), Is.EqualTo("True"));
        }
        Assert.That(changes.Select(q => Input(q.Parent, "Value")), Is.EquivalentTo(
            new[] { Input(update, "Max Neighbors"), Input(update, "Element Count") }));
    }

    [TestCase("Reference VoronoiTracking", "IDBuffer", "Group Size")]
    [TestCase("HowTo Follow Networks", "*", "Input 2")]
    [TestCase("HowTo Search Paths", "*", "Input 2")]
    [TestCase("Reference Network Trails", "*", "Input 2")]
    public void EdgeDrawsUseTheEffectiveWidth(string example, string consumer, string pin)
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory,
            "../../../../help/Compute System/Neighborhood", example + ".vl");
        var app = XDocument.Load(path).Descendants("Node")
            .Single(q => (string)q.Attribute("Name") == "Application").Element("Patch");
        var canvas = app.Element("Canvas");
        var calls = canvas.Elements("Node").ToArray();
        var links = app.Elements("Link").Where(q => (bool?)q.Attribute("IsFeedback") != true)
            .Select(q => ((string)q.Attribute("Ids")).Split(','))
            .ToDictionary(ids => ids[^1], ids => ids[0]);
        var tracking = calls.Single(q => Name(q) == "VoronoiTracking");
        var getter = calls.Single(q => Name(q) == "GetMaxNeighbors");
        Assert.That(links[Id(Pin(getter, "Input"))], Is.EqualTo(Id(Pin(tracking, "Output"))));
        var width = Id(Pin(getter, "Max Neighbors"));
        var edgeInput = calls.Where(q => Name(q) == consumer).Select(q => links.GetValueOrDefault(Id(Pin(q, pin))));
        if (consumer == "IDBuffer")
        {
            Assert.That(edgeInput.Single(), Is.EqualTo(width));
            return;
        }
        var pads = canvas.Elements("Pad").ToArray();
        var slot = (string)pads.Single(p => links.GetValueOrDefault(Id(p)) == width).Attribute("SlotId");
        var read = pads.Single(p => (string)p.Attribute("SlotId") == slot && !links.ContainsKey(Id(p)));
        Assert.That(edgeInput, Does.Contain(Id(read)));
    }
}
