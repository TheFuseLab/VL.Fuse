using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Fuse.Math;
using NUnit.Framework;

namespace PatchTests;

[TestFixture]
public class UnitAxisTests
{
    private XElement patch;
    private XElement update;

    [OneTimeSetUp]
    public void ReadUnitAxis()
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../vl/Fuse.Core.vl");
        patch = XDocument.Load(path).Descendants("Node")
            .Single(n => (string)n.Attribute("Name") == "UnitAxis").Element("Patch");
        update = patch.Elements("Patch").Single(p => (string)p.Attribute("Name") == "Update");
    }

    private XElement Node(string name) => patch.Element("Canvas").Elements("Node").Single(n =>
        n.Element(XName.Get("NodeReference", "property"))?.Elements("Choice")
            .Any(c => (string)c.Attribute("Name") == name) == true);

    private static XElement Pin(XElement owner, string name) =>
        owner.Elements("Pin").Single(p => (string)p.Attribute("Name") == name);

    // Skip routing points on the way from a public pin to the internal graph.
    private XElement Source(XElement owner, string name)
    {
        var target = Pin(owner, name);
        var visited = new HashSet<string>();
        do
        {
            var id = (string)target.Attribute("Id");
            Assert.That(visited.Add(id), Is.True, $"Cycle while following {name}");
            var link = patch.Elements("Link").Select(l => ((string)l.Attribute("Ids")).Split(','))
                .Single(ids => ids[^1] == id);
            target = patch.Descendants().Single(e => (string)e.Attribute("Id") == link[0]);
        } while (target.Name == "ControlPoint");

        return target;
    }

    [Test]
    public void UnconnectedOrientationUsesTheSerializedPositiveYAxis()
    {
        var orientation = Pin(update, "Orientation");
        // An unknown name such as Y_Positive used to fall back to enum value zero (+X).
        Assert.That((string)orientation.Attribute("DefaultValue"), Is.EqualTo(nameof(AxisMode.YPositive)));
        Assert.That(Source(Node("Enum2Ord"), "Input"), Is.SameAs(orientation));
        Assert.That(Source(Node("GPUIn"), "Input"), Is.SameAs(Pin(Node("Enum2Ord"), "Result")));
    }

    [Test]
    public void AxisIndexOverridesOrientationAndTheSwitchDefaultsToPositiveY()
    {
        var selection = Node("CheckDefault (ShaderNode)");
        var axes = Node("Switch");
        Assert.That(Source(selection, "ShaderNode"), Is.SameAs(Pin(update, "AxisIndex")));
        Assert.That(Source(selection, "Default"), Is.SameAs(Pin(Node("GPUIn"), "Output")));
        Assert.That(Source(axes, "In Check"), Is.SameAs(Pin(selection, "Output")));
        Assert.That(Source(axes, "default"), Is.SameAs(Pin(Node("UNIT_Y"), "Output")));
        Assert.That(Source(update, "ShaderNode"), Is.SameAs(Pin(axes, "Output")));
    }

    [TestCase(0, "XPositive", "UNIT_X")]
    [TestCase(1, "YPositive", "UNIT_Y")]
    [TestCase(2, "ZPositive", "UNIT_Z")]
    [TestCase(3, "XNegative", "UNIT_X_NEG")]
    [TestCase(4, "YNegative", "UNIT_Y_NEG")]
    [TestCase(5, "ZNegative", "UNIT_Z_NEG")]
    public void SavedNamesAndIndicesSelectTheSameAxis(int index, string savedName, string constant)
    {
        Assert.That(Enum.GetName(typeof(AxisMode), index), Is.EqualTo(savedName));
        var input = index == 0 ? "Values" : $"Values {index + 1}";
        Assert.That(Source(Node("Switch"), input), Is.SameAs(Pin(Node(constant), "Output")));
    }
}
