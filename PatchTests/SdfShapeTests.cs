using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using NUnit.Framework;
using SharpDX.Direct3D;
using SharpDX.Direct3D11;
using SharpDX.D3DCompiler;
using Buffer = SharpDX.Direct3D11.Buffer;

namespace PatchTests;

[TestFixture]
public class SdfShapeTests
{
    // Follow the saved VL wiring across cache boundaries without relying on node IDs or layout.
    private sealed class SdfGraph
    {
        private readonly XElement patch;
        private readonly Dictionary<string, XElement> elements;
        private readonly Dictionary<string, string> drivers;

        public SdfGraph(string process, string function)
        {
            var file = Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../vl/Fuse.SDF.vl");
            patch = XDocument.Load(file).Descendants("Node").Single(n => (string)n.Attribute("Name") == process
                && n.Descendants("Pad").Any(p => (string)p.Attribute("Value") == function)
                && n.Elements("Patch").Elements("Patch").Elements("Pin").Any(p => (string)p.Attribute("Name") == "~Domain"
                    && p.Descendants("Choice").Any(c => (string)c.Attribute("Name") == "Vector3"))).Element("Patch");
            elements = patch.Descendants().Where(e => e.Attribute("Id") != null).ToDictionary(e => e.Attribute("Id").Value);
            drivers = patch.Elements("Link").Select(l => l.Attribute("Ids").Value.Split(','))
                .ToDictionary(ids => ids[^1], ids => ids[0]);
        }

        public XElement Update => patch.Elements("Patch").Single(p => (string)p.Attribute("Name") == "Update");

        public XElement Source(XElement owner, string input)
        {
            var pin = owner.Elements("Pin").Single(p => (string)p.Attribute("Name") == input);
            do
            {
                pin = elements[drivers[pin.Attribute("Id").Value]];
            } while (pin.Name == "ControlPoint");
            return pin;
        }

        public static string Operation(XElement pin) => pin.Parent.Element(XName.Get("NodeReference", "property"))
            .Elements("Choice").Last().Attribute("Name").Value;
    }

    [Test]
    public void BezierDistanceUsesThe3DViewerAndPhaseStaysSeparate()
    {
        var graph = new SdfGraph("BezierSDF", "fBezier");
        var distance = graph.Source(graph.Update, "Output");
        Assert.That(SdfGraph.Operation(distance), Is.EqualTo("SetViewerID"));
        Assert.That(SdfGraph.Operation(graph.Source(distance.Parent, "Viewer ID")), Is.EqualTo("SDF3DViewerID"));
        var subtract = graph.Source(distance.Parent, "Input");
        Assert.That(SdfGraph.Operation(subtract), Is.EqualTo("-"));
        var phase = graph.Source(graph.Update, "Phase");
        Assert.That((string)phase.Attribute("Name"), Is.EqualTo("y"));
        Assert.That(graph.Source(subtract.Parent, "Input").Parent, Is.SameAs(phase.Parent));
    }

    [Test]
    public void MandelboxPassesOnlyJuliaXyzToTheThreeComponentShader()
    {
        var graph = new SdfGraph("MandelboxSDF", "fMandelbox");
        var mixin = graph.Source(graph.Update, "Output").Parent;
        var xyz = graph.Source(mixin, "Argument 4");
        Assert.That((string)xyz.Attribute("Name"), Is.EqualTo("xyz"));
        var julia = graph.Source(xyz.Parent, "value");
        Assert.That(julia.Parent, Is.SameAs(graph.Update));
        Assert.That((string)julia.Attribute("Name"), Is.EqualTo("Julia"));
        Assert.That(julia.Descendants("Choice").Any(c => (string)c.Attribute("Name") == "Vector4"), Is.True);
    }

    // Compile the actual SDSL function bodies without the surrounding Stride mixin.
    private static string Function(string source, string signature)
    {
        var match = Regex.Match(source, signature + @"\s*\{[^{}]*\}");
        Assert.That(match.Success, Is.True, signature);
        return match.Value;
    }

    [Test]
    public void VolumeSizesControlAllThreeAxes()
    {
        var root = Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../..", "vl", "shaders");
        var sdf = File.ReadAllText(Path.Combine(root, "FuseCommonSDF.sdsl"));
        var math = File.ReadAllText(Path.Combine(root, "math", "FuseCoreMath.sdsl"));
        var shader = Function(math, @"float dot2\(\s*in float3 v\s*\)") +
                     Function(sdf, @"float fTriangle\(\s*float3 p,[^)]*\)") +
                     Function(sdf, @"float fPyramid\(float3 p, float3 \w+\)") +
                     Function(sdf, @"float fOctahedron\(float3 p, float3 \w+\)") + @"
            RWStructuredBuffer<float> distances : register(u0);
            [numthreads(1,1,1)]
            void main()
            {
                float3 size = float3(2, 3, 4);
                distances[0] = fPyramid(float3(0, 3, 0), size);
                distances[1] = fPyramid(float3(-1, 1.5, 0), size);
                distances[2] = fPyramid(float3(0, 1.5, 2), size);
                distances[3] = fPyramid(float3(0, -1, 0), size);
                distances[4] = fPyramid(float3(0, 0.25, 0), size);
                distances[5] = fPyramid(float3(5, 0, -8), size);
                distances[6] = fOctahedron(float3(-2, 0, 0), size);
                distances[7] = fOctahedron(float3(0, 3, 0), size);
                distances[8] = fOctahedron(float3(0, 0, -4), size);
                distances[9] = fOctahedron(float3(0, 1.5, 2), size);
                distances[10] = fOctahedron(float3(0, 0, 5), size);
                distances[11] = fOctahedron(float3(0, 0, 0), size);
            }";

        // The distance from the origin to x/2 + y/3 + z/4 = 1 is 12/sqrt(61).
        float[] expected = [0, 0, 0, 1, -0.25f, 5, 0, 0, 0, 0, 1, -12 / MathF.Sqrt(61)];
        AssertShaderResults(shader, expected);
    }

    [TestCase(typeof(Fuse.Domain.DomainRepeat2D), 2)]
    [TestCase(typeof(Fuse.Domain.DomainRepeat3D), 3)]
    public void WrapAndMirrorUseTheSpacingOfEachSelectedAxis(Type modes, int dimension)
    {
        var root = Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../..", "vl");
        var graph = XDocument.Load(Path.Combine(root, "Fuse.Domain.vl"));
        var repeat = graph.Descendants("Node").Single(n => (string)n.Attribute("Name") == "DomainRepeat"
            && n.Descendants("Pad").Any(p => (string)p.Attribute("Value") == modes.Name));
        string Pad(string comment) => (string)repeat.Descendants("Pad")
            .Single(p => (string)p.Attribute("Comment") == comment).Attribute("Value");
        Assert.That(repeat.Descendants().Any(n => (string)n.Attribute("Kind") == "OperationCallFlag"
            && (string)n.Attribute("Name") == "TemplateValues"), Is.True, "DomainRepeat must use the tested mode table.");
        var template = Pad("codeTemplate");
        var calls = Pad("Repeat").ReplaceLineEndings().Split(Environment.NewLine);
        Assert.That(calls.Length, Is.EqualTo(Enum.GetNames(modes).Length));

        var domain = File.ReadAllText(Path.Combine(root, "shaders/domain/FuseCoreDomain.sdsl"));
        var functions = new StringBuilder("#define mod(x, y) (x - y * floor((x) / y))\n");
        foreach (var op in new[] { "pMod1", "pModMirror1", "pMod2", "pModMirror2", "pMod3" })
            functions.AppendLine(Function(domain, $@"float[23]? {op}\([^)]*\)"));

        // The same point must land in different cells for X, Y and Z.
        float[] position = [5.25f, -7.25f, 9.25f];
        float[] size = [2, 3, 5];
        var expected = new List<float>();
        var axes = "xyz"[..dimension];
        var main = new StringBuilder($@"
            RWStructuredBuffer<float> results : register(u0);
            [numthreads(1,1,1)]
            void main() {{
                float{dimension} pos = float3(5.25, -7.25, 9.25).{axes};
                float{dimension} size = float3(2, 3, 5).{axes};
                float{dimension} p, cell;");
        foreach (Enum mode in Enum.GetValues(modes))
        {
            var name = mode.ToString();
            if (!name.StartsWith("Wrap") && !name.StartsWith("Mirror")) continue;
            functions.AppendLine(template.Replace("${signature}", name)
                .Replace("${REPEAT}", calls[Convert.ToInt32(mode)]));
            main.AppendLine($"p = {name}(pos, size, cell);");
            for (var i = 0; i < dimension; i++)
            {
                var active = name.Contains("XYZ"[i]);
                var index = active ? MathF.Floor(position[i] / size[i] + 0.5f) : 0;
                var value = position[i] - index * size[i];
                if (active && name.StartsWith("Mirror") && index % 2 == 0) value = -value;
                main.AppendLine($"results[{expected.Count}] = p[{i}];");
                expected.Add(value);
                main.AppendLine($"results[{expected.Count}] = cell[{i}];");
                expected.Add(index);
            }
        }
        AssertShaderResults(functions.ToString() + main + "}", expected.ToArray());
    }

    [Test]
    public void PolarRepeatKeepsTheOriginInCellZero()
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../vl/shaders/domain/FuseCoreDomain.sdsl");
        var shader = "#define PI 3.14159265358979323846\n"
            + Function(File.ReadAllText(path), @"float pModPolar\([^)]*\)") + @"
            RWStructuredBuffer<float> results : register(u0);
            [numthreads(1,1,1)]
            void main(uint3 id : SV_DispatchThreadID)
            {
                float2 p = id.xy;
                results[0] = pModPolar(p, 6);
                results[1] = p.x;
                results[2] = p.y;
            }";
        AssertShaderResults(shader, [0, 0, 0]);
    }

    private static void AssertShaderResults(string shader, float[] expected)
    {
        using var compiled = ShaderBytecode.Compile(shader, "main", "cs_5_0", ShaderFlags.WarningsAreErrors);
        using var device = new Device(DriverType.Warp);
        using var kernel = new ComputeShader(device, compiled.Bytecode);
        var bytes = expected.Length * sizeof(float);
        using var output = new Buffer(device, bytes, ResourceUsage.Default, BindFlags.UnorderedAccess,
            CpuAccessFlags.None, ResourceOptionFlags.BufferStructured, sizeof(float));
        using var view = new UnorderedAccessView(device, output);
        using var staging = new Buffer(device, bytes, ResourceUsage.Staging, BindFlags.None,
            CpuAccessFlags.Read, ResourceOptionFlags.None, 0);
        var context = device.ImmediateContext;
        context.ComputeShader.Set(kernel);
        context.ComputeShader.SetUnorderedAccessView(0, view);
        context.Dispatch(1, 1, 1);
        context.CopyResource(output, staging);
        var actual = new float[expected.Length];
        var read = context.MapSubresource(staging, 0, MapMode.Read, MapFlags.None);
        try { Marshal.Copy(read.DataPointer, actual, 0, actual.Length); }
        finally { context.UnmapSubresource(staging, 0); }
        Assert.That(actual, Is.EqualTo(expected).Within(1e-5f));
    }
}
