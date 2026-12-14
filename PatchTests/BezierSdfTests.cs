using System;
using System.IO;
using System.Runtime.InteropServices;
using NUnit.Framework;
using SharpDX.Direct3D;
using SharpDX.Direct3D11;
using SharpDX.D3DCompiler;
using Buffer = SharpDX.Direct3D11.Buffer;

namespace PatchTests;

[TestFixture]
public class BezierSdfTests
{
    [Test]
    public void ClosestPointsOnQuadraticSegments()
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../vl/shaders/FuseCommonSDF.sdsl");
        var sdf = File.ReadAllText(path);
        var start = sdf.IndexOf("// 3 point Bezier", StringComparison.Ordinal);
        var end = sdf.IndexOf("// Strut Lattices", start, StringComparison.Ordinal);
        var shader = sdf[start..end] + @"
            StructuredBuffer<float3> points : register(t0);
            RWStructuredBuffer<float> results : register(u0);
            [numthreads(1,1,1)]
            void main(uint3 id : SV_DispatchThreadID)
            {
                uint i = id.x * 4;
                float3 p = points[i], a = points[i+1], b = points[i+2], c = points[i+3];
                float2 hit = fBezier(p, a, b, c);
                float4 tangent = fBezierTang(p, a, b, c);
                uint k = id.x * 7;
                results[k] = hit.x;
                results[k+1] = hit.y;
                results[k+2] = fBezier(p.xy, a.xy, b.xy, c.xy);
                results[k+3] = tangent.x;
                results[k+4] = tangent.y;
                results[k+5] = tangent.z;
                results[k+6] = tangent.w;
            }";

        // Query, start, control, end. Use runtime inputs to exercise actual shader arithmetic.
        float[] points = [
            0,1,0,          -1,0,0, 0,0,0, 1,0,0,     // straight line
            2,3,4,           2,3,1, 2,3,1, 2,3,1,     // single point
            0.25f,0,0,       0,0,0, 0,0,0, 1,0,0,     // coincident start and control
            0.75f,0,0,       0,0,0, 1,0,0, 1,0,0,     // coincident control and end
            -0.5f,0.25f,2,  -1,1,0, 0,-1,0, 1,1,0,    // B.Y = -A.Y
            0,0.5f,0,       -1,1,0, 0,-1,0, 1,1,0,    // repeated stationary root
            0,1,0,           0,0,0, 1,0,0, 0,0,0,     // endpoint is the closest point
            0.5f,0,0,        0,0,0, 1,0,0, 0,0,0,     // turn on a collinear curve
            0,0,1,          -1,0,0, 0,0,1, 1,0,2,     // straight line in 3D
            0,0.00005f,0,   -1,0,0, 0,0.0001f,0, 1,0,0,
            0.04f,1.115f,0, -1,1,0, 0,-1,0, 1,1,0     // three distinct stationary points
        ];
        // Distance, phase, planar distance, tangent distance and interpolated tangent.
        float[] expected = [
            1,0.5f,1,1,1,0,0,
            3,0,0,3,0,0,0,
            0,0.5f,0,0,0.5f,0,0,
            0,0.5f,0,0,0.5f,0,0,
            2,0.25f,0,2,1,-1,0,
            0.5f,0.5f,0.5f,0.5f,1,0,0,
            1,0,1,1,1,0,0,
            0,0.5f,0,0,0,0,0,
            0,0.5f,0,0,1,0,1,
            0,0.5f,0,0,1,0,0,
            0.89622821f,0.9f,0.89622821f,0.89622821f,1,1.6f,0
        ];
        using var compiled = ShaderBytecode.Compile(shader, "main", "cs_5_0", ShaderFlags.WarningsAreErrors);
        using var device = new Device(DriverType.Warp);
        using var kernel = new ComputeShader(device, compiled.Bytecode);
        using var input = Buffer.Create(device, BindFlags.ShaderResource, points, 0, ResourceUsage.Default,
            CpuAccessFlags.None, ResourceOptionFlags.BufferStructured, 3 * sizeof(float));
        using var inputView = new ShaderResourceView(device, input);
        var bytes = expected.Length * sizeof(float);
        using var output = new Buffer(device, bytes, ResourceUsage.Default, BindFlags.UnorderedAccess,
            CpuAccessFlags.None, ResourceOptionFlags.BufferStructured, sizeof(float));
        using var view = new UnorderedAccessView(device, output);
        using var staging = new Buffer(device, bytes, ResourceUsage.Staging, BindFlags.None,
            CpuAccessFlags.Read, ResourceOptionFlags.None, 0);
        var context = device.ImmediateContext;
        context.ComputeShader.Set(kernel);
        context.ComputeShader.SetShaderResource(0, inputView);
        context.ComputeShader.SetUnorderedAccessView(0, view);
        context.Dispatch(points.Length / 12, 1, 1);
        context.CopyResource(output, staging);
        var actual = new float[expected.Length];
        var read = context.MapSubresource(staging, 0, MapMode.Read, MapFlags.None);
        try { Marshal.Copy(read.DataPointer, actual, 0, actual.Length); }
        finally { context.UnmapSubresource(staging, 0); }
        for (int i = 0; i < actual.Length; i++)
            Assert.That(actual[i], Is.EqualTo(expected[i]).Within(1e-4f), $"Case {i / 7}, component {i % 7}");
    }
}
