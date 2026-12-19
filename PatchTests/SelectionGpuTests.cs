using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Fuse;
using Fuse.compute;
using NUnit.Framework;
using SharpDX.Direct3D;
using SharpDX.Direct3D11;
using SharpDX.D3DCompiler;
using VL.App.ConsoleHost;
using VL.Core;
using Buffer = SharpDX.Direct3D11.Buffer;

namespace PatchTests;

[TestFixture]
[Apartment(ApartmentState.STA)]
public class SelectionGpuTests
{
    [Test]
    public void ReplacingDrawArgumentsRetiresOnlyTheObsoleteMesh()
    {
        using var device = Stride.Graphics.GraphicsDevice.New();
        var owner = new object();
        using var first = Stride.Graphics.Buffer.New(device, 20, Stride.Graphics.BufferFlags.ArgumentBuffer);
        using var second = Stride.Graphics.Buffer.New(device, 20, Stride.Graphics.BufferFlags.ArgumentBuffer);
        using var replacement = Stride.Graphics.Buffer.New(device, 20, Stride.Graphics.BufferFlags.ArgumentBuffer);
        Stride.Rendering.Mesh Draw(Stride.Graphics.Buffer args) =>
            Fuse.Rendering.VertexIdMesh.ForOwner(owner, device, drawArgs: args);

        var old = Draw(first);
        var other = Draw(second);
        var dummy = old.Draw.VertexBuffers[0].Buffer;
        Assert.That(other, Is.Not.SameAs(old));
        Assert.That(Draw(first), Is.SameAs(old));
        first.Dispose();
        var current = Draw(replacement);
        Assert.That(dummy.IsDisposed, Is.True);
        Assert.That(Draw(first), Is.Null);
        Assert.That(Draw(second), Is.SameAs(other));
        Assert.That(other.Draw.VertexBuffers[0].Buffer.IsDisposed, Is.False);
        Assert.That(Draw(replacement), Is.SameAs(current));
        Assert.That(replacement.IsDisposed, Is.False);
        second.Dispose();
        replacement.Dispose();
        Assert.That(Draw(second), Is.Null);
        Assert.That(current.Draw.VertexBuffers, Is.Empty);
    }

    [Test]
    public void RebindingRetiresTheOldGpuBuffersAndResetsConsumers()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        using var device = Stride.Graphics.GraphicsDevice.New();
        using var resource = Stride.Graphics.Buffer.New(device, 1024, 4,
            Stride.Graphics.BufferFlags.StructuredBuffer | Stride.Graphics.BufferFlags.ShaderResource);
        using var producer = new SelectIndices(NodeContext.CurrentRoot);
        producer.Update(new ConstantValue<bool>(true), out _, out var selection);
        var owner = new object();
        selection.BindProducer(owner, resource, 256, 1);
        var header = selection.Header.BufferValue;
        var ids = selection.Indices.BufferValue;
        var arguments = selection.Arguments;
        selection.BindProducer(owner, resource, 256, 1);
        Assert.That(selection.Indices.BufferValue, Is.SameAs(ids));
        Assert.That(selection.Arguments, Is.SameAs(arguments));
        var version = selection.Lifetime.Version;
        selection.Lifetime.Publish(owner);
        selection.BindProducer(owner, resource, 31, 2);
        Assert.That(header.IsDisposed && ids.IsDisposed && arguments.IsDisposed, Is.True);
        Assert.That(selection.Lifetime.Ready, Is.False);
        Assert.That(selection.Indices.BufferValue.ElementCount, Is.EqualTo(31));
        selection.Lifetime.Publish(owner);
        Assert.That(selection.Lifetime.CanRead(version, resource, 31, 2), Is.False);
        var smaller = selection.Indices.BufferValue;
        selection.BindProducer(owner, null, 0, 3);
        Assert.That(smaller.IsDisposed, Is.True);
        Assert.That(selection.Arguments, Is.Null);
        Assert.That(selection.Lifetime.Ready, Is.False);
        selection.BindProducer(owner, resource, 256, 4);
        var restored = selection.Indices.BufferValue;
        Assert.That(restored.ElementCount, Is.EqualTo(256));
        selection.ReleaseProducer(owner);
        Assert.That(restored.IsDisposed, Is.True);
        Assert.That(resource.IsDisposed, Is.False);
    }

    [Test]
    public void StrideCanParseTheIndirectArgumentBuilder()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        BufferInput<int> Input() => new(c.NextSubContext(), new BufferTypeTracker<int>(null, BufferType.RW), null);
        var header = Input();
        var output = Input();
        var graph = new SelectionArguments.Build(c.NextSubContext(), header, output, 64);
        var source = $$"""
            shader SelectionArgumentsTest
            {
                RWStructuredBuffer<int> {{header.ID}};
                RWStructuredBuffer<int> {{output.ID}};
                void Build()
                {
                    {{graph.BuildSourceCode()}}
                }
            };
            """;
        Stride.Shaders.Parser.StrideShaderParser.Parse(source, "SelectionArgumentsTest.sdsl");
    }

    // Use the actual producer, argument builder and guarded index shader fragments.
    // Append order is unspecified. Compare per-element hit counts, not list order.
    [TestCase(DriverType.Warp)]
    [TestCase(DriverType.Hardware, Explicit = true)]
    public void MultipleWidthsReadTheSameSelectionAcrossResets(DriverType driver)
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        using var producer = new SelectIndices(c.NextSubContext());
        producer.Update(new ConstantValue<bool>(true), out var stage, out var selection);
        using var device = new Device(driver);
        using var resources = new SharpDX.DisposeCollector();
        var context = device.ImmediateContext;
        const int capacity = 1027;
        Buffer Bind(int slot, int elements)
        {
            var storage = resources.Collect(new Buffer(device, elements * 4, ResourceUsage.Default,
                BindFlags.UnorderedAccess, CpuAccessFlags.None, ResourceOptionFlags.BufferStructured, 4));
            var view = resources.Collect(new UnorderedAccessView(device, storage));
            context.ComputeShader.SetUnorderedAccessView(slot, view);
            return storage;
        }
        var header = Bind(0, 4);
        Bind(1, capacity);
        var converted = Bind(2, 4);
        var hits = Bind(3, capacity);
        using var args = new Buffer(device, 16, ResourceUsage.Default, BindFlags.None,
            CpuAccessFlags.None, ResourceOptionFlags.DrawIndirectArguments, 0);
        int[] Read(Buffer buffer)
        {
            var bytes = buffer.Description.SizeInBytes;
            using var staging = new Buffer(device, bytes, ResourceUsage.Staging, BindFlags.None,
                CpuAccessFlags.Read, ResourceOptionFlags.None, 0);
            context.CopyResource(buffer, staging);
            var result = new int[bytes / 4];
            var read = context.MapSubresource(staging, 0, SharpDX.Direct3D11.MapMode.Read, MapFlags.None);
            try { Marshal.Copy(read.DataPointer, result, 0, result.Length); }
            finally { context.UnmapSubresource(staging, 0); }
            return result;
        }

        var output = new BufferInput<int>(c.NextSubContext(), new BufferTypeTracker<int>(null, BufferType.RW), null);
        ComputeShader Compile(int width, string body)
        {
            var shader = $$"""
                RWStructuredBuffer<int> {{selection.Header.ID}} : register(u0);
                RWStructuredBuffer<int> {{selection.Indices.ID}} : register(u1);
                RWStructuredBuffer<int> {{output.ID}} : register(u2);
                RWStructuredBuffer<int> visits : register(u3);
                [numthreads({{width}}, 1, 1)]
                void main(uint3 lane : SV_DispatchThreadID)
                {
                    {{body.Replace("streams.DispatchThreadId", "lane")}}
                }
                """;
            using var code = ShaderBytecode.Compile(shader, "main", "cs_5_0", ShaderFlags.OptimizationLevel3);
            return resources.Collect(new ComputeShader(device, code.Bytecode));
        }

        var consumers = new[] { 64, 256, 127, 1024 }.Select(width =>
        {
            var index = new StructuredFields.CheckedIndex(c.NextSubContext(), new ConstantValue<int>(capacity),
                DispatchPlan.Linear(capacity, 0, 1, width), selection, null, null);
            AbstractShaderNode.ResetBuildSourceCodeCache();
            var reader = Compile(width, index.BuildSourceCode() + $"\nInterlockedAdd(visits[{index.ID}], 1);");
            var build = new SelectionArguments.Build(c.NextSubContext(), selection.Header, output, width);
            AbstractShaderNode.ResetBuildSourceCodeCache();
            return (width, reader, convert: width == 256 ? null : Compile(1, build.BuildSourceCode()));
        }).ToArray();

        // Check the row transition without allocating a multi-gigabyte particle buffer.
        foreach (var (width, _, convert) in consumers.Where(x => x.convert != null))
        {
            int pitch = DispatchPlan.MaxGroups * width;
            foreach (int count in new[] { pitch, pitch + 1, int.MaxValue })
            {
                context.UpdateSubresource(new[] { 0, 1, 1, count }, header);
                context.ComputeShader.Set(convert);
                context.Dispatch(1, 1, 1);
                var groups = DispatchPlan.Linear(count, 0, 1, width).Groups;
                Assert.That(Read(converted), Is.EqualTo(new[] { groups.X, groups.Y, 1, count }));
            }
        }

        AbstractShaderNode.ResetBuildSourceCodeCache();
        var collect = stage.Graph.BuildSourceCode();
        foreach (var (count, stride) in new[] { (capacity, 1), (0, 1), (1, 1), (64, 2), (65, 3), (257, 3), (0, 1) })
        {
            context.UpdateSubresource(new[] { 0, 1, 1, 0 }, header);
            context.UpdateSubresource(new int[capacity], hits);
            context.ComputeShader.Set(Compile(64, $"if (lane.x >= {count * stride}u || lane.x % {stride}u != 0u) return;\n" + collect));
            context.Dispatch((capacity + 63) / 64, 1, 1);
            foreach (var (width, reader, convert) in consumers)
            {
                if (convert != null)
                {
                    context.ComputeShader.Set(convert);
                    context.Dispatch(1, 1, 1);
                }
                context.CopyResource(convert == null ? header : converted, args);
                context.ComputeShader.Set(reader);
                context.DispatchIndirect(args, 0);
                Assert.That(Read(args), Is.EqualTo(new[] { (count + width - 1) / width, 1, 1, count }));
            }
            Assert.That(Read(hits), Is.EqualTo(Enumerable.Range(0, capacity)
                .Select(i => i < count * stride && i % stride == 0 ? consumers.Length : 0)));
        }
    }
}
