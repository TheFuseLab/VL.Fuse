using System.IO;
using System.Linq;
using System.Xml.Linq;
using System.Runtime.InteropServices;
using NUnit.Framework;
using SharpDX.Direct3D;
using SharpDX.Direct3D11;
using SharpDX.D3DCompiler;
using Buffer = SharpDX.Direct3D11.Buffer;

namespace PatchTests;

[TestFixture]
public class CameraVariableTests
{
    [Test]
    public void CameraNodesReadTheirOwnStageVariables()
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../vl/Fuse.Core.vl");
        var document = XDocument.Load(path);
        foreach (var name in new[] { "NearClipPlane", "FarClipPlane", "ZProjection", "ViewSize", "AspectRatio" })
        {
            var node = document.Descendants("Node").Single(n => (string)n.Attribute("Name") == name);
            var input = node.Descendants("Node").Single(n =>
                n.Descendants("Choice").Any(c => (string)c.Attribute("Name") == "DefaultIn"));

            string ConnectedValue(string pin)
            {
                var target = (string)input.Elements("Pin").Single(p => (string)p.Attribute("Name") == pin).Attribute("Id");
                var link = node.Descendants("Link").Select(l => ((string)l.Attribute("Ids")).Split(','))
                    .Single(ids => ids[^1] == target);
                return (string)node.Descendants("Pad").Single(p => (string)p.Attribute("Id") == link[0]).Attribute("Value");
            }

            Assert.That(ConnectedValue("Mixin"), Is.EqualTo("Camera"), name);
            Assert.That(ConnectedValue("name"), Is.EqualTo(name), name);
            if (name is "ViewSize" or "AspectRatio") continue;

            // The mixin's argument list is untyped. Without a typed connection
            // DefaultIn cannot infer T, and the graph silently emits zero.
            var output = (string)input.Elements("Pin").Single(p => (string)p.Attribute("Name") == "Output").Attribute("Id");
            var connection = node.Descendants("Link").Select(l => ((string)l.Attribute("Ids")).Split(','))
                .Single(ids => ids[0] == output);
            var typedValue = node.Descendants("Pad").Single(p => (string)p.Attribute("Id") == connection[^1]);
            var types = typedValue.Descendants("Choice").Select(c => (string)c.Attribute("Name"));
            Assert.That(types, Is.EqualTo(new[] { "ShaderNode", name == "ZProjection" ? "Vector2" : "Float32" }), name);
        }
    }

    [Test]
    public void CameraDepthUsesStandardProjectionsAndPreservesSuppliedValues()
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../vl/shaders/FuseCameraDepth.sdsl");
        var sdf = File.ReadAllText(path);
        Assert.That(sdf.TrimEnd(), Does.EndWith("};"), "Stride requires a terminated shader declaration.");
        var shader = sdf[(sdf.IndexOf('{') + 1)..sdf.LastIndexOf('}')] + @"
            RWStructuredBuffer<float4> outputValues : register(u0);
            float4 readDepth(float4x4 projection, float4 supplied)
            {
                return float4(fuseNearClipPlane(supplied.x, projection),
                              fuseFarClipPlane(supplied.y, projection),
                              fuseZProjection(supplied.zw, projection));
            }
            [numthreads(1,1,1)]
            void main()
            {
                float4 defaults = float4(1, 100, 0, 0);
                float4x4 p = float4x4(1,0,0,0, 0,1,0,0, 0,0,-1.25,-1, 0,0,-2.5,0);
                outputValues[0] = readDepth(p, defaults);
                outputValues[1] = readDepth(p, float4(0.5, 50, 1.01, -0.505));
                p._33 = -0.125;
                p._34 = 0;
                p._43 = -0.25;
                p._44 = 1;
                outputValues[2] = readDepth(p, defaults);
                p._33 = 1;
                p._43 = 0;
                outputValues[3] = readDepth(p, defaults);
                p._33 = -1;
                p._34 = -1;
                p._43 = -0.5;
                p._44 = 0;
                outputValues[4] = readDepth(p, defaults);
            }";

        float[] expected = [
            2, 10, 1.25f, -2.5f,          // Perspective
            0.5f, 50, 1.01f, -0.505f,     // Supplied by the renderer
            2, 10, 1.25f, -2.5f,          // Orthographic
            1, 100, 0, 0,                 // No projection
            0.5f, 100, 1, -0.5f           // Infinite far plane
        ];
        using var compiled = ShaderBytecode.Compile(shader, "main", "cs_5_0", ShaderFlags.WarningsAreErrors);
        using var device = new Device(DriverType.Warp);
        using var kernel = new ComputeShader(device, compiled.Bytecode);
        var bytes = expected.Length * sizeof(float);
        using var output = new Buffer(device, bytes, ResourceUsage.Default, BindFlags.UnorderedAccess,
            CpuAccessFlags.None, ResourceOptionFlags.BufferStructured, 4 * sizeof(float));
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
