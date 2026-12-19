using System.Linq;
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

    // A 4x4x4 volume for each input, with each x profile repeated over Y and Z.
    public static float[] RunWithVolumes(string shader, params (int Channels, System.Func<int, float[]> Values)[] volumes)
        => Run<float>(shader, 1, null, 4 * sizeof(float), 1, [], bind: (device, resources) =>
        {
            void Bind(int index, int channels, System.Func<int, float[]> values)
            {
                var data = Enumerable.Range(0, 64).SelectMany(i => values(i % 4)).ToArray();
                var pitch = 4 * channels * sizeof(float);
                using var stream = SharpDX.DataStream.Create(data, true, false);
                var texture = resources.Collect(new Texture3D(device, new Texture3DDescription
                {
                    Width = 4, Height = 4, Depth = 4, MipLevels = 1,
                    Format = channels == 1 ? SharpDX.DXGI.Format.R32_Float : SharpDX.DXGI.Format.R32G32B32A32_Float,
                    BindFlags = BindFlags.ShaderResource, Usage = ResourceUsage.Immutable
                }, new[] { new SharpDX.DataBox(stream.DataPointer, pitch, 4 * pitch) }));
                device.ImmediateContext.ComputeShader.SetShaderResource(index,
                    resources.Collect(new ShaderResourceView(device, texture)));
            }
            for (var i = 0; i < volumes.Length; i++)
                Bind(i, volumes[i].Channels, volumes[i].Values);
            var sampler = SamplerStateDescription.Default();
            sampler.Filter = Filter.MinMagMipLinear;
            device.ImmediateContext.ComputeShader.SetSampler(0, resources.Collect(new SamplerState(device, sampler)));
        });

    private static float[] Run<T>(string shader, int count, T[] input, int strideBytes, int groups,
        (int Elements, int Stride)[] scratch, (int[] Values, int Stride)[] additionalInputs = null,
        System.Action<Device, SharpDX.DisposeCollector> bind = null) where T : unmanaged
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
