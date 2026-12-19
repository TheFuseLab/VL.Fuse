using System;
using System.Collections.Generic;
using System.Threading;
using Fuse;
using Fuse.compute;
using Fuse.ComputeSystem;
using Fuse.regions;
using NUnit.Framework;
using Stride.Core.Mathematics;
using Stride.Graphics;
using VL.App.ConsoleHost;
using VL.Core;

namespace PatchTests;

[TestFixture]
[Apartment(ApartmentState.STA)]
public class TextureKernelTests
{
    private sealed class Host : ITextureStageHost
    {
        private int _ticket;
        public List<IAttribute> Fields { get; } = new();
        public void NextTicket(out int ticket) => ticket = ++_ticket;
        public void DeclareField(IAttribute field) => Fields.Add(field);
        public void GetTexture(string key, out Texture texture) => texture = null;
        public void GetTexturePartner(string key, out Texture texture) => texture = null;
        public List<string> Swaps { get; } = new();
        public void SwapTextures(string key) => Swaps.Add(key);
    }

    [TestCase(PixelFormat.R32_SInt, "Texture2D<int>", "RWTexture2D<int>")]
    [TestCase(PixelFormat.R32_UInt, "Texture2D<uint>", "RWTexture2D<uint>")]
    [TestCase(PixelFormat.R32G32_SInt, "Texture2D<int2>", "RWTexture2D<int2>")]
    [TestCase(PixelFormat.R32G32B32A32_UInt, "Texture2D<uint4>", "RWTexture2D<uint4>")]
    [TestCase(PixelFormat.R32_Float, "Texture2D", "RWTexture2D<float>")]
    [TestCase(PixelFormat.R8G8B8A8_UNorm, "Texture2D", "RWTexture2D<float4>")]
    public void IntegerViewsKeepTheirElementTypeInGraphicsAndCompute(
        PixelFormat format, string graphics, string compute)
    {
        Assert.That(TypeHelpers.TextureDeclaration(TextureDimension.Texture2D, 1, format, compute: false),
            Is.EqualTo(graphics));
        Assert.That(TypeHelpers.TextureDeclaration(TextureDimension.Texture2D, 1, format, compute: true, writable: true),
            Is.EqualTo(compute));
    }

    [TestCase(65, 47, 1, 5, 3, 1)]
    [TestCase(33, 25, 17, 5, 4, 5)]
    [TestCase(1, 1, 1, 1, 1, 1)]
    [TestCase(1, 1, 7, 1, 1, 2)]
    public void FullTextureRoundsEachAxis(int w, int h, int d, int gx, int gy, int gz)
    {
        var size = new Int3(w, h, d);
        var plan = TextureFields.Plan(default, size);
        Assert.That(plan.Groups, Is.EqualTo(new Int3(gx, gy, gz)));
        Assert.That(plan.Extent, Is.EqualTo(size));
        Assert.That(TextureFields.Plan(new DispatchDomain(Grid: size), size), Is.EqualTo(plan));
    }

    [TestCase(19, 11, 1, 56)]
    [TestCase(13, 9, 7, 434)]
    public void BoundaryUsesSurfaceAndRejectsMismatchedDimensions(int w, int h, int d, int count)
    {
        var size = new Int3(w, h, d);
        var domain = new DispatchDomain(Boundary: new GridBoundary(size));
        Assert.That(TextureFields.Plan(domain, size).Extent.X, Is.EqualTo(count));
        var wrong = new Int3(h, w, d);
        Assert.Throws<InvalidOperationException>(() => TextureFields.Plan(domain, wrong));
        Assert.Throws<InvalidOperationException>(() => TextureFields.Plan(new DispatchDomain(Grid: size), wrong));
    }

    [Test]
    public void DisabledBoundaryPassesThroughTheOriginalSource()
    {
        var source = new ComputeStageSource { WritesEveryTexel = true };
        new DispatchFluidBoundary2D().Update(source, out var output, enabled: false);
        Assert.That(output, Is.EqualTo(source));
    }

    [Test]
    public void FluidBoundaryFollowsTheBoundTextureAndPreservesTheInterior()
    {
        new DispatchFluidBoundary2D().Update(new ComputeStageSource { WritesEveryTexel = true }, out var source);
        Assert.That(source.PreserveTextureContents, Is.True);
        Assert.That(source.MustPreserveTextureContents(true), Is.True);
        var domain = source.Domain;
        Assert.That(TextureFields.Plan(domain, new Int3(1024, 1024, 1)), Is.EqualTo(DispatchPlan.Linear(4092)));
        Assert.That(TextureFields.Plan(domain, new Int3(777, 635, 1)), Is.EqualTo(DispatchPlan.Linear(2820)));
        Assert.That(TextureFields.Plan(domain, new Int3(3, 3, 1)), Is.EqualTo(DispatchPlan.Linear(8)));
        foreach (var size in new[] { new Int3(1), new Int3(1, 7, 1), new Int3(13, 2, 1) })
            Assert.That(TextureFields.Plan(domain, size), Is.EqualTo(TextureFields.Plan(default, size)));
        Assert.Throws<NotSupportedException>(() => TextureFields.Plan(domain, new Int3(4, 7, 3)));
        Assert.Throws<NotSupportedException>(() => domain.Resolve(1024));
        Assert.Throws<InvalidOperationException>(() => source.OnGrid(new Int3(8, 8, 1)));
    }

    [Test]
    public void TextureFormatFollowsElementTypeIncludingSignedness()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        PixelFormat Format<T>() where T : struct =>
            TypeHelpers.GetPixelFormat(new TextureAttribute<T>(c.NextSubContext(), "Field", true).ShaderNode);

        Assert.That(Format<int>(), Is.EqualTo(PixelFormat.R32_SInt));
        Assert.That(Format<uint>(), Is.EqualTo(PixelFormat.R32_UInt));
        Assert.That(Format<float>(), Is.EqualTo(PixelFormat.R32_Float));
        Assert.That(Format<Vector2>(), Is.EqualTo(PixelFormat.R32G32_Float));
        Assert.That(Format<Vector4>(), Is.EqualTo(PixelFormat.R32G32B32A32_Float));
    }

    [Test]
    public void CachedResolutionFollowsTheCurrentBindingAndRestoresTheFallback()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        var field = new TextureAttribute<float>(c.NextSubContext(), "Height", true);
        var fallback = new ValueInput<Int3>(c.NextSubContext()) { Value = new Int3(1) };
        var adapter = new TextureResolution(c.NextSubContext());
        adapter.Update(fallback, field, out var output);
        adapter.Update(fallback, field, out var cached);
        Assert.That(cached, Is.SameAs(output));
        var graph = new Group(c.NextSubContext(), [output]);
        var analysis = new StageAnalysis<ITextureAttribute>(graph);
        Assert.That(analysis.Fields[0].Attribute, Is.SameAs(field));
        Assert.That(analysis.Fields[0].Writes, Is.False);
        var first = new Int3(512, 512, 1);
        var resized = new Int3(317, 193, 1);
        var volume = new Int3(37, 25, 19);
        using (var outer = new StageBindingScope())
        {
            analysis.BindGlobals(outer, c, first, null);
            Assert.That(output.ID, Is.EqualTo(new ConstantValue<Int3>(first).ID));
            using (var inner = new StageBindingScope())
            {
                analysis.BindGlobals(inner, c, volume, null);
                Assert.That(output.ID, Is.EqualTo(new ConstantValue<Int3>(volume).ID));
            }
            Assert.That(output.ID, Is.EqualTo(new ConstantValue<Int3>(first).ID));
        }
        Assert.That(output.ID, Is.EqualTo(fallback.ID));
        using (var next = new StageBindingScope())
        {
            analysis.BindGlobals(next, c, resized, null);
            Assert.That(output.ID, Is.EqualTo(new ConstantValue<Int3>(resized).ID));
        }
        Assert.That(output.ID, Is.EqualTo(fallback.ID));
        Assert.That(fallback.Value, Is.EqualTo(new Int3(1)));
    }

    [Test]
    public void ExternalTextureResolutionDoesNotInheritTheSizeOfASameNamedField()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        var owned = new TextureAttribute<float>(c.NextSubContext(), "Field", true);
        var external = new TextureAttribute<float>(c.NextSubContext(), "Field", true);
        // OverRideByTexture removes the registration and replaces the input.
        external.RemoveProperty("ComputeSystemAttribute");
        external.SetInput(new ConstantValue<float>(1));
        var adapter = new TextureResolution(c.NextSubContext());
        var fallback = new ConstantValue<Int3>(new Int3(32, 64, 1));
        adapter.Update(fallback, external, out var size);
        var graph = new Group(c.NextSubContext(), [owned, size]);
        var analysis = new StageAnalysis<ITextureAttribute>(graph);
        using var scope = new StageBindingScope();
        analysis.BindGlobals(scope, c, new Int3(512, 512, 1), null);
        Assert.That(size.ID, Is.EqualTo(fallback.ID));
    }

    [Test]
    public void FullGridPreservesSkippedTexelsUnlessAllStoresAreGuaranteed()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        var field = new TextureAttribute<float>(c.NextSubContext(), "Field", true);
        var graph = new AssignValue<float>(c.NextSubContext(), field, new ConstantValue<float>(1));
        var create = new CreateStageSource();
        create.Update(graph, out var safe);
        create.Update(graph, out var full, writesEveryTexel: true);
        Assert.That(safe.PreserveTextureContents, Is.True);
        Assert.That(full.PreserveTextureContents, Is.False);
        foreach (var size in new[] { new Int3(65, 47, 1), new Int3(33, 25, 17) })
        {
            Assert.That(safe.OnGrid(size).PreserveTextureContents, Is.True);
            Assert.That(full.OnGrid(size).PreserveTextureContents, Is.False);
            Assert.That(full.OnBoundary(size).PreserveTextureContents, Is.True);
        }

        var host = new Host();
        using var kernel = new TextureKernel(c.NextSubContext());
        kernel.Update(safe, host, out var ticket, out _, out _, out _, out _);
        kernel.Update(full, host, out var next, out _, out _, out _, out _);
        Assert.That(next, Is.EqualTo(ticket));
    }

    [Test]
    public void FullGridInfersStoresOnlyForKnownFallthroughGraphs()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        var field = new TextureAttribute<float>(c.NextSubContext(), "Field", true);
        var write = new AssignValue<float>(c.NextSubContext(), field, new ConstantValue<float>(1));
        var source = new ComputeStageSource(write, "Any name", true);
        var fields = new TextureFields(source);
        Assert.That(fields.ReachesStores, Is.True);
        Assert.That(source.MustPreserveTextureContents(fields.ReachesStores), Is.False);
        Assert.That(source.OnGrid(new Int3(33, 25, 17)).MustPreserveTextureContents(true), Is.False);
        Assert.That(source.OnBoundary(new Int3(33, 25, 17)).MustPreserveTextureContents(true), Is.True);
        Assert.That(new TextureFields(source with { WriteAttributes = false }).ReachesStores, Is.False);

        bool FallsThrough(AbstractShaderNode node) => new TextureFields(source with
        {
            Graph = new Group(c.NextSubContext(), [node, write])
        }).ReachesStores;
        // The epilogue stores the local even when a branch leaves it unchanged.
        Assert.That(FallsThrough(new Fuse.regions.IfGroup(c.NextSubContext(),
            new ConstantValue<bool>(false), [write])), Is.True);
        Assert.That(FallsThrough(new Fuse.regions.IfGroup(c.NextSubContext(),
            new ConstantValue<bool>(true), [new ReturnVoid(c.NextSubContext())])), Is.False);
        Assert.That(FallsThrough(new DiscardVoid(c.NextSubContext())), Is.False);
        Assert.That(FallsThrough(new UnknownExpression(c.NextSubContext())), Is.False);
        Assert.That(FallsThrough(new AssignValue<Int3>(c.NextSubContext(),
            new DynamicIndex(c.NextSubContext(), null), new ConstantValue<Int3>(Int3.Zero))), Is.False);
    }

    [Test]
    public void ConstantNeighborhoodOffsetsAllowTheFinalTextureStore()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        var field = new TextureAttribute<float>(c.NextSubContext(), "Field", true);
        bool Covered<T>(Fuse.Array<T> offsets) where T : struct
        {
            var context = c.NextSubContext();
            using var index = IndexNode.MakeCurrent(context);
            var offset = new GetItem<GpuArray<T>, T>(c.NextSubContext(), offsets, new IndexNode(c.NextSubContext()));
            var read = new ComputeTextureGet<T, float>(c.NextSubContext(), field, offset);
            var sum = new DeclareValue<float>(c.NextSubContext(), new ConstantValue<float>(0));
            var loop = new ForRegion(context, new ConstantValue<int>(0), new ValueInput<int>(c.NextSubContext()),
                false, false, 0, [sum], [read], [offsets], []);
            var write = new AssignValue<float>(c.NextSubContext(), field, (ShaderNode<float>)loop.OptionalOutputs[0]);
            var source = new ComputeStageSource(write, "Any name", true);
            return !source.MustPreserveTextureContents(new TextureFields(source).ReachesStores);
        }

        Assert.That(Covered(new Fuse.Array<Vector2>(c.NextSubContext(), new[] { Vector2.Zero })), Is.True);
        Assert.That(Covered(new Fuse.Array<Int2>(c.NextSubContext(), new[] { Int2.Zero })), Is.True);
        Assert.That(Covered(new Fuse.Array<Int3>(c.NextSubContext(), new[] { Int3.Zero })), Is.True);
        Assert.That(Covered(new Fuse.Array<Int2>(c.NextSubContext(), 9)), Is.False);
        Assert.That(Covered(new Fuse.Array<Int3>(c.NextSubContext(), 27, true)), Is.False);
    }

    [Test]
    public void SampleAcceptsTheDispatchIdAndBoundScaleOnly()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        var field = new TextureAttribute<float>(c.NextSubContext(), "Field", true);
        var write = new AssignValue<float>(c.NextSubContext(), field, new ConstantValue<float>(1));
        var scale = new TemporaryAttribute<Vector3>(c.NextSubContext(), "ResourceScale");
        bool Covered(string semantic, AbstractShaderNode input)
        {
            var id = new Semantic<Int3>(c.NextSubContext(), semantic);
            var graph = new Group(c.NextSubContext(), [id, input, write]);
            return new TextureFields(new ComputeStageSource(graph, "Any name", true)).ReachesStores;
        }
        Assert.That(Covered("DispatchThreadId", scale), Is.True);
        Assert.That(Covered("Other", scale), Is.False);
        Assert.That(Covered("DispatchThreadId", new UnknownExpression(c.NextSubContext())), Is.False);
    }

    [Test]
    public void ExitInsideNeighborhoodLoopRequiresPreservationForBothOutputs()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        var noise = new TextureAttribute<float>(c.NextSubContext(), "NoiseData", true);
        var sample = new TextureAttribute<float>(c.NextSubContext(), "SampleData", true);
        var first = new AssignValue<float>(c.NextSubContext(), noise, new ConstantValue<float>(1));
        var second = new AssignValue<float>(c.NextSubContext(), sample, noise);
        var source = new ComputeStageSource(new Group(c.NextSubContext(), [first, second]), "Average", true);
        Assert.That(new TextureFields(source).ReachesStores, Is.True);

        // Both locals are stored in the epilogue, even the one assigned before the loop.
        var start = new ConstantValue<int>(0);
        var end = new ConstantValue<int>(4);
        bool Preserve(AbstractShaderNode body)
        {
            var graph = new Group(c.NextSubContext(), [first, body, second]);
            return source.MustPreserveTextureContents(new TextureFields(source with { Graph = graph }).ReachesStores);
        }
        ForRegion Loop(ShaderNode<GpuVoid> operation) => new(c.NextSubContext(), start, end,
            false, false, 0, [new EmptyVoid(c.NextSubContext())], [operation], [], []);
        var safe = Loop(new EmptyVoid(c.NextSubContext()));
        Assert.That(Preserve(safe), Is.False);
        Assert.That(Preserve(safe.Ins[^1]), Is.True);
        Assert.That(Preserve(Loop(new ReturnVoid(c.NextSubContext()))), Is.True);
        Assert.That(Preserve(Loop(new DiscardVoid(c.NextSubContext()))), Is.True);
    }

    private sealed class UnknownExpression(NodeContext context) : ShaderNode<float>(context, "Unknown");

    [Test]
    public void OnlyTheGeneratedBoundsCheckMayExitTheKernel()
    {
        const string prefix = "float helper() { return 1; } override void Compute() { " +
                              "if (any(streams.DispatchThreadId >= uint3(33, 25, 17))) return;";
        Assert.That(TextureWriteCoverage.HasNoEarlyExit(prefix + " target[cell] = helper(); }"), Is.True);
        Assert.That(TextureWriteCoverage.HasNoEarlyExit(prefix + " if (blocked) return; }"), Is.False);
        Assert.That(TextureWriteCoverage.HasNoEarlyExit(prefix + " discard; }"), Is.False);
        Assert.That(TextureWriteCoverage.HasNoEarlyExit("#define X return\n" + prefix + " X; }"), Is.False);
        Assert.That(TextureWriteCoverage.HasNoEarlyExit("override void Compute() { }"), Is.False);
    }

    [Test]
    public void PublicationDependsOnReachableWritersAndBufferingOnly()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        var input = new TextureAttribute<float>(c.NextSubContext(), "Input", true);
        var output = new TextureAttribute<float>(c.NextSubContext(), "Output", true);
        var single = new TextureAttribute<float>(c.NextSubContext(), "Single", false);
        var copy = new AssignValue<float>(c.NextSubContext(), output, input);
        var store = new SetAbstract(c.NextSubContext(), single, output);
        var otherPass = new SetAbstract(c.NextSubContext(), input, output);
        var graph = new Group(c.NextSubContext(), [copy, store, copy]);
        var host = new Host();
        var fields = new TextureFields(new ComputeStageSource(graph, "Copy", true));
        new TextureFields(new ComputeStageSource(otherPass, "Other", true)).Publish(host);
        fields.Publish(host);
        new TextureFields(new ComputeStageSource(new Group(c.NextSubContext(), [input, output]), "Read", true)).Publish(host);
        Assert.That(host.Swaps, Is.EqualTo(new[] { "Input", "Output" }));
    }

    [Test]
    public void DeclarationGroupsNamesAndFailedBindLeavesNoDispatch()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        var a = new TextureAttribute<float>(c.NextSubContext(), "Field", true);
        var b = new TextureAttribute<float>(c.NextSubContext(), "Field", true);
        var set = new AssignValue<float>(c.NextSubContext(), a, b);
        var source = new ComputeStageSource(set, "Feedback", true);
        var host = new Host();
        using var kernel = new TextureKernel(c.NextSubContext());
        kernel.Update(source, host, out var ticket, out var enabled, out var name, out _, out _);
        Assert.That(enabled, Is.True);
        Assert.That(name, Is.EqualTo("Feedback"));
        kernel.Declare();
        Assert.That(host.Fields.Count, Is.EqualTo(1));
        Assert.That(host.Fields[0].Name, Is.EqualTo("Field"));
        var original = a.InputAbstract;
        Assert.Throws<InvalidOperationException>(() => kernel.Bind());
        Assert.That(a.InputAbstract, Is.SameAs(original));
        Assert.That(a.TextureInput, Is.Null);
        Assert.DoesNotThrow(() => kernel.Dispatch(null));
        Assert.That(host.Swaps, Is.Empty);
        kernel.Update(source with { Enabled = false }, host, out var same, out enabled, out _, out _, out _);
        Assert.That(enabled, Is.False);
        Assert.That(same, Is.EqualTo(ticket));
        kernel.Update(source.OnBoundary(new Int3(4, 7, 1)), host, out var next, out _, out _, out _, out _);
        Assert.That(next, Is.GreaterThan(ticket));
        kernel.Update(default, host, out _, out enabled, out _, out _, out _);
        Assert.That(enabled, Is.False);
        kernel.Bind();
        kernel.Dispatch(null);
    }

    [Test]
    public void RejectsMixedTypesBufferingAndBufferOnlyDispatch()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        var a = new TextureAttribute<float>(c.NextSubContext(), "Field", true);
        ComputeStageSource With(AbstractShaderNode other) =>
            new(new Group(c.NextSubContext(), [a, other]), "Field", true);
        Assert.Throws<InvalidOperationException>(() =>
            new TextureFields(With(new TextureAttribute<Vector4>(c.NextSubContext(), "Field", true))));
        Assert.Throws<InvalidOperationException>(() =>
            new TextureFields(With(new TextureAttribute<float>(c.NextSubContext(), "Field", false))));
        Assert.Throws<NotSupportedException>(() =>
            new TextureFields(With(new StructuredBufferAttribute<float>(c.NextSubContext(), "Other"))));
        Assert.Throws<NotSupportedException>(() => new TextureFields(With(a).OnRange(0, 3)));
        using var producer = new SelectIndices(c.NextSubContext());
        producer.Update(new ConstantValue<bool>(true), out _, out var selection);
        Assert.Throws<NotSupportedException>(() => new TextureFields(With(a).OnSelection(selection)));
    }
}
