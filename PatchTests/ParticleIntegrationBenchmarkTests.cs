using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Runtime.InteropServices;
using NUnit.Framework;
using SharpDX.Direct3D;
using SharpDX.Direct3D11;
using SharpDX.D3DCompiler;
using Buffer = SharpDX.Direct3D11.Buffer;

namespace PatchTests;

public partial class ParticleIntegrationTests
{
    [TestCase(1 << 20)]
    [TestCase(1 << 22)]
    [Explicit("Requires a D3D11 hardware device. Timing is diagnostic only.")]
    public void IntegrationGpuTimings(int count)
    {
        const int batch = 8, rounds = 31;
        using var device = new Device(DriverType.Hardware);
        using var dxgi = device.QueryInterface<SharpDX.DXGI.Device>();
        using var adapter = dxgi.Adapter;
        Console.WriteLine($"{adapter.Description.Description}, {count} particles, {batch} dispatches per sample");
        var context = device.ImmediateContext;

        // Both float4s are consumed again on the next step. Mass is stored in position.w.
        var data = new float[count * 8];
        var random = new Random(47);
        for (int i = 0; i < data.Length; i += 8)
        {
            for (int j = 0; j < 7; j++) data[i + j] = 2 * random.NextSingle() - 1;
            data[i + 3] = 0.5f + random.NextSingle();
        }
        using var initial = Buffer.Create(device, BindFlags.ShaderResource, data, 0,
            ResourceUsage.Default, CpuAccessFlags.None, ResourceOptionFlags.BufferStructured, 32);
        using var particles = new Buffer(device, data.Length * sizeof(float), ResourceUsage.Default,
            BindFlags.UnorderedAccess, CpuAccessFlags.None, ResourceOptionFlags.BufferStructured, 32);
        using var view = new UnorderedAccessView(device, particles);
        using var interval = new Query(device, new QueryDescription { Type = QueryType.TimestampDisjoint });
        using var start = new Query(device, new QueryDescription { Type = QueryType.Timestamp });
        using var end = new Query(device, new QueryDescription { Type = QueryType.Timestamp });

        T Read<T>(Query query) where T : struct
        {
            long until = Stopwatch.GetTimestamp() + 5 * Stopwatch.Frequency;
            while (true)
            {
                if (context.GetData(query, AsynchronousFlags.DoNotFlush, out T value)) return value;
                if (Stopwatch.GetTimestamp() > until) throw new TimeoutException("GPU timestamp unavailable");
                Thread.Sleep(1);
            }
        }

        using var resources = new SharpDX.DisposeCollector();
        var kernels = new List<(string Name, ComputeShader Kernel, List<double> Times)>();
        using var staging = new Buffer(device, 32, ResourceUsage.Staging, BindFlags.None, CpuAccessFlags.Read,
            ResourceOptionFlags.None, 0);
        foreach (var mode in new[] { "EulerAccel", "RungeKutta2Accel", "RungeKutta4Accel",
                     "VerletAccel", "LeapFrogAccel", "RungeKutta2Forward", "RungeKutta4Forward" })
        foreach (var terms in new[] { 0, 4, 16 })
        {
            // The trigonometric field has the same cost per sample for all modes.
            var field = terms != 0
                ? $$"""
                  float3 f = 0;
                  [unroll] for (int k = 1; k <= {{terms}}; k++)
                  {
                      f += sin(p.yzx * k + cos(p.zxy * (k + 1))) / k;
                  }
                  return f;
                  """
                : mode.EndsWith("Forward", StringComparison.Ordinal) ? "return 3 * float3(-p.y, p.x, 0);" : "return -9 * p;";
            var body = IntegrationBody(mode);
            var source = $$"""
                struct Particle { float4 position; float4 velocity; };
                RWStructuredBuffer<Particle> particles : register(u0);
                float3 sampleField(float3 p, float3 v, float t) { {{field}} }
                [numthreads(128,1,1)]
                void main(uint3 id : SV_DispatchThreadID)
                {
                    Particle p = particles[id.x];
                    float3 arg_0 = p.position.xyz, arg_1 = p.velocity.xyz;
                    float arg_2 = 1.0 / 60, arg_3 = p.position.w, t = 0;
                    {{body}}
                    p.position.xyz = arg_0;
                    p.velocity.xyz = arg_1;
                    particles[id.x] = p;
                }
                """;
            using var code = ShaderBytecode.Compile(source, "main", "cs_5_0", ShaderFlags.OptimizationLevel3);
            var shader = resources.Collect(new ComputeShader(device, code.Bytecode));
            // Check the first particle after the entire batch against an independent
            // WARP invocation before accepting timings for this shader.
            var reference = $$"""
                StructuredBuffer<float4> inputData : register(t0);
                RWStructuredBuffer<float4> outputData : register(u0);
                float3 sampleField(float3 p, float3 v, float t) { {{field}} }
                [numthreads(1,1,1)]
                void main()
                {
                    float3 arg_0 = inputData[0].xyz, arg_1 = inputData[1].xyz;
                    float arg_2 = 1.0 / 60, arg_3 = inputData[0].w, t = 0;
                    [loop] for (int step = 0; step < {{batch + 1}}; step++)
                    {
                        {{body}}
                    }
                    outputData[0] = float4(arg_0, arg_3);
                    outputData[1] = float4(arg_1, inputData[1].w);
                }
                """;
            var expected = ShaderTestRunner.RunFloat4(reference, 2, data[..8]);
            Prepare(shader);
            for (int step = 0; step < batch; step++) context.Dispatch(count / 128, 1, 1);
            context.ComputeShader.SetUnorderedAccessView(0, null);
            context.CopySubresourceRegion(particles, 0, new ResourceRegion(0, 0, 0, 32, 1, 1), staging, 0);
            var actual = new float[8];
            var mapped = context.MapSubresource(staging, 0, MapMode.Read, MapFlags.None);
            try { Marshal.Copy(mapped.DataPointer, actual, 0, actual.Length); }
            finally { context.UnmapSubresource(staging, 0); }
            Assert.That(actual, Is.EqualTo(expected).Within(0.0001f), mode);
            var name = terms == 0 ? "linear" : $"trig{terms}";
            kernels.Add(($"{mode} {name}", shader, new List<double>()));
        }

        void Prepare(ComputeShader kernel)
        {
            context.CopyResource(initial, particles);
            context.ComputeShader.SetUnorderedAccessView(0, view);
            context.ComputeShader.Set(kernel);
            // Keep the buffer reset and the first access outside the timed interval.
            context.Dispatch(count / 128, 1, 1);
        }

        // Interleave modes to distribute clock changes and background activity.
        var order = Enumerable.Range(0, kernels.Count).ToArray();
        for (int round = -4; round < rounds; round++)
        {
            random.Shuffle(order);
            foreach (int i in order)
            {
                var (_, kernel, times) = kernels[i];
                Prepare(kernel);
                context.Begin(interval);
                context.End(start);
                for (int step = 0; step < batch; step++) context.Dispatch(count / 128, 1, 1);
                context.End(end);
                context.End(interval);
                context.ComputeShader.SetUnorderedAccessView(0, null);
                context.Flush();
                var clock = Read<QueryDataTimestampDisjoint>(interval);
                var elapsed = Read<long>(end) - Read<long>(start);
                if (round >= 0 && !clock.Disjoint && clock.Frequency > 0 && elapsed > 0)
                    times.Add(1e6 * elapsed / clock.Frequency / batch);
            }
        }
        context.ComputeShader.Set(null);
        foreach (var (name, _, times) in kernels)
        {
            Assert.That(times.Count, Is.GreaterThanOrEqualTo(rounds / 2), name);
            times.Sort();
            double P(double p) => times[(int)Math.Round((times.Count - 1) * p)];
            Console.WriteLine(FormattableString.Invariant(
                $"{name} n={times.Count} us/dispatch p10={P(0.1):F2} median={P(0.5):F2} p90={P(0.9):F2}"));
        }
    }
}
