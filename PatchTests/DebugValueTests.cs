using System.IO;
using System.Linq;
using System.Xml.Linq;
using NUnit.Framework;
using Stride.Shaders.Parser;

namespace PatchTests;

[TestFixture]
public class DebugValueTests
{
    private static readonly string ShaderPath = Path.Combine(TestContext.CurrentContext.TestDirectory,
        "../../../../vl/shaders/rendering/FuseDebugValue.sdsl");

    [Test]
    public void StrideCanParseTheDigitMixin()
    {
        StrideShaderParser.Parse(File.ReadAllText(ShaderPath), ShaderPath);
    }

    [Test]
    public void DecimalPointColumnDoesNotDependOnTheFractionalDigitsBranch()
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../vl/Fuse.Core.vl");
        var document = XDocument.Load(path);
        XNamespace property = "property";
        string Call(XElement node) => (string)node.Element(property + "NodeReference")?
            .Elements("Choice").Last().Attribute("Name");

        var digits = document.Descendants("Node").Single(n => Call(n) == "UVToDigits");
        var viewer = digits.Ancestors("Node").First(n => (string)n.Attribute("Name") == "DebugValue");
        var canvas = viewer.Element("Patch").Element("Canvas");
        var links = viewer.Element("Patch").Elements("Link")
            .Select(l => ((string)l.Attribute("Ids")).Split(',')).ToArray();

        XElement Source(XElement node, string pin)
        {
            var target = (string)node.Elements("Pin").Single(p => (string)p.Attribute("Name") == pin).Attribute("Id");
            var source = links.Single(ids => ids[^1] == target)[0];
            return canvas.Elements("Node").Single(n => n.Elements("Pin").Any(p => (string)p.Attribute("Id") == source));
        }

        // Even without a visible dot, its virtual column follows sign and integral digits.
        var point = Source(digits, "PrecisionPoint");
        Assert.That(Call(point), Is.EqualTo("GPUIn"));
        var column = Source(point, "Input");
        Assert.That(Call(column), Is.EqualTo("Inc"));
        Assert.That(Call(Source(column, "Input")), Is.EqualTo("Inc"));
    }

    private static float[] ReadDigits(float[] input)
    {
        var source = File.ReadAllText(ShaderPath);
        var shader = source[(source.IndexOf('{') + 1)..source.LastIndexOf('}')] + """
            StructuredBuffer<float4> cases : register(t0);
            RWStructuredBuffer<float4> results : register(u0);

            [numthreads(1,1,1)]
            void main(uint3 id : SV_DispatchThreadID)
            {
                float magnitude = abs(cases[id.x].x);
                float start = cases[id.x].y;
                results[id.x] = float4(debugValueDigit(magnitude, start),
                                       debugValueDigit(magnitude, start - 1),
                                       debugValueDigit(magnitude, start - 2),
                                       debugValueDigit(magnitude, start - 3));
            }
            """;

        int count = input.Length / 4;
        return ShaderTestRunner.RunFloat4(shader, count, input, groups: count);
    }

    [Test]
    public void ExtractsDecimalDigitsWithoutTrailingNines()
    {
        // Inputs stay in a buffer so the shader compiler cannot fold the calculations.
        // Offset 1 is the units column. Offset 0 starts at tenths.
        (float Value, int Offset, string Digits)[] cases =
        [
            (0.2f, 0, "2000"),
            (0.125f, 0, "1250"),
            (0.29f, 0, "2900"),
            (1.97f, 1, "1970"),
            (-1.2f, 1, "1200"),
            (6f, 1, "6000"),
            (2048f, 4, "2048"),
            (1000000f, 7, "1000"),
            (1000f, 4, "1000"),
            (0.9999f, 0, "9999"),
            (1000000.25f, 0, "2500"),
            (1000000f, 0, "0000"),
            (0f, 1, "0000")
        ];
        var input = cases.SelectMany(c => new[] { c.Value, c.Offset, 0f, 0f }).ToArray();
        var output = ReadDigits(input);
        for (int i = 0; i < cases.Length; i++)
        {
            var (value, offset, digits) = cases[i];
            Assert.That(output[(4 * i)..(4 * i + 4)], Is.EqualTo(digits.Select(c => (float)(c - '0'))),
                $"Value {value}, starting offset {offset}");
        }
    }

    [Test]
    public void AllFourPlaceFractionsMatchTheEnteredDigits()
    {
        const int count = 10000;
        var input = new float[count * 4];
        var expected = new float[count * 4];
        for (int i = 0; i < count; i++)
        {
            input[i * 4] = i / 10000f;
            for (int j = 3, n = i; j >= 0; j--, n /= 10)
                expected[i * 4 + j] = n % 10;
        }
        Assert.That(ReadDigits(input), Is.EqualTo(expected));
    }
}
