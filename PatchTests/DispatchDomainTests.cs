using System;
using System.Threading;
using Fuse;
using Fuse.compute;
using Fuse.ComputeSystem;
using NUnit.Framework;
using Stride.Core.Mathematics;
using VL.App.ConsoleHost;
using VL.Core;

namespace PatchTests;

[TestFixture]
[Apartment(ApartmentState.STA)]
public class DispatchDomainTests
{
    [TestCase(0, 5, 7, 0)]
    [TestCase(1, -1, 1, 0)]
    [TestCase(10, 0, 0, 0)]
    [TestCase(10, 0, -1, 0)]
    [TestCase(9, 5, 1073741825, 2)]
    [TestCase(4, int.MaxValue - 1, 1, 1)]
    [TestCase(4, int.MaxValue, 1, 0)]
    [TestCase(int.MaxValue, 0, 1, int.MaxValue)]
    public void VlOffsetStopsBeforeSignedAddressesWrap(int count, int offset, int stride, int expected)
    {
        Fuse.Compute.ResourceIndexSourceUtil.OffsetLaneCount(count, offset, stride, out var lanes);
        Assert.That(lanes, Is.EqualTo(expected));
    }

    [TestCase(int.MaxValue, 5, 1073741825, 9, 2, 1)]
    [TestCase(10000, 5, 7, 5000, 1428, 23)]
    [TestCase(10000, 0, 1, 71, 71, 2)]
    [TestCase(10000, 10000, 1, 71, 0, 0)]
    [TestCase(257, 0, 1, 0, 0, 0)]
    [TestCase(int.MaxValue, 0, 1, 1, 1, 1)]
    public void OffsetDispatcherClipsLogicalLanesBeforeRounding(int capacity, int offset,
        int stride, int requested, int slots, int groups)
    {
        var dispatcher = new OffsetDispatcher();
        dispatcher.Update(offset, out var index, stride, requested, 64);
        dispatcher.Update(offset, out var same, stride, requested, 64);
        Assert.That(same, Is.SameAs(index));
        var node = new CreateStageSource();
        node.Update(index, null, null, null, out var source, out _, out _);
        var plan = source.Domain.Resolve(capacity, 512);
        Assert.That((plan.Offset, plan.Stride, plan.Threads.X, plan.Extent.X, plan.Groups.X),
            Is.EqualTo((offset, stride, 64, slots, groups)));
        Assert.Throws<InvalidOperationException>(() => source.OnGrid(Int3.One));
        dispatcher.Update(offset, out var next, stride, requested + 1, 64);
        node.Update(next, null, null, null, out var other, out _, out _);
        Assert.That(other.NeedsRebuild(source), Is.False);
        dispatcher.Update(offset, out var wider, stride, requested, 128);
        node.Update(wider, null, null, null, out var resized, out _, out _);
        Assert.That(resized.NeedsRebuild(source), Is.True);
    }

    [Test]
    public void InvalidDispatchersCannotFallBackToAFullPass()
    {
        var offset = new OffsetDispatcher();
        Assert.Throws<ArgumentOutOfRangeException>(() => offset.Update(-1, out _));
        Assert.Throws<ArgumentOutOfRangeException>(() => offset.Update(0, out _, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => offset.Update(0, out _, 1, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => offset.Update(0, out _, 1, 1, 1025));
        var bind = new BindDispatchInfo();
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            bind.Update(null, new KernelDispatcher(), new Int3(16, 16, 1), null, 0, out _));
        var node = new CreateStageSource();
        Assert.Throws<InvalidOperationException>(() =>
            node.Update(new Provider(), null, null, null, out _, out _, out _));
        bind.Update(null, new KernelDispatcher(), new Int3(64, 1, 1), null, 0, out var unguarded);
        Assert.Throws<InvalidOperationException>(() =>
            node.Update(new Provider(), null, unguarded, null, out _, out _, out _));
        bind.Update(null, null, Int3.Zero, null, 0, out var empty);
        node.Update(null, null, empty, null, out var inactive, out _, out _);
        Assert.That(inactive.Domain.Resolve(1000).IsEmpty, Is.True);
        offset.Update(1, out var index, 2, 20);
        Assert.Throws<InvalidOperationException>(() =>
            node.Update(index, null, empty, null, out _, out _, out _));
    }

    [Test]
    public void BorrowedDispatchInfoTracksProviderChangesAndChecksBothAddresses()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        var age = new StructuredBufferAttribute<float>(c.NextSubContext(), "Age");
        var layout = new DynamicStruct<GpuStruct>(c.NextSubContext(), [age], "Particle", new GpuStruct());
        var buffer = new BufferInput<GpuStruct>(c.NextSubContext(), new BufferTypeTracker<GpuStruct>(layout), layout);
        var bind = new BindDispatchInfo();
        var dispatcher = new KernelDispatcher();
        var guard = new LaneGuard(c.NextSubContext());
        var threads = new Int3(128, 1, 1);
        bind.Update(null, dispatcher, threads, guard, 2, out var info);
        bind.Update(null, dispatcher, threads, guard, 2, out var same);
        Assert.That(same, Is.SameAs(info));
        bind.Update(null, dispatcher, threads, guard, 3, out var changed);
        Assert.That(changed, Is.Not.SameAs(info));
        var graph = new Group(c.NextSubContext(), [age]);
        var provider = new LinearProvider();
        var node = new CreateStageSource();
        node.Update(provider, null, info, graph, out var pass, out _, out _);
        Assert.That(pass.Domain.Resolve(1000).Threads, Is.EqualTo(threads));
        var fields = new StructuredFields(graph);
        var code = fields.Bind(c.NextSubContext(), buffer, 1000, x => x.BuildSourceCode(), pass.Domain);
        Assert.That(provider.Calls, Is.EqualTo(1));
        Assert.That(code.IndexOf(">= 7) return;", StringComparison.Ordinal), Is.GreaterThanOrEqualTo(0)
            .And.LessThan(code.IndexOf("int mappedIndex", StringComparison.Ordinal)));
        Assert.That(code.IndexOf(">= 1000) return;", StringComparison.Ordinal), Is.GreaterThanOrEqualTo(0)
            .And.LessThan(code.IndexOf(buffer.ID + "[", StringComparison.Ordinal)));
        Assert.Throws<NotSupportedException>(() => fields.Bind(c.NextSubContext(), buffer, 1000,
            x => x.BuildSourceCode(), pass.Domain with { IndexProvider = new Provider() }));
    }

    private sealed class Region : IComputeGraphRegion
    {
        public object Identity = new();
        public bool Changed;
        public Func<ShaderNode<GpuVoid>, ShaderNode<GpuVoid>> Wrap = input => input;
        public void GetChange(out object identity, out bool changed) => (identity, changed) = (Identity, Changed);
        public void Invoke(ShaderNode<GpuVoid> inputGraph, out ShaderNode<GpuVoid> outputGraph) =>
            outputGraph = Wrap(inputGraph);
    }

    [Test]
    public void RegionInvalidationTracksTheVLInstanceAndGraphChanges()
    {
        var create = new CreateStageSource();
        var region = new Region();
        ComputeStageSource Source(IComputeGraphRegion wrapper)
        {
            create.Update(null, null, null, wrapper, null, out var source, out _, out _, writesEveryTexel: true);
            return source;
        }

        var original = Source(null);
        var first = Source(region);
        Assert.That(first.NeedsRebuild(original), Is.True);
        Assert.That(first.PreserveTextureContents, Is.True);
        Assert.That(first.MustPreserveTextureContents(true), Is.True);
        Assert.That(Source(region).NeedsRebuild(first), Is.False);
        region.Identity = new object();
        var second = Source(region);
        Assert.That(second.NeedsRebuild(first), Is.True);
        region.Changed = true;
        var edited = Source(region);
        Assert.That(edited.NeedsRebuild(second), Is.True);
        region.Changed = false;
        Assert.That(Source(region).NeedsRebuild(edited), Is.False);
        Assert.That(Source(null).NeedsRebuild(edited), Is.True);
        Assert.Throws<InvalidOperationException>(() => new SplitStageSource().Update(edited, out _, out _, out _));
    }

    [Test]
    public void RegionCanSkipTheEntireMappedReadAndStoreButCannotRemoveTheLaneGuard()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        var age = new StructuredBufferAttribute<float>(c.NextSubContext(), "Age");
        var layout = new DynamicStruct<GpuStruct>(c.NextSubContext(), [age], "Particle", new GpuStruct());
        var buffer = new BufferInput<GpuStruct>(c.NextSubContext(), new BufferTypeTracker<GpuStruct>(layout), layout);
        new BindDispatchInfo().Update(null, new KernelDispatcher(), new Int3(64, 1, 1),
            new LaneGuard(c.NextSubContext()), 1, out var info);
        var domain = new DispatchDomain(IndexProvider: new LinearProvider(), DispatchInfo: info);
        var fields = new StructuredFields(new AssignValue<float>(c.NextSubContext(), age, new ConstantValue<float>(1)));
        var index = new DynamicIndex(c.NextSubContext(), null);
        var previous = index.Input;
        var original = age.InputAbstract;
        var region = new Region();
        string Compile() => fields.Bind(c.NextSubContext(), buffer, 37, x => x.BuildSourceCode(), domain, region: region);
        region.Wrap = input =>
        {
            var body = input.BuildSourceCode();
            Assert.That(body, Does.Not.Contain(">= 7) return;").And.Contain("int mappedIndex"));
            Assert.That(body.Split(buffer.ID + "["), Has.Length.EqualTo(3));
            return new Group(c.NextSubContext(), []);
        };
        Assert.That(Compile(), Does.Contain(">= 7) return;").And.Not.Contain("int mappedIndex").And.Not.Contain(buffer.ID));
        region.Wrap = input => new Group(c.NextSubContext(), [index, input]);
        Assert.Throws<ApplicationException>(() => fields.Bind<string>(c.NextSubContext(), buffer, 37, _ =>
        {
            Assert.That(index.Input, Is.Not.SameAs(previous));
            throw new ApplicationException();
        }, domain, region: region));
        Assert.That(index.Input, Is.SameAs(previous));
        var iteration = new Fuse.ComputeSystem.TemporaryAttribute<int>(c.NextSubContext(), "IterationIndex");
        region.Wrap = input => new Group(c.NextSubContext(), [iteration, input]);
        Assert.That(Compile(), Does.Contain("IterationIndex_"));
        Assert.That(iteration.Input, Is.Null);
        var undeclared = new StructuredBufferAttribute<float>(c.NextSubContext(), "Mass");
        region.Wrap = input => new Group(c.NextSubContext(), [undeclared, input]);
        Assert.That(() => Compile(), Throws.TypeOf<NotSupportedException>().With.Message.Contains("Mass"));
        region.Wrap = _ => null;
        Assert.Throws<InvalidOperationException>(() => Compile());
        Assert.That(age.InputAbstract, Is.SameAs(original));
    }

    private static ShaderNode<GpuVoid> WithLocalWrite(NodeSubContextFactory c, ShaderNode<GpuVoid> input)
    {
        var local = new DeclareValue<float>(c.NextSubContext(), new ConstantValue<float>(0));
        var assign = new AssignValue<float>(c.NextSubContext(), local, new ConstantValue<float>(23));
        return new Group(c.NextSubContext(), [local, assign, input]);
    }

    [TestCase(true, true)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    [TestCase(false, false)]
    public void WrapperCannotWriteStructuredFieldsOutsideTheStage(bool before, bool writeAttributes)
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        var age = new StructuredBufferAttribute<float>(c.NextSubContext(), "Age");
        var layout = new DynamicStruct<GpuStruct>(c.NextSubContext(), [age], "Particle", new GpuStruct());
        var buffer = new BufferInput<GpuStruct>(c.NextSubContext(), new BufferTypeTracker<GpuStruct>(layout), layout);
        var original = age.InputAbstract;
        var fields = new StructuredFields(new Group(c.NextSubContext(), [age]));
        var region = new Region();
        string Compile() => fields.Bind(c.NextSubContext(), buffer, 37, graph => graph.BuildSourceCode(),
            writeAttributes: writeAttributes, region: region);

        region.Wrap = input =>
        {
            var write = new AssignValue<float>(c.NextSubContext(), age, new ConstantValue<float>(17));
            return before ? new Group(c.NextSubContext(), [write, input]) : new Group(c.NextSubContext(), [input, write]);
        };
        Assert.That(() => Compile(), Throws.TypeOf<NotSupportedException>()
            .With.Message.Contains("Age").And.Message.Contains("ShaderNode"));
        Assert.That(age.InputAbstract, Is.SameAs(original));

        // The same assignment inside the stage is legal. Only Write Attributes controls the store.
        region.Wrap = input => WithLocalWrite(c, input);
        fields = new StructuredFields(new AssignValue<float>(c.NextSubContext(), age, new ConstantValue<float>(17)));
        var code = Compile();
        Assert.That(code, Does.Contain("= 17;").And.Contain("= 23;"));
        Assert.That(code.Split(buffer.ID + "["), Has.Length.EqualTo(writeAttributes ? 3 : 2));
        Assert.That(age.InputAbstract, Is.SameAs(original));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void WrapperCannotWriteTextureFieldsOutsideTheStage(bool writeAttributes)
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        using var device = Stride.Graphics.GraphicsDevice.New();
        using var texture = Stride.Graphics.Texture.New2D(device, 8, 8, Stride.Graphics.PixelFormat.R32_Float);
        var host = new ReadHost(texture);
        var field = new TextureAttribute<float>(c.NextSubContext(), "Density", false);
        var original = field.InputAbstract;
        var region = new Region();
        var fields = new TextureFields(new ComputeStageSource(new Group(c.NextSubContext(), [field]), "Read", true)
            { WriteAttributes = writeAttributes, Region = region });
        region.Wrap = input => new Group(c.NextSubContext(), [input,
            new AssignValue<float>(c.NextSubContext(), field, new ConstantValue<float>(17))]);
        var compiled = false;
        void Bind() => fields.Bind(c.NextSubContext(), host, (_, _) => compiled = true);
        try
        {
            Assert.That(Bind, Throws.TypeOf<NotSupportedException>()
                .With.Message.Contains("Density").And.Message.Contains("ShaderNode"));
            Assert.That(compiled, Is.False);
            Assert.That(field.InputAbstract, Is.SameAs(original));
            region.Wrap = input => WithLocalWrite(c, input);
            Bind();
            Assert.That(compiled, Is.True);
        }
        finally { fields.Release(); }
    }

    private sealed class ReadHost(Stride.Graphics.Texture resource) : ITextureStageHost
    {
        public void GetTexture(string key, out Stride.Graphics.Texture texture) => texture = resource;
        public void GetTexturePartner(string key, out Stride.Graphics.Texture texture) => texture = null;
        public void NextTicket(out int ticket) => ticket = 1;
        public void DeclareField(IAttribute field) { }
        public void SwapTextures(string key) => throw new InvalidOperationException();
    }

    private sealed class LaneGuard(NodeContext context) : ShaderNode<GpuVoid>(context, "guard")
    {
        protected override string SourceTemplate() => "if (streams.DispatchThreadId.x >= 7) return;";
    }

    private sealed class AppendProvider(BufferInput<Int3> input) : IIndexProvider
    {
        public void Index(NodeContext context, out ShaderNode<Int3> read, out ShaderNode<Int3> write) =>
            read = write = new BufferConsume<Int3>(context, input, null);
    }

    [Test]
    public void BorrowedAppendProviderPreservesTheCurrentBufferOnlyDuringItsDraw()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        using var device = Stride.Graphics.GraphicsDevice.New();
        const Stride.Graphics.BufferFlags flags = Stride.Graphics.BufferFlags.StructuredAppendBuffer
            | Stride.Graphics.BufferFlags.ShaderResource;
        using var first = Stride.Graphics.Buffer.New(device, 120, 12, flags);
        using var second = Stride.Graphics.Buffer.New(device, 120, 12, flags);
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        var input = new BufferInput<Int3>(c.NextSubContext(), new BufferTypeTracker<Int3>(null), null);
        var age = new StructuredBufferAttribute<float>(c.NextSubContext(), "Age");
        var layout = new DynamicStruct<GpuStruct>(c.NextSubContext(), [age], "Particle", new GpuStruct());
        var buffer = new BufferInput<GpuStruct>(c.NextSubContext(), new BufferTypeTracker<GpuStruct>(layout), layout);
        var fields = new StructuredFields(new Group(c.NextSubContext(), [age]));
        new BindDispatchInfo().Update(null, new KernelDispatcher(), new Int3(64, 1, 1),
            new LaneGuard(c.NextSubContext()), 1, out var info);
        fields.Bind(c.NextSubContext(), buffer, 10, x => x.BuildSourceCode(),
            new DispatchDomain(IndexProvider: new AppendProvider(input), DispatchInfo: info));

        first.InitialCounterOffset = 0;
        second.InitialCounterOffset = 3;
        input.Value = first;
        fields.Counters.Preserve();
        Assert.That(first.InitialCounterOffset, Is.EqualTo(-1));
        input.Value = second;
        fields.Counters.Restore();
        Assert.That(first.InitialCounterOffset, Is.Zero);
        fields.Counters.Preserve();
        Assert.That(first.InitialCounterOffset, Is.Zero);
        Assert.That(second.InitialCounterOffset, Is.EqualTo(-1));
        fields.Counters.Restore();
        Assert.That(second.InitialCounterOffset, Is.EqualTo(3));

        fields.Bind(c.NextSubContext(), buffer, 10, x => x.BuildSourceCode(),
            new DispatchDomain(IndexProvider: new LinearProvider(), DispatchInfo: info));
        Assert.That(fields.Counters, Is.Null);
    }

    private sealed class LinearProvider : IIndexProvider
    {
        public int Calls;
        public void Index(NodeContext nodeContext, out ShaderNode<Int3> read, out ShaderNode<Int3> write)
        {
            Calls++;
            read = write = new Semantic<Int3>(nodeContext, "DispatchThreadId");
        }
    }

    [Test]
    public void NativeIndexPinUsesTheGuardedSelectionOnceAndHandlesDetachment()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        using var producer = new SelectIndices(c.NextSubContext());
        producer.Update(new ConstantValue<bool>(true), out _, out var selection);
        var dispatcher = new IndicesDispatcher(c.NextSubContext());
        dispatcher.Update(selection, out var provider, out var index);
        var age = new StructuredBufferAttribute<float>(c.NextSubContext(), "Age");
        var layout = new DynamicStruct<GpuStruct>(c.NextSubContext(), [age], "Particle", new GpuStruct());
        var buffer = new BufferInput<GpuStruct>(c.NextSubContext(), new BufferTypeTracker<GpuStruct>(layout), layout);
        var graph = new Group(c.NextSubContext(), [age, index]);
        var node = new CreateStageSource();
        node.Update(provider, null, null, graph, out var source, out _, out _);
        Assert.That(source.Domain, Is.EqualTo(new ComputeStageSource(graph, "", true).OnSelection(selection).Domain));
        var code = new StructuredFields(graph).Bind(c.NextSubContext(), buffer, 1000,
            pass => pass.BuildSourceCode(), source.Domain);
        Assert.That(code.Split(selection.Indices.ID + "["), Has.Length.EqualTo(2));
        // The layout and the stage deliberately share the same Age attribute instance.
        int load = code.IndexOf(" = " + buffer.ID + "[", StringComparison.Ordinal);
        int read = code.IndexOf(".Age;", StringComparison.Ordinal);
        Assert.That(load, Is.GreaterThanOrEqualTo(0).And.LessThan(read), code);
        Assert.That(code, Does.Contain("int3(elementIndex").And.Contain(selection.Header.ID + "[3]"));
        foreach (var width in new[] { 1, 64, 128, 512, 1024, 256 })
        {
            dispatcher.Update(selection, out var resized, out var resizedIndex, width);
            dispatcher.Update(selection, out var same, out var sameIndex, width);
            Assert.That(same, Is.SameAs(resized));
            Assert.That(sameIndex, Is.SameAs(resizedIndex));
            node.Update(resized, null, null, graph, out var consumer, out _, out _);
            Assert.That(consumer.NeedsRebuild(source), Is.EqualTo(width != 256));
            Assert.That(consumer.Domain.Resolve(1000, 32).Threads.X, Is.EqualTo(width));
            Assert.That(source.Domain.Resolve(1000, 32).Threads.X, Is.EqualTo(256));
        }
        Assert.Throws<ArgumentOutOfRangeException>(() => dispatcher.Update(selection, out _, out _, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => dispatcher.Update(selection, out _, out _, 1025));
        dispatcher.Update(null, out var missing, out _);
        node.Update(missing, null, null, graph, out var detached, out _, out _);
        Assert.That(detached.Graph, Is.Null);
        Assert.That(detached.Enabled, Is.False);
    }

    [TestCase(0, 0, 1, 0, 0)]
    [TestCase(5, 5, 2, 0, 0)]
    [TestCase(10, 2, 3, 3, 1)]
    [TestCase(100000, 47, 7, 14279, 56)]
    [TestCase(514, 1, 2, 257, 2)]
    [TestCase(int.MaxValue, 0, int.MaxValue, 1, 1)]
    public void RangeVisitsOnlyValidAddresses(int count, int offset, int stride, int slots, int groups)
    {
        var plan = DispatchPlan.Linear(count, offset, stride);
        Assert.That(plan.Extent.X, Is.EqualTo(slots));
        Assert.That(plan.Groups, Is.EqualTo(new Int3(groups, 1, 1)));
        Assert.That(plan.IsEmpty, Is.EqualTo(slots == 0));
        Assert.That((long)plan.Offset + (long)plan.Stride * slots, Is.GreaterThanOrEqualTo(count));
        if (slots > 0) Assert.That(plan.Offset + plan.Stride * (slots - 1), Is.LessThan(count));
    }

    [Test]
    public void LargeGridKeepsCoordinatesAndLinearRangesKeepAddresses()
    {
        var grid = new GridSpace3D(new Int3(512, 512, 128), Matrix.Identity);
        var volume = DispatchPlan.Grid(grid.Count, grid.Resolution);
        Assert.That(volume.Groups, Is.EqualTo(new Int3(64, 64, 32)));
        Assert.That(grid.Count, Is.EqualTo(33554432));
        foreach (var id in new[] { 0, 511, 512, 512 * 512, 16777217, grid.Count - 1 })
            Assert.That(grid.CellToId(grid.IdToCell(id)), Is.EqualTo(id));

        var range = DispatchPlan.Linear(grid.Count, 1, 2);
        Assert.That(range.Groups, Is.EqualTo(new Int3(65535, 2, 1)));
        Assert.That(range.Offset + (range.Extent.X - 1) * range.Stride, Is.EqualTo(grid.Count - 1));
    }

    [TestCase(65535 * 256 + 1, 256)]
    [TestCase(512 * 512 * 128, 256)]
    [TestCase(int.MaxValue, 1)]
    [TestCase(int.MaxValue, 257)]
    [TestCase(int.MaxValue, 1024)]
    public void LinearRowsCoverEveryLaneWithoutWrapping(int count, int threads)
    {
        var plan = DispatchPlan.Linear(count, 0, 1, threads);
        Assert.That(plan.Groups.X, Is.EqualTo(65535));
        Assert.That(plan.Groups.Y, Is.InRange(2, 65535));
        Assert.That(plan.Groups.Z, Is.EqualTo(1));
        long pitch = plan.Groups.X * threads;
        Assert.That(pitch * (plan.Groups.Y - 1), Is.LessThan(count));
        Assert.That(pitch * plan.Groups.Y, Is.InRange((long)count, (long)uint.MaxValue));
    }

    [Test]
    public void LargeBufferMapsTheLaneBeforeTheRangeGuardAndRawShader()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        var age = new StructuredBufferAttribute<float>(c.NextSubContext(), "Age");
        var layout = new DynamicStruct<GpuStruct>(c.NextSubContext(), [age], "Particle", new GpuStruct());
        var buffer = new BufferInput<GpuStruct>(c.NextSubContext(), new BufferTypeTracker<GpuStruct>(layout), layout);
        var fields = new StructuredFields(new Group(c.NextSubContext(), [age]));
        var offset = new OffsetDispatcher();
        // A live limit can grow beyond one row without recompiling the shader.
        offset.Update(1, out var index, 1, 10, 64);
        string Code(DispatchDomain domain) => fields.Bind(c.NextSubContext(), buffer, 33554432, graph =>
        {
            AbstractShaderNode.ResetBuildSourceCodeCache();
            return graph.BuildSourceCode();
        }, domain);
        var code = Code(new DispatchDomain(IndexProvider: index));
        Assert.That(code, Does.Contain("streams.DispatchThreadId.y * (uint)4194240").And.Contain(">= (uint)33554432"));
        Assert.That(code.IndexOf(">= (uint)33554432", StringComparison.Ordinal),
            Is.LessThan(code.IndexOf("int rangeIndex", StringComparison.Ordinal)));
        Assert.That(Code(new DispatchDomain(Grid: new Int3(512, 512, 128))), Does.Not.Contain("DispatchThreadId.x +="));
        using var producer = new SelectIndices(c.NextSubContext());
        producer.Update(new ConstantValue<bool>(true), out var source, out var selection);
        Assert.That(Code(new DispatchDomain(Selection: selection)), Does.Contain("DispatchThreadId.y * (uint)16776960"));
        Assert.That(Code(new DispatchDomain(Selection: selection, SelectionThreads: 64)),
            Does.Contain("DispatchThreadId.y * (uint)4194240"));
        Assert.That(source.Graph.BuildSourceCode(), Does.Contain(selection.Header.ID + "[1], 1)").And.Contain("groupIndex % 65535"));
    }

    [Test]
    public void InvalidDomainsFailBeforeDispatch()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => DispatchPlan.Linear(12, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => DispatchPlan.Linear(12, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => DispatchPlan.Grid(29, new Int3(2, 3, 5)));
        Assert.Throws<ArgumentOutOfRangeException>(() => DispatchPlan.Grid(30, new Int3(2, 0, 5)));
        Assert.Throws<ArgumentOutOfRangeException>(() => DispatchPlan.Grid(2000000, new Int3(1, 1048577, 1)));
        Assert.Throws<OverflowException>(() => DispatchPlan.Grid(int.MaxValue, new Int3(50000, 50000, 1)));
    }

    [Test]
    public void EachAxisRoundsIndependently()
    {
        var plane = DispatchPlan.Grid(1000, new Int3(16, 17, 1));
        Assert.That(plane.Groups, Is.EqualTo(new Int3(1, 2, 1)));
        var volume = DispatchPlan.Grid(10000, new Int3(17, 16, 5));
        Assert.That(volume.Groups, Is.EqualTo(new Int3(3, 2, 2)));
        Assert.That(volume.IsGrid, Is.True);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void GridCentersRoundTrip(bool flipY)
    {
        var transform = Matrix.Scaling(3, 1, 7) * Matrix.RotationY(.4f) * Matrix.Translation(3, -4, 5);
        var grid = new GridSpace3D(new Int3(3, 4, 5), transform, flipY);
        Assert.That(grid.Count, Is.EqualTo(60));
        Assert.That(grid.CellToId(new Int3(1, 2, 3)), Is.EqualTo(43));
        for (var id = 0; id < grid.Count; id++)
        {
            var cell = grid.IdToCell(id);
            Assert.That(grid.CellToId(cell), Is.EqualTo(id));
            Assert.That(grid.TryUVWToCell(grid.CellToUVW(cell), out var decoded), Is.True);
            Assert.That(decoded, Is.EqualTo(cell));
            Assert.That(grid.IdToPosition(id), Is.EqualTo(grid.CellCenter(cell)));
            Assert.That(grid.TryGetCell(grid.CellCenter(cell), out var result), Is.True);
            Assert.That(result, Is.EqualTo(cell));
        }
    }

    [Test]
    public void GridBlendOffsetsAlongLocalAxesAfterReflection()
    {
        var transform = Matrix.Scaling(3, 5, 7) * Matrix.RotationZ(.52f) * Matrix.Translation(3, -1, 2);
        var grid = new GridSpace3D(new Int3(2, 4, 8), transform, true);
        var point = grid.UVWToPosition(new Vector3(.25f, .75f, .5f), new Vector3(.25f, .75f, 1));
        var expected = Vector3.TransformCoordinate(new Vector3(-.375f, -.1875f, .0625f), transform);
        Assert.That(point, Is.EqualTo(expected));
    }

    [Test]
    public void GridRejectsInvalidCoordinatesAndTransforms()
    {
        var size = new Int3(2, 2, 2);
        var grid = new GridSpace3D(size, Matrix.Identity);
        Assert.That(grid.TryGetCell(new Vector3(-.5f), out var cell), Is.True);
        Assert.That(cell, Is.EqualTo(Int3.Zero));
        Assert.That(grid.TryGetCell(new Vector3(.5f, 0, 0), out _), Is.False);
        Assert.That(grid.TryGetCell(new Vector3(float.NaN), out _), Is.False);
        Assert.That(grid.TryUVWToCell(Vector3.Zero, out _), Is.True);
        Assert.That(grid.TryUVWToCell(new Vector3(0, -.01f, 0), out _), Is.False);
        Assert.That(grid.TryUVWToCell(new Vector3(0, 0, 1), out _), Is.False);
        Assert.That(grid.TryUVWToCell(new Vector3(float.NaN), out _), Is.False);
        Assert.Throws<ArgumentOutOfRangeException>(() => grid.CellToUVW(new Int3(0, 2, 0)));
        Assert.Throws<ArgumentOutOfRangeException>(() => grid.IdToPosition(-1));
        Assert.That(new GridSpace3D(size, Matrix.Identity, true).CellCenter(Int3.Zero).Y, Is.EqualTo(.25f));
        Assert.Throws<ArgumentOutOfRangeException>(() => grid.CellToId(new Int3(-1, 0, 0)));
        Assert.Throws<ArgumentOutOfRangeException>(() => grid.IdToCell(8));
        Assert.Throws<ArgumentException>(() => new GridSpace3D(size, Matrix.Scaling(0, 1, 1)));
        Assert.Throws<ArgumentException>(() => new GridSpace3D(size, Matrix.Translation(float.NaN, 0, 0)));
        Assert.Throws<ArgumentException>(() => new GridSpace3D(size, Matrix.Zero));
    }

    private sealed class Provider : IIndexProvider
    {
        public int Calls;
        public readonly ShaderNode<Int3> Read = new ConstantValue<Int3>(new Int3(2, 0, 0));
        public readonly ShaderNode<Int3> Write = new ConstantValue<Int3>(new Int3(3, 0, 0));

        public void Index(NodeContext nodeContext, out ShaderNode<Int3> read, out ShaderNode<Int3> write)
        {
            Calls++;
            read = Read;
            write = Write;
        }
    }

    [TestCase(true)]
    [TestCase(false)]
    public void DynamicIndexSamplesProviderOnceAndRestoresItAfterBinding(bool read)
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var context = new NodeSubContextFactory(NodeContext.CurrentRoot);
        var provider = new Provider();
        var index = new DynamicIndex(context.NextSubContext(), provider, read);
        var original = read ? provider.Read : provider.Write;
        Assert.That(index.Input, Is.SameAs(original));
        var age = new StructuredBufferAttribute<float>(context.NextSubContext(), "Age");
        var type = new DynamicStruct<GpuStruct>(context.NextSubContext(), [age], "Particle", new GpuStruct());
        var buffer = new BufferInput<GpuStruct>(context.NextSubContext(), new BufferTypeTracker<GpuStruct>(type), type);
        var graph = new Group(context.NextSubContext(), [age, index]);
        var fields = new StructuredFields(graph);
        var source = new ComputeStageSource(graph, "test", true);
        using var producer = new SelectIndices(context.NextSubContext());
        producer.Update(new ConstantValue<bool>(true), out _, out var selection);

        string Compile(ComputeStageSource stage) => fields.Bind(context.NextSubContext(), buffer, 1000, pass =>
        {
            Assert.That(index.Input, Is.Not.SameAs(original));
            Assert.That(index.Ins[0], Is.SameAs(index.Input));
            AbstractShaderNode.ResetBuildSourceCodeCache();
            return pass.BuildSourceCode();
        }, stage.Domain);

        var range = Compile(source.OnRange(47, 7));
        Assert.That(range, Does.Contain(" * 7 + 47;").And.Contain("int3(elementIndex"));
        var grid = Compile(source.OnGrid(new Int3(5, 6, 7)));
        Assert.That(grid, Does.Contain("uint3(5, 6, 7)").And.Contain("5 * (streams.DispatchThreadId.y + 6 *"));
        var selected = Compile(source.OnSelection(selection));
        Assert.That(selected, Does.Contain(selection.Header.ID + "[3]").And.Contain("int3(elementIndex"));
        Assert.That(selected.IndexOf("return;", StringComparison.Ordinal), Is.GreaterThanOrEqualTo(0)
            .And.LessThan(selected.IndexOf(selection.Indices.ID + "[", StringComparison.Ordinal)));
        Assert.That(selected.IndexOf("< 0 ||", StringComparison.Ordinal), Is.GreaterThanOrEqualTo(0)
            .And.LessThan(selected.IndexOf(buffer.ID + "[", StringComparison.Ordinal)));
        Assert.That(index.Input, Is.SameAs(original));
        Assert.That(index.Ins[0], Is.SameAs(original));
        Assert.That(provider.Calls, Is.EqualTo(1));
        index.IndexProvider = null;
        Assert.That(index.IndexProvider, Is.TypeOf<DefaultIndexProvider>());
    }

    [Test]
    public void RangeAndGridNodesPreserveGraphAndControls()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var producer = new VelocityDamping(NodeContext.CurrentRoot);
        producer.Update(1, 1, false, out var source);
        new DispatchRange().Update(source, out var range, 2, 4);
        new DispatchGrid().Update(source, new Int3(2, 3, 5), out var volume);
        Assert.That(range.Domain.Resolve(33), Is.EqualTo(DispatchPlan.Linear(33, 2, 4)));
        Assert.That(volume.Domain.Resolve(33), Is.EqualTo(DispatchPlan.Grid(33, new Int3(2, 3, 5))));
        foreach (var mapped in new[] { range, volume })
        {
            Assert.That(mapped.Graph, Is.SameAs(source.Graph));
            Assert.That(mapped.Name, Is.EqualTo(source.Name));
            Assert.That(mapped.Enabled, Is.False);
        }
    }

    [Test]
    public void SelectionCannotFallBackToFullDispatch()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var context = new NodeSubContextFactory(NodeContext.CurrentRoot);
        using var producer = new SelectIndices(context.NextSubContext());
        producer.Update(null, out var missing, out var indices);
        Assert.That(missing.Enabled, Is.False);
        Assert.That(indices.Ready, Is.False);
        var condition = new ConstantValue<bool>(true);
        producer.Update(condition, out var source, out var same);
        producer.Update(condition, out var disabled, out _, false);
        Assert.That(same, Is.SameAs(indices));
        Assert.That(disabled.Graph, Is.SameAs(source.Graph));
        Assert.That(disabled.Enabled, Is.False);
        Assert.DoesNotThrow(() => new StructuredFields(source.Graph));
        Assert.Throws<InvalidOperationException>(() => source.OnSelection(indices));
        Assert.Throws<InvalidOperationException>(() => source.OnRange(0, 2));
        var damping = new VelocityDamping(context.NextSubContext());
        damping.Update(1, 1, true, out var stage);
        new DispatchSelected().Update(stage, null, out var empty);
        Assert.That(empty.Enabled, Is.False);
        var selected = stage.OnSelection(indices);
        Assert.Throws<InvalidOperationException>(() => selected.OnGrid(new Int3(8, 8, 8)));
        Assert.Throws<InvalidOperationException>(() => new SplitStageSource().Update(selected, out _, out _, out _));
    }
}
