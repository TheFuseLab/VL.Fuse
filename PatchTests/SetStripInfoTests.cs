using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using NUnit.Framework;

namespace PatchTests;

[TestFixture]
public class SetStripInfoTests
{
    private XElement update;
    private Dictionary<string, XElement> sources;
    private Dictionary<string, XElement> writes;

    private static string Operation(XElement node) => (string)node
        .Element(XName.Get("NodeReference", "property"))?.Elements("Choice").Last().Attribute("Name");

    private static XElement Pin(XElement node, string name) =>
        node.Elements("Pin").Single(p => (string)p.Attribute("Name") == name);

    private XElement Source(XElement owner, string input)
    {
        var pin = Pin(owner, input);
        do
        {
            pin = sources[(string)pin.Attribute("Id")];
        } while (pin.Name == "ControlPoint");
        return pin;
    }

    [OneTimeSetUp]
    public void ReadStripInfoGraph()
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../vl/Fuse.Particles.vl");
        var graph = XDocument.Load(path).Descendants("Node")
            .Single(n => (string)n.Attribute("Name") == "SetStripInfo").Element("Patch");
        update = graph.Elements("Patch").Single(p => (string)p.Attribute("Name") == "Update");
        var elements = graph.Descendants().Where(e => e.Attribute("Id") != null)
            .ToDictionary(e => (string)e.Attribute("Id"));
        sources = graph.Descendants("Link").Select(l => ((string)l.Attribute("Ids")).Split(','))
            .ToDictionary(ids => ids[^1], ids => elements[ids[0]]);
        writes = graph.Descendants("Node").Where(n => Operation(n) == "Set")
            .ToDictionary(n => Operation(Source(n, "The Target").Parent));
    }

    // Follow the saved expression so the test exercises the actual order of subtraction and remainder.
    private int EvaluateId(XElement pin, int index, int head, int length)
    {
        if (pin == Pin(update, "Index")) return head;
        if (pin == Pin(update, "Strip Length")) return length;
        var node = pin.Parent;
        int Read(string input) => EvaluateId(Source(node, input), index, head, length);
        return Operation(node) switch
        {
            "DispatchThreadIdX" => index,
            "GPUIn" => Read("Input"),
            "+" => Read("Input") + Read("Input 2"),
            "-" => Read("Input") - Read("Input 2"),
            "Mod" => Read("Input") % Read("Mod"),
            _ => throw new AssertionException($"Unexpected StripId source: {node}")
        };
    }

    [TestCase(1)]
    [TestCase(2)]
    [TestCase(5)]
    [TestCase(37)]
    [TestCase(500)]
    [TestCase(4000)]
    public void EveryStripStartsAtZeroAndWrapsBeforeTheHead(int length)
    {
        var expression = Source(writes["StripId (Particle)"], "The Source");
        foreach (var head in new[] { 0, 1, length / 2, length - 1 }.Distinct().Where(h => h < length))
        foreach (var strip in new[] { 0, 1, 199 })
        foreach (var offset in new[] { 0, 1, length / 2, length - 1 }.Distinct().Where(i => i < length))
        {
            var index = strip * length + (head + offset) % length;
            Assert.That(EvaluateId(expression, index, head, length), Is.EqualTo(offset),
                $"Strip {strip}, head {head}, index {index}");
        }
    }

    [Test]
    public void BlendUsesTheUpdatedIdDividedByTheFullLength()
    {
        var group = writes["StripId (Particle)"].Parent.Elements("Node")
            .Single(n => Operation(n) == "Group (GpuVoid)");
        Assert.That(Source(group, "Input").Parent, Is.SameAs(writes["StripId (Particle)"]));
        Assert.That(Source(group, "Input 2").Parent, Is.SameAs(writes["StripBlend (Particle)"]));

        var blend = Source(writes["StripBlend (Particle)"], "The Source").Parent;
        Assert.That(Operation(blend), Is.EqualTo("/"));
        var numerator = Source(blend, "Input").Parent;
        Assert.That(Operation(numerator), Is.EqualTo("To"));
        Assert.That(Operation(Source(numerator, "x").Parent), Is.EqualTo("StripId (Particle)"));
        var divisor = Source(blend, "Input 2").Parent;
        Assert.That(Operation(divisor), Is.EqualTo("GPUIn"));
        var length = Source(divisor, "Input").Parent;
        Assert.That(Operation(length), Is.EqualTo("ToFloat32"));
        Assert.That(Source(length, "Input"), Is.SameAs(Pin(update, "Strip Length")));
    }
}
