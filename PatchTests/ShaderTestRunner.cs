using System.Runtime.InteropServices;
using SharpDX.Direct3D;
using SharpDX.Direct3D11;
using SharpDX.D3DCompiler;
using Buffer = SharpDX.Direct3D11.Buffer;

namespace PatchTests;

internal static class ShaderTestRunner
{
    // RWStructuredBuffer<float4> at u0, optional StructuredBuffer<float4> at t0.
    public static float[] RunFloat4(string shader, int count, float[] input = null, int groups = 1,
        params (int Elements, int Stride)[] scratch)
        => Run(shader, count, input, groups, scratch, null);

    public static float[] RunWithTextures(string shader, int count,
        System.Action<Device, SharpDX.DisposeCollector> bind)
        => Run(shader, count, null, 1, [], bind);

    private static float[] Run(string shader, int count, float[] input, int groups,
        (int Elements, int Stride)[] scratch, System.Action<Device, SharpDX.DisposeCollector> bind)
    {
        using var compiled = ShaderBytecode.Compile(shader, "main", "cs_5_0", ShaderFlags.WarningsAreErrors);
        using var device = new Device(DriverType.Warp);
        using var kernel = new ComputeShader(device, compiled.Bytecode);
        using var buffer = input == null ? null : Buffer.Create(device, BindFlags.ShaderResource, input, 0,
            ResourceUsage.Default, CpuAccessFlags.None, ResourceOptionFlags.BufferStructured, 4 * sizeof(float));
        using var inputView = buffer == null ? null : new ShaderResourceView(device, buffer);
        var bytes = count * 4 * sizeof(float);
        using var output = new Buffer(device, bytes, ResourceUsage.Default, BindFlags.UnorderedAccess,
            CpuAccessFlags.None, ResourceOptionFlags.BufferStructured, 4 * sizeof(float));
        using var view = new UnorderedAccessView(device, output);
        using var staging = new Buffer(device, bytes, ResourceUsage.Staging, BindFlags.None,
            CpuAccessFlags.Read, ResourceOptionFlags.None, 0);
        var context = device.ImmediateContext;
        context.ComputeShader.Set(kernel);
        context.ComputeShader.SetUnorderedAccessView(0, view);
        // Optional scratch buffers at u1 and up for compute functions with multiple resources.
        using var resources = new SharpDX.DisposeCollector();
        for (int i = 0; i < scratch.Length; i++)
        {
            var (elements, stride) = scratch[i];
            var storage = resources.Collect(new Buffer(device, elements * stride, ResourceUsage.Default,
                BindFlags.UnorderedAccess, CpuAccessFlags.None, ResourceOptionFlags.BufferStructured, stride));
            context.ComputeShader.SetUnorderedAccessView(i + 1, resources.Collect(new UnorderedAccessView(device, storage)));
        }
        if (inputView != null) context.ComputeShader.SetShaderResource(0, inputView);
        bind?.Invoke(device, resources);
        context.Dispatch(groups, 1, 1);
        context.CopyResource(output, staging);
        var actual = new float[count * 4];
        var read = context.MapSubresource(staging, 0, MapMode.Read, MapFlags.None);
        try { Marshal.Copy(read.DataPointer, actual, 0, actual.Length); }
        finally { context.UnmapSubresource(staging, 0); }
        return actual;
    }
}
