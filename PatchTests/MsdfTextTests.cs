using System;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace PatchTests;

[TestFixture(false)]
[TestFixture(true)]
public class MsdfTextTests(bool polar)
{
    private const int Slots = 64;
    private static readonly int[] Advance = Enumerable.Repeat(BitConverter.SingleToInt32Bits(1f), 256).ToArray();

    private string ShaderPath => Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../vl/shaders/rendering",
        polar ? "FuseCommonAsciFontPolar.sdsl" : "FuseCommonAsciFont.sdsl");

    [Test]
    public void StrideCanParseTheTextMixin()
    {
        Stride.Shaders.Parser.StrideShaderParser.Parse(File.ReadAllText(ShaderPath), Path.GetFileName(ShaderPath));
    }

    // Compile the actual SDSL functions as a single D3D11 group. Barriers separate reset, writes and readback.
    private float[] Run(string body)
    {
        var text = File.ReadAllText(ShaderPath);
        var end = text.LastIndexOf('}');
        var functions = text[(text.IndexOf('{') + 1)..end];
        var shader = $$"""
            {{functions}}
            StructuredBuffer<float> advances : register(t0);
            StructuredBuffer<int> letters : register(t1);
            StructuredBuffer<int2> ranges : register(t2);
            RWStructuredBuffer<float4> outputData : register(u0);
            RWStructuredBuffer<int> counts : register(u1);
            RWStructuredBuffer<int> indices : register(u2);
            RWStructuredBuffer<float2> centers : register(u3);
            RWStructuredBuffer<float> rotations : register(u4);
            RWStructuredBuffer<int> glyphs : register(u5);
            RWStructuredBuffer<int> parents : register(u6);
            [numthreads({{Slots}}, 1, 1)]
            void main(uint lane : SV_GroupIndex)
            {
                if (lane == 0) counts[0] = 0;
                glyphs[lane] = -1;
                parents[lane] = -1;
                indices[lane] = -1;
                DeviceMemoryBarrierWithGroupSync();
                {{body}}
                DeviceMemoryBarrierWithGroupSync();
                outputData[lane] = float4(counts[0], indices[lane], glyphs[lane], parents[lane]);
            }
            """;
        return ShaderTestRunner.RunInt32Inputs(shader, Slots, Advance,
            [([65, 252, 255, 8364, -1], 4), ([0, 3, 3, 5, 1, 1, -1, 1, 2, 1, 1, 6], 8)],
            (1, 4), (Slots, 4), (Slots, 8), (Slots, 4), (Slots, 4), (Slots, 4));
    }

    private string Buffers => polar
        ? "counts, indices, centers, rotations, glyphs, parents"
        : "counts, indices, centers, glyphs, parents";

    [TestCase(0, 0)]
    [TestCase(1, 1)]
    [TestCase(23, 23)]
    [TestCase(64, 64)]
    public void IndirectDrawCountIncludesOnlyReservedGlyphs(int capacity, int expected)
    {
        var rotation = polar ? ", 0.0" : "";
        var data = Run($"EmitGlyph({Buffers}, (int)lane, {capacity}, 65, float2(0,0){rotation});");
        Assert.That(data[0], Is.EqualTo(expected));
        var owners = Enumerable.Range(0, expected).Select(i => (int)data[4 * i + 3]).ToArray();
        Assert.That(owners, Is.Unique);
        Assert.That(owners, Is.All.InRange(0, Slots - 1));
        for (var i = 0; i < Slots; i++)
        {
            Assert.That(data[4 * i + 1], Is.EqualTo(i < expected ? i : -1));
            Assert.That(data[4 * i + 2], Is.EqualTo(i < expected ? 65 : -1));
        }
    }

    private string Origin => polar ? "float2(0,0), 2.0, 0.0" : "float2(0,0)";

    private string Format(string function, string arguments)
    {
        var data = Run($$"""
            if (lane == 0)
            {
                {{(polar ? "float" : "float2")}} nextPen;
                {{function}}({{Buffers}}, 0, {{Slots}}, advances, 1.0, {{arguments}}, nextPen);
            }
            """);
        Assert.That(data[0], Is.InRange(0, Slots));
        return new string(Enumerable.Range(0, (int)data[0]).Select(i => (char)data[i * 4 + 2]).ToArray());
    }

    [TestCase(255, "ÿ")]
    [TestCase(-1, "?")]
    [TestCase(8364, "?")]
    public void CharacterUsesTheAvailableAtlas(int code, string expected) =>
        Assert.That(Format("EmitChar", $"{code}, {Origin}"), Is.EqualTo(expected));

    [TestCase(0, "Aüÿ")]
    [TestCase(1, "??")]
    [TestCase(2, "")] // empty
    [TestCase(3, "")] // negative start
    [TestCase(4, "")] // reversed
    [TestCase(5, "")] // beyond the glyph buffer
    [TestCase(-1, "")]
    [TestCase(6, "")]
    public void WordRangesAreHalfOpenAndBounded(int word, string expected) =>
        Assert.That(Format("EmitString", $"letters, ranges, {word}, {Origin}"), Is.EqualTo(expected));

    // Fetch the unit advance at runtime so the compiler exercises both loops even when the expected count is 0 or 1.
    [TestCase("1.9999", 3, "2.000")]
    [TestCase("2.5", 0, "3")]
    [TestCase("2.5", -1, "3")]
    [TestCase("0.25", 10, "0.250000000")]
    public void FractionDigitsStayInRange(string value, int digits, string expected) =>
        Assert.That(Format("EmitFloat_VarInt_FixedFrac", $"{value} * advances[0], {digits} + (int)advances[0] - 1, {Origin}"), Is.EqualTo(expected));

    [TestCase("(-2147483647 - 1)", "-2147483648")]
    [TestCase("2147483647", "2147483647")]
    [TestCase("-42", "-0042")]
    public void SignedIntegersKeepEveryDigit(string value, string expected) =>
        Assert.That(Format("EmitInt_VarDigits", $"{value}, {Origin}, 4, true"), Is.EqualTo(expected));
}
