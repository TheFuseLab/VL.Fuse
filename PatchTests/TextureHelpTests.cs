using System.IO;
using System.Linq;
using System.Xml.Linq;
using NUnit.Framework;

namespace PatchTests;

[TestFixture]
public class TextureHelpTests
{
    [Test]
    public void FakeFluidKeepsTheNormalPositiveOnFlatEmptyCells()
    {
        var root = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../.."));
        var doc = XElement.Load(Path.Combine(root, "help/Compute System/Texture/HowTo Fake Fluid.vl"));
        XNamespace property = "property";
        string Call(XElement node) => (string)node.Element(property + "NodeReference")?
            .Elements("Choice").LastOrDefault()?.Attribute("Name");

        var wires = doc.Descendants("Link").Select(l => ((string)l.Attribute("Ids")).Split(',')).ToArray();
        XElement Source(XElement node, string pin)
        {
            var input = node.Elements("Pin").Single(p => (string)p.Attribute("Name") == pin);
            var wire = wires.Single(ids => ids[^1] == (string)input.Attribute("Id"));
            return doc.Descendants("Pin").Single(p => (string)p.Attribute("Id") == wire[0]).Parent;
        }

        var normalize = doc.Descendants("Node").Single(n => Call(n) == "Normalize");
        var vector = Source(normalize, "Input");
        Assert.That(Call(vector), Is.EqualTo("xy+z (join)"));
        var floor = Source(vector, "z");
        Assert.That(Call(floor), Is.EqualTo("Max"));
        Assert.That(Call(Source(floor, "Input")), Is.EqualTo("*"));
        var epsilon = Source(floor, "Input 2");
        Assert.That(Call(epsilon), Is.EqualTo("EPSILON"));
        var digits = epsilon.Elements("Pin").Single(p => (string)p.Attribute("Name") == "Digits");
        Assert.That((int)digits.Attribute("DefaultValue"), Is.EqualTo(6));
    }
}
