using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using NUnit.Framework;

namespace PatchTests;

[TestFixture]
public class ComputeHelpMigrationTests
{
    private static readonly string Help = Path.GetFullPath(
        Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../help"));
    private static readonly XNamespace Property = "property";

    [Test]
    public void ComputeExamplesResolvePublicStagesAndKeepLinksAndOperationsIntact()
    {
        int examples = 0;
        foreach (var file in Directory.EnumerateFiles(Help, "*.vl", SearchOption.AllDirectories))
        {
            if (!File.ReadLines(file).Any(line => line.Contains("Name=\"ComputeSystem\""))) continue;
            var doc = XElement.Load(file);
            var nodes = doc.Descendants(Property + "NodeReference")
                .Select(reference => (Reference: reference, Name: (string)reference.Elements("Choice").LastOrDefault()?.Attribute("Name")))
                .ToArray();
            if (!nodes.Any(n => n.Name == "ComputeSystem")) continue;
            examples++;

            Assert.That(doc.Elements("NugetDependency").Count(n => (string)n.Attribute("Location") == "VL.Fuse"),
                Is.EqualTo(1), file);
            Assert.That(doc.Elements("DocumentDependency").Select(n => Path.GetFileName((string)n.Attribute("Location")))
                .Where(name => name.StartsWith("Fuse.", StringComparison.Ordinal)), Is.Empty, file);
            var ids = doc.DescendantsAndSelf().Attributes("Id").Select(id => id.Value).ToArray();
            var known = ids.ToHashSet();
            Assert.That(known.Count, Is.EqualTo(ids.Length), file);
            var links = doc.Descendants("Link").Select(l => l.Attribute("Ids").Value.Split(',')).ToArray();
            var references = links.SelectMany(edge => edge)
                .Concat(doc.Descendants().Attributes("SlotId").Select(a => a.Value))
                .Concat(doc.Descendants("Patch").Attributes("ParticipatingElements")
                    .SelectMany(a => a.Value.Split(',', StringSplitOptions.RemoveEmptyEntries)));
            Assert.That(references.Where(id => !known.Contains(id)), Is.Empty, file);

            foreach (var (reference, name) in nodes)
            {
                if (name is not ("ComputeSystem" or "Group (ComputeStage)" or "TextureResource"
                    or "StructuredBufferResource" or "ComputeStage" or "ComputeStage (Texture)"
                    or "ComputeStage (StructuredBuffer)")) continue;
                Assert.That((string)reference.Attribute("LastDependency"), Is.EqualTo("VL.Fuse.vl"), file);
                Assert.That((string)reference.Attribute("LastCategoryFullName"), Is.EqualTo("Fuse.Compute"), file);
                if (name == "ComputeStage")
                {
                    // The unwired browser map also documents the original, untyped process.
                    Assert.That(Path.GetFileName(file), Is.EqualTo("Reference Overview Compute System.vl"), file);
                    Assert.That(links, Is.Empty, file);
                }
            }
        }
        Assert.That(examples, Is.Positive);
    }

    [Test]
    public void OneLoopResourceFeedsTheStageOnUpdate()
    {
        var doc = XElement.Load(Path.Combine(Help, "Particles/Emission/Reference One Loop Emission.vl"));
        var body = doc.Descendants("Node").Single(n => (string)n.Attribute("Name") == "OneLoopEmissionIntegration")
            .Element("Patch");
        var update = body.Elements("Patch").Single(p => (string)p.Attribute("Name") == "Update");
        var stage = body.Element("Canvas").Elements("Node").Single(n =>
            (string)n.Element(Property + "NodeReference")?.Elements("Choice").LastOrDefault()?.Attribute("Name")
                == "ComputeStage (StructuredBuffer)");
        string Resource(XElement node) => node.Elements("Pin").Single(p => (string)p.Attribute("Name") == "Resource")
            .Attribute("Id").Value;
        var links = body.Elements("Link").Select(l => l.Attribute("Ids").Value.Split(',')).ToArray();
        var input = links.Single(l => l[0] == Resource(update))[^1];
        Assert.That(links.Single(l => l[^1] == Resource(stage))[0], Is.EqualTo(input));
    }
}
