using System.Runtime.InteropServices;
using SharpDX.Direct3D;
using SharpDX.Direct3D11;
using SharpDX.D3DCompiler;
using Buffer = SharpDX.Direct3D11.Buffer;

namespace PatchTests;

internal static class ShaderTestRunner
{
    // One compute invocation writing an RWStructuredBuffer<float4> at u0.
    public static float[] RunFloat4(string shader, int count)
    {
        using var compiled = ShaderBytecode.Compile(shader, "main", "cs_5_0", ShaderFlags.WarningsAreErrors);
        using var device = new Device(DriverType.Warp);
        using var kernel = new ComputeShader(device, compiled.Bytecode);
        var bytes = count * 4 * sizeof(float);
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
        var actual = new float[count * 4];
        var read = context.MapSubresource(staging, 0, MapMode.Read, MapFlags.None);
        try { Marshal.Copy(read.DataPointer, actual, 0, actual.Length); }
        finally { context.UnmapSubresource(staging, 0); }
        return actual;
    }
}
