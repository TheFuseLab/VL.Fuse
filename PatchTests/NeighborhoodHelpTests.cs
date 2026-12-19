using System.IO;
using System.Linq;
using System.Xml.Linq;
using NUnit.Framework;

namespace PatchTests;

[TestFixture]
public class NeighborhoodHelpTests
{
    private static string Call(XElement node) => (string)node.Element(XName.Get("NodeReference", "property"))?
        .Elements("Choice").LastOrDefault()?.Attribute("Name");

    [TestCase("Reference VoronoiTracking", 1)]
    [TestCase("HowTo Follow Networks", 2)]
    [TestCase("Reference Network Trails", 2)]
    [TestCase("HowTo Search Paths", 2)]
    [TestCase("Example Network Signals", 3)]
    public void NetworkStagesShareTheRightResources(string example, int stages)
    {
        var doc = XElement.Load(Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../..",
            "help/Compute System/Neighborhood", example + ".vl"));
        var dependency = doc.Elements("NugetDependency").Single(d => (string)d.Attribute("Location") == "VL.Fuse");
        Assert.That(dependency.Attribute("Version"), Is.Null);
        var ids = doc.DescendantsAndSelf().Attributes("Id").ToDictionary(a => a.Value, a => a.Parent);
        var links = doc.Descendants("Link").Select(l => l.Attribute("Ids").Value.Split(',')).ToArray();
        Assert.That(links.SelectMany(l => l).Except(ids.Keys), Is.Empty);
        var nodes = doc.Descendants("Node").ToArray();
        XElement Node(string name) => nodes.Single(x => Call(x) == name);
        XElement Sender(XElement input)
        {
            var output = ids[links.Single(l => ids[l[^1]] == input)[0]];
            if (output.Name == "ControlPoint") return Sender(output);
            if (output.Attribute("SlotId") is { } slot)
                return Sender(doc.Descendants("Pad").Single(p => (string)p.Attribute("SlotId") == slot.Value
                    && links.Any(l => ids[l[^1]] == p)));
            return output;
        }
        XElement Source(XElement node, string pin)
        {
            var output = Sender(node.Elements("Pin").Single(p => (string)p.Attribute("Name") == pin));
            return output.Name == "Pin" ? output.Parent : output;
        }
        const string stage = "ComputeStage (StructuredBuffer)";
        Assert.That(nodes.Count(n => Call(n) == stage), Is.EqualTo(stages));
        Assert.That(nodes.Any(n => Call(n) == "ComputeStage"), Is.False);
        var system = Node("ComputeSystem");
        var first = Source(system, "Compute Stage");
        var second = Source(system, "Compute Stage 2");
        var signals = example == "Example Network Signals";
        var network = signals ? first : second;
        Assert.That(Call(network), Is.EqualTo("Group (ComputeStage)"));
        var resource = Source(network, "Resource");
        Assert.That(Call(resource), Is.EqualTo("StructuredBufferResource"));
        var writes = Source(network, "Compute Stage");
        Assert.That(Call(writes), Is.EqualTo(stage));
        Assert.That(Call(Source(writes, "ShaderNode")), Is.EqualTo("Group (GpuVoid)"));
        var tracking = Source(network, "Compute Stage 2");
        if (signals)
        {
            Assert.That(Call(second), Is.EqualTo("NetworkSignals"));
            Assert.That(Source(second, "Neighborhood"), Is.SameAs(tracking));
            Assert.That(tracking, Is.SameAs(Node("VoronoiTracking")));
            var batch = nodes.Single(n => Call(n) == "Group (ComputeStage)"
                && n.Elements("Pin").Any(p => (string)p.Attribute("Name") == "Compute Stage 4"));
            Assert.That(Call(Source(batch, "Compute Stage")), Is.EqualTo("EmissionStage"));
            Assert.That(Call(Source(batch, "Compute Stage 2")), Is.EqualTo("IntegrationStage"));
            Assert.That(Call(Source(batch, "Compute Stage 3")), Is.EqualTo(stage));
            Assert.That(Call(Source(batch, "Compute Stage 4")), Is.EqualTo("ToComputeStage (IRenderer)"));
            return;
        }

        Assert.That(Call(tracking), Is.EqualTo("GetMaxNeighbors"));
        Assert.That(Source(tracking, "Input"), Is.SameAs(Node("VoronoiTracking")));
        var count = Source(resource, "Element Count");
        if (example == "Reference VoronoiTracking")
        {
            Assert.That(Call(first), Is.EqualTo("IDBuffer"));
            Assert.That(Source(first, "Groups"), Is.SameAs(count));
            Assert.That(Source(first, "Group Size"), Is.SameAs(tracking));
            Assert.That(Source(Node("BufferToRenderEntityGroup"), "Resource"), Is.SameAs(first));
            return;
        }

        Assert.That(Call(first), Is.EqualTo(stage));
        var capacity = Source(Source(first, "Resource"), "Element Count");
        Assert.That(Call(capacity), Is.EqualTo("*"));
        Assert.That(Source(capacity, "Input"), Is.SameAs(count));
        Assert.That(Source(capacity, "Input 2"), Is.SameAs(tracking));
        var walkers = Source(system, "Compute Stage 3");
        Assert.That(Source(walkers, "Resource"), Is.Not.SameAs(resource));
        Assert.That(Call(Source(walkers, "Compute Stage")), Is.EqualTo("ProbabilityRecycler"));
        var integration = Source(walkers, "Compute Stage 2");
        if (example == "Reference Network Trails")
        {
            Assert.That(Call(integration), Is.EqualTo("NetworkTrails (NeighborHood)"));
            var read = Source(Node("TypeFloat"), "Input");
            Assert.That(Call(read), Is.EqualTo("GetItem (Buffer)"));
            Assert.That(Source(Source(read, "Buffer"), "Buffer"), Is.SameAs(integration));
            integration = Source(walkers, "Compute Stage 3");
        }
        if (example == "HowTo Search Paths")
        {
            Assert.That(Call(integration), Is.EqualTo("TrajectoryNeighborTo"));
            Assert.That(Source(integration, "Neighborhood"), Is.SameAs(tracking));
            integration = Source(walkers, "Compute Stage 3");
        }
        Assert.That(Call(integration), Is.EqualTo("IntegrationStage"));
    }
}
