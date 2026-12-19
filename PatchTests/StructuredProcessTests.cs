using System.IO;
using System.Linq;
using System.Xml.Linq;
using NUnit.Framework;

namespace PatchTests;

[TestFixture]
public class StructuredProcessTests
{
    private static readonly XNamespace Property = "property";

    private static string Call(XElement node) => (string)node.Element(Property + "NodeReference")?
        .Elements("Choice").LastOrDefault()?.Attribute("Name");

    [TestCase("Fuse.Compute", "VoronoiTracking", 1)]
    [TestCase("Fuse.Compute", "NetworkTrails (NeighborHood)", 1)]
    [TestCase("Fuse.Particles", "TrailsSimulation", 2)]
    [TestCase("Fuse.Particles", "OneLoopEmissionIntegration", 1)]
    public void InternalPassesPreserveThePublicStageProvider(string file, string owner, int count)
    {
        var doc = XElement.Load(Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../vl", file + ".vl"));
        var patch = doc.Descendants("Node").Single(n => (string)n.Attribute("Name") == owner).Element("Patch");
        var nodes = patch.Element("Canvas").Elements("Node").ToArray();
        var stages = nodes.Where(n => Call(n) == "ComputeStage (StructuredBuffer)").ToArray();
        Assert.That(stages.Length, Is.EqualTo(count));
        Assert.That(nodes.Any(n => Call(n) == "ComputeStage"), Is.False);
        var links = patch.Elements("Link").Where(l => (bool?)l.Attribute("IsFeedback") != true)
            .Select(l => l.Attribute("Ids").Value.Split(',')).ToArray();
        var inputs = links.ToDictionary(l => l[^1], l => l[0]);
        var ids = patch.Descendants().Attributes("Id").ToDictionary(id => id.Value, id => id.Parent);
        var output = patch.Elements("Patch").Single(p => (string)p.Attribute("Name") == "GetComputeStage");
        XElement Pin(XElement node, string key) => node.Elements("Pin").Single(p => (string)p.Attribute("Name") == key);
        XElement Source(XElement target)
        {
            var id = target.Attribute("Id").Value;
            while (inputs.TryGetValue(id, out var from))
            {
                if (ids[from].Name == "Pin") return ids[from];
                id = from;
            }
            return ids[id];
        }

        foreach (var stage in stages)
        {
            var result = Pin(stage, "Output");
            Assert.That((string)result.Attribute("Kind"), Is.EqualTo("OutputPin"));
            var graph = Source(Pin(stage, "ShaderNode")).Parent;
            if (owner == "TrailsSimulation")
            {
                Assert.That(Call(graph), Is.EqualTo("Set"));
                Assert.That(Call(Source(Pin(graph, "The Target")).Parent), Is.EqualTo("Age (Particle)"));
                Assert.That(Call(Source(Pin(graph, "The Source")).Parent), Is.EqualTo("LifeTime (Particle)"));
            }
            else Assert.That(Call(graph), Is.EqualTo("Group (GpuVoid)"));

            if (owner == "OneLoopEmissionIntegration")
            {
                var extract = Source(Pin(output, "Output")).Parent;
                Assert.That(Call(extract), Is.EqualTo("GetComputeStage"));
                Assert.That(Source(Pin(extract, "Input")), Is.SameAs(result));
                var create = patch.Elements("Patch").Single(p => (string)p.Attribute("Name") == "Create");
                var resource = Source(Pin(stage, "Resource"));
                var slot = resource.Attribute("SlotId").Value;
                var write = patch.Element("Canvas").Elements("Pad").Single(p =>
                    (string)p.Attribute("SlotId") == slot && inputs.ContainsKey((string)p.Attribute("Id")));
                Assert.That(Source(write), Is.SameAs(Pin(create, "Resource")));
                continue;
            }

            var target = ids[links.Single(l => l[0] == (string)result.Attribute("Id"))[^1]];
            Assert.That(Call(target.Parent), Is.EqualTo("Group (ComputeStage)"));
            Assert.That((string)target.Attribute("Name"), Does.StartWith("Compute Stage"));
        }
    }
}
