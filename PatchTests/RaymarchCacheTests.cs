using System.IO;
using System.Linq;
using System.Xml.Linq;
using NUnit.Framework;

namespace PatchTests;

[TestFixture]
public class RaymarchCacheTests
{
    private static string Call(XElement node) => (string)node.Element(XName.Get("NodeReference", "property"))?
        .Elements("Choice").LastOrDefault()?.Attribute("Name");

    [TestCase("ProjectPointOnSDF", "Project")]
    [TestCase("March (Volume)", "Integrate")]
    public void TraceBuildersRunOnlyWhenTheirInputsChange(string process, string operation)
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../vl/Fuse.Raymarching.vl");
        var patch = XDocument.Load(path).Descendants("Node").Single(n => (string)n.Attribute("Name") == process)
            .Element("Patch");
        var nodes = patch.Element("Canvas").Elements("Node").ToArray();
        var cache = nodes.Single(n => Call(n) == "Cache");
        var force = cache.Elements("Pin").Single(p => (string)p.Attribute("Name") == "Force");
        var links = patch.Elements("Link").Select(l => l.Attribute("Ids").Value.Split(','))
            .Select(ids => (Source: ids.First(), Target: ids.Last())).ToArray();
        var sources = links.ToLookup(link => link.Target, link => link.Source);
        Assert.That(sources.Contains(force.Attribute("Id").Value), Is.False);
        Assert.That((string)force.Attribute("DefaultValue"), Is.Null.Or.EqualTo("False").IgnoreCase);
        Assert.That(cache.Descendants("Node").Count(n => Call(n) == operation), Is.EqualTo(1));

        // Every public input and the internal texture must invalidate the graph on replacement.
        var expected = patch.Elements("Patch").Single(p => (string)p.Attribute("Name") == "Update")
            .Elements("Pin").Where(p => (string)p.Attribute("Kind") == "InputPin").ToList();
        if (process == "March (Volume)")
            expected.Add(nodes.Single(n => Call(n) == "TextureIn (Fuse)").Elements("Pin")
                .Single(p => (string)p.Attribute("Name") == "Output"));

        var borders = cache.Elements("ControlPoint").Where(p => (string)p.Attribute("Alignment") == "Top")
            .Select(p => p.Attribute("Id").Value).ToArray();
        var routing = patch.Element("Canvas").Elements("ControlPoint").Select(p => p.Attribute("Id").Value).ToHashSet();
        string Source(string border)
        {
            var id = sources[border].Single();
            return routing.Contains(id) ? sources[id].Single() : id;
        }

        Assert.That(borders.Select(Source), Is.EquivalentTo(expected.Select(p => p.Attribute("Id").Value)));
        var inside = cache.DescendantsAndSelf().Attributes("Id").Select(a => a.Value).ToHashSet();
        Assert.That(links.Where(link => inside.Contains(link.Target) && !inside.Contains(link.Source))
            .Select(link => link.Target), Is.EquivalentTo(borders), "A link bypasses the cache key");
        Assert.That(borders.All(id => links.Any(link => link.Source == id)), Is.True, "Unconnected cache input");
    }
}
