using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using NUnit.Framework;
using SharpDX.Direct3D;
using SharpDX.Direct3D11;
using SharpDX.D3DCompiler;
using Buffer = SharpDX.Direct3D11.Buffer;

namespace PatchTests;

[TestFixture]
public class SdfShapeTests
{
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
