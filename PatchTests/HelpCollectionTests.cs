using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using NUnit.Framework;

namespace PatchTests;

[TestFixture]
public class HelpCollectionTests
{
    private static readonly string Root = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../.."));

    private static string[] Examples() =>
        Directory.GetFiles(Path.Combine(Root, "help"), "*.vl", SearchOption.AllDirectories);

    [Test]
    public void TaskIndexCoversThePublicExamplesAndHasNoStalePatchLinks()
    {
        var index = File.ReadAllText(Path.Combine(Root, "docs", "HelpPath.md"));
        var links = Regex.Matches(index, @"\]\(\.\./(help/[^)\r\n]+\.vl)\)")
            .Select(m => Uri.UnescapeDataString(m.Groups[1].Value))
            .Distinct(StringComparer.Ordinal);
        var paths = Examples().Select(file => Path.GetRelativePath(Root, file).Replace('\\', '/')).ToArray();

        Assert.That(paths, Is.Not.Empty);
        Assert.That(links, Is.EquivalentTo(paths));
    }

    [Test]
    public void HelpDocumentsHaveUniqueIdsAndConnectedLinkEndpoints()
    {
        foreach (var file in Examples())
        {
            var document = XDocument.Load(file);
            var ids = document.Descendants().Attributes("Id").Select(a => a.Value).ToArray();
            var known = ids.ToHashSet(StringComparer.Ordinal);
            var endpoints = document.Descendants("Link").Attributes("Ids").SelectMany(a => a.Value.Split(','));

            Assert.That(known.Count, Is.EqualTo(ids.Length), file);
            Assert.That(endpoints.Except(known), Is.Empty, file);
        }
    }
}
