using System;
using System.Drawing;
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
    public void AvatarPreviewWaitsForMovementAfterStrideFinishesCompiling()
    {
        var preview = new SdfAvatarPreview();
        using var image = new Bitmap(450, 399);
        using var canvas = Graphics.FromImage(image);
        void Draw(Color color, int offset)
        {
            canvas.Clear(Color.Black);
            canvas.FillRectangle(Brushes.Gray, 0, 222, 450, 177);
            using var brush = new SolidBrush(color);
            canvas.FillEllipse(brush, 202 + offset, 115, 46, 105);
        }

        foreach (var color in new[] { Color.Black, Color.DarkGreen, Color.LimeGreen })
        {
            Draw(color, 0);
            Assert.That(preview.Observe(image), Is.False);
        }

        Draw(Color.White, 0);
        Assert.That(preview.Observe(image), Is.False);
        Assert.That(preview.Observe(image), Is.False);
        Draw(Color.White, 10);
        Assert.That(preview.Observe(image), Is.True);

        canvas.Clear(Color.White);
        Assert.That(preview.Observe(image), Is.False);
        Draw(Color.White, 0);
        Assert.That(preview.Observe(image), Is.False);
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
