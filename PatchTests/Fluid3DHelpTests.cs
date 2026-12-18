using System.IO;
using System.Linq;
using System.Xml.Linq;
using NUnit.Framework;

namespace PatchTests;

[TestFixture]
public class Fluid3DHelpTests
{
    [Test]
    public void ExamplesUseOnlyThePackageToReachTheSolverAndItsShaders()
    {
        // Gamma resolves NuGet and relative document paths independently. Different casing
        // of VL.Fuse on Windows can make Stride export the same adjacent shaders twice.
        var root = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../.."));
        foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "help/Fluid/3d"), "*.vl"))
        {
            var doc = XElement.Load(file);
            Assert.That(doc.Elements("NugetDependency").Count(d => (string)d.Attribute("Location") == "VL.Fuse"),
                Is.EqualTo(1), file);
            Assert.That(doc.Elements("DocumentDependency"), Is.Empty, file);
        }
    }

    [TestCase("Explanation Fluid Introduction")]
    [TestCase("Example Glowing Fluid")]
    [TestCase("Example Dissolve Particles Spheres")]
    [TestCase("Example Using Fluid3D with Particles")]
    public void ExampleUsesPackagedSolverWithAutomaticTiming(string name)
    {
        var root = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../.."));
        var folder = Path.Combine(root, "help/Fluid/3d");
        var doc = XElement.Load(Path.Combine(folder, name + ".vl"));
        XNamespace property = "property";
        XElement PublicCall(string node, string category)
        {
            var reference = doc.Descendants(property + "NodeReference").Single(r =>
                r.Elements("Choice").Any(c => (string)c.Attribute("Kind") == "ProcessAppFlag"
                    && (string)c.Attribute("Name") == node));
            Assert.That((string)reference.Attribute("LastDependency"), Is.EqualTo("VL.Fuse.vl"));
            Assert.That((string)reference.Attribute("LastCategoryFullName"), Is.EqualTo(category));
            return reference.Parent;
        }
        PublicCall("ComputeSystem", "Fuse.Compute");
        var fluid = PublicCall("Fluid3D", "Fuse.Simulation.Fluid.3D");
        var clock = fluid.Elements("Pin").Single(p => (string)p.Attribute("Name") == "Time Step");
        var wire = doc.Descendants("Link").Select(l => ((string)l.Attribute("Ids")).Split(','))
            .SingleOrDefault(ids => ids[^1] == (string)clock.Attribute("Id"));
        var seconds = wire == null
            ? clock.Attribute("DefaultValue")
            : doc.Descendants("Pad").Single(p => (string)p.Attribute("Id") == wire[0]).Attribute("Value");
        Assert.That((float?)seconds, Is.EqualTo(0f), "Zero selects the shared automatic clock.");
    }
}
