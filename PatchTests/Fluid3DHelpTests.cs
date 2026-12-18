using System.IO;
using System.Linq;
using System.Xml.Linq;
using NUnit.Framework;

namespace PatchTests;

[TestFixture]
public class Fluid3DHelpTests
{
    [Test]
    public void AdapterDocumentsDoNotRegisterThePackageShadersTwice()
    {
        // Gamma resolves NuGet and relative document paths independently. Different casing
        // of VL.Fuse on Windows can make Stride export the same adjacent shaders twice.
        var root = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../.."));
        var visited = new System.Collections.Generic.HashSet<string>();
        void Visit(string file)
        {
            if (!visited.Add(file)) return;
            var folder = Path.GetDirectoryName(file);
            Assert.That(Directory.Exists(Path.Combine(folder, "shaders")), Is.False, file);
            foreach (var dep in XElement.Load(file).Elements("DocumentDependency"))
                Visit(Path.GetFullPath((string)dep.Attribute("Location"), folder));
        }

        foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "help/Fluid/3d"), "*.vl"))
            Visit(file);
        Assert.That(visited.Select(Path.GetFileName), Does.Contain("Fuse.Compute.Experimental.vl"));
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
        var solver = Path.Combine(root, "vl", "compute", "Fuse.Fluid3D.Native.vl");
        Assert.That(File.Exists(solver), Is.True);
        Assert.That(doc.Elements("DocumentDependency")
            .Select(d => Path.GetFullPath((string)d.Attribute("Location"), folder)), Does.Contain(solver));

        XNamespace property = "property";
        var fluid = doc.Descendants("Node").Single(n => n.Elements(property + "NodeReference")
            .Any(r => (string)r.Attribute("LastDependency") == Path.GetFileName(solver)
                && r.Elements("Choice").Any(c => (string)c.Attribute("Name") == "Fluid3D")));
        var clock = fluid.Elements("Pin").Single(p => (string)p.Attribute("Name") == "Time Step");
        var wire = doc.Descendants("Link").Select(l => ((string)l.Attribute("Ids")).Split(','))
            .SingleOrDefault(ids => ids[^1] == (string)clock.Attribute("Id"));
        var seconds = wire == null
            ? clock.Attribute("DefaultValue")
            : doc.Descendants("Pad").Single(p => (string)p.Attribute("Id") == wire[0]).Attribute("Value");
        Assert.That((float?)seconds, Is.EqualTo(0f), "Zero selects the shared automatic clock.");
    }
}
