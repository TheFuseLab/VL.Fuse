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
        => Run(shader, count, input, 4 * sizeof(float), groups, scratch);

    public static float[] RunInt32Input(string shader, int count, int[] input)
        => Run(shader, count, input, sizeof(int), 1, []);

    public static float[] RunInt32Inputs(string shader, int count, int[] first,
        (int[] Values, int Stride)[] additionalInputs, params (int Elements, int Stride)[] scratch)
        => Run(shader, count, first, sizeof(int), 1, scratch, additionalInputs);

    private static float[] Run<T>(string shader, int count, T[] input, int strideBytes, int groups,
        (int Elements, int Stride)[] scratch, (int[] Values, int Stride)[] additionalInputs = null) where T : unmanaged
    {
        using var compiled = ShaderBytecode.Compile(shader, "main", "cs_5_0", ShaderFlags.WarningsAreErrors);
        using var device = new Device(DriverType.Warp);
        using var kernel = new ComputeShader(device, compiled.Bytecode);
        using var buffer = input == null ? null : Buffer.Create(device, BindFlags.ShaderResource, input, 0,
            ResourceUsage.Default, CpuAccessFlags.None, ResourceOptionFlags.BufferStructured, strideBytes);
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
        // The extra SRVs may have different element widths, e.g. int glyphs and int2 ranges.
        for (int i = 0; i < (additionalInputs?.Length ?? 0); i++)
        {
            var (values, stride) = additionalInputs[i];
            var storage = resources.Collect(Buffer.Create(device, BindFlags.ShaderResource, values, 0,
                ResourceUsage.Default, CpuAccessFlags.None, ResourceOptionFlags.BufferStructured, stride));
            context.ComputeShader.SetShaderResource(i + 1, resources.Collect(new ShaderResourceView(device, storage)));
        }
        context.Dispatch(groups, 1, 1);
        context.CopyResource(output, staging);
        var actual = new float[count * 4];
        var read = context.MapSubresource(staging, 0, MapMode.Read, MapFlags.None);
        try { Marshal.Copy(read.DataPointer, actual, 0, actual.Length); }
        finally { context.UnmapSubresource(staging, 0); }
        return actual;
    }
}
