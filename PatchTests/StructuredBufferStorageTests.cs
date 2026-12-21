using System;
using System.Linq;
using System.Threading;
using Fuse;
using Fuse.compute;
using Fuse.ComputeSystem;
using NUnit.Framework;
using Stride.Core.Mathematics;
using VL.App.ConsoleHost;
using VL.Core;
using VL.Core.Import;
using VL.Lib.Collections;

namespace PatchTests;

[TestFixture]
[Apartment(ApartmentState.STA)]
public class StructuredBufferStorageTests
{
    [Test]
    public void EmptyStorageTracksOrderedLayoutAndSharesCompatibleFields()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        using var storage = new StructuredBufferStorage(c.NextSubContext());
        var position = new StructuredBufferAttribute<Vector3>(c.NextSubContext(), "Position");
        var age = new StructuredBufferAttribute<float>(c.NextSubContext(), "Age");
        var duplicate = new StructuredBufferAttribute<float>(c.NextSubContext(), "Age");
        BufferInput<GpuStruct> Build(params IAttribute[] fields)
        {
            storage.Prepare();
            foreach (var field in fields) storage.DeclareField(field);
            storage.Finish();
            storage.GetBuffer(out var input, out var count);
            Assert.That(count, Is.Zero);
            Assert.That(input.BufferValue, Is.Null);
            return input;
        }

        var first = Build(position, age, duplicate);
        Assert.That(storage.Stride, Is.EqualTo(16));
        Assert.That(first.Type.Ins.Select(m => m.Name), Is.EqualTo(new[] { "Position", "Age" }));
        var vertices = storage.GetVertexDeclaration();
        Assert.That(vertices.VertexStride, Is.EqualTo(16));
        Assert.That(vertices.VertexElements.Select(e => e.SemanticName), Is.EqualTo(new[] { "POSITION", "AGE" }));
        var generation = storage.Generation;
        Assert.That(Build(position, duplicate), Is.SameAs(first));
        Assert.That(storage.GetVertexDeclaration(), Is.SameAs(vertices));
        Assert.That(storage.Generation, Is.EqualTo(generation));
        Assert.That(Build(age, position), Is.Not.SameAs(first));
        Assert.That(storage.GetVertexDeclaration().VertexElements.Select(e => e.SemanticName),
            Is.EqualTo(new[] { "AGE", "POSITION" }));
        Assert.That(storage.Generation, Is.EqualTo(generation + 1));
        Build(position);
        Assert.That(storage.Stride, Is.EqualTo(12));
        Assert.Throws<InvalidOperationException>(storage.Finish);
    }

    [Test]
    public void RejectsUnsupportedFieldsAndFailedResizePreservesCommittedView()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        using var storage = new StructuredBufferStorage(c.NextSubContext());
        var age = new StructuredBufferAttribute<float>(c.NextSubContext(), "Age");
        Assert.Throws<InvalidOperationException>(() => storage.DeclareField(age));
        storage.Prepare();
        storage.DeclareField(age);
        storage.Finish();
        storage.GetBuffer(out var first, out _);
        var generation = storage.Generation;
        Assert.Throws<ArgumentOutOfRangeException>(() => storage.Update(-1));
        storage.Update(int.MaxValue);
        storage.Prepare();
        Assert.Throws<InvalidOperationException>(storage.Finish);
        storage.Prepare();
        storage.DeclareField(age);
        Assert.Throws<InvalidOperationException>(() => storage.DeclareField(
            new StructuredBufferAttribute<int>(c.NextSubContext(), "Age")));
        Assert.Throws<NotSupportedException>(() => storage.DeclareField(
            new StructuredBufferAttribute<bool>(c.NextSubContext(), "Active")));
        Assert.Throws<NotSupportedException>(() => storage.DeclareField(
            new StructuredBufferAttribute<float>(c.NextSubContext(), "Weights", theArrayCount: 2)));
        Assert.Throws<OverflowException>(storage.Finish);
        storage.GetBuffer(out var current, out var count);
        Assert.That(current, Is.SameAs(first));
        Assert.That(count, Is.Zero);
        Assert.That(storage.Generation, Is.EqualTo(generation));
        storage.Dispose();
        Assert.Throws<ObjectDisposedException>(() => storage.GetBuffer(out _, out _));
    }

    [Test]
    public void DirectStagesUseTheirOwnBufferAndDetachBeforeReuse()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        using var first = new StructuredBufferStorage(c.NextSubContext(), "Particles");
        using var second = new StructuredBufferStorage(c.NextSubContext());
        using var runtime = new ComputeRuntime(_ => { }, _ => { });
        var field = new StructuredBufferAttribute<float>(c.NextSubContext(), "Age");
        var write = new AssignValue<float>(c.NextSubContext(), field, new ConstantValue<float>(1f));
        var stage = new CreateStageSource();
        stage.Update(first, write, out var a, out _, out _);
        Assert.That(a.EffectName, Is.EqualTo("ComputeStage"));
        Assert.That(a.WriteAttributes, Is.True);
        Assert.That(a.IterationCount, Is.EqualTo(1));
        var b = a with { Resource = second };
        bool Run(int expected, params IComputeStageInput[] pins)
        {
            runtime.Update(pins.ToSpread(), out _, out var changed, out var count);
            Assert.That(count, Is.EqualTo(expected));
            return changed;
        }
        Assert.That(Run(2, a, a, b), Is.True);
        Assert.That(runtime.HasPrepared(first), Is.True);
        Assert.That(runtime.HasPrepared(second), Is.True);
        Assert.That(Run(2, a, a, b), Is.False);
        stage.Update(first, write, out var repeated, out _, out _, iterationCount: 3);
        Assert.That(repeated.IterationCount, Is.EqualTo(3));
        Assert.That(Run(2, repeated, a, b), Is.False);
        stage.Update(first, write, out var forced, out _, out _, forceRecompile: true);
        Assert.That(Run(2, forced, a, b), Is.True);
        Assert.That(Run(2, forced, a, b), Is.False);
        Assert.That(Run(2, forced with { WriteAttributes = false }, a, b), Is.True);
        Assert.Throws<InvalidOperationException>(() => Run(2, a, b, a));
        Assert.That(runtime.PreparedBindings, Is.Null);
        Assert.That(runtime.HasPrepared(second), Is.False);
        Assert.That(Run(1, b), Is.True);
        Assert.That(runtime.HasPrepared(first), Is.False);
        Assert.That(runtime.HasPrepared(second), Is.True);
        using var group = new StructuredBufferBindings(c.NextSubContext());
        group.Update(null, new[] { a }.ToSpread(), out var bindings, out _, out _, out _, out _, enabled: false);
        Assert.That(group.Enabled, Is.False);
        Assert.That(group.Resource, Is.SameAs(first));
        Assert.That(Run(2, bindings, b), Is.True);
        group.Update(first, new[] { a }.ToSpread(), out bindings, out _, out _, out _, out _);
        Assert.That(group.Enabled, Is.True);
        Assert.That(Run(2, bindings, b), Is.False);
        Assert.Throws<InvalidOperationException>(() => group.Update(first, b, out _, out _, out _, out _));
    }

    [Test]
    public void DirectStagesSkipEmptyPinsConsistentlyAndPreserveOrder()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        using var first = new StructuredBufferStorage(c.NextSubContext(), "First");
        using var second = new StructuredBufferStorage(c.NextSubContext(), "Second");
        using var runtime = new ComputeRuntime(_ => { }, _ => { });
        var position = new StructuredBufferAttribute<Vector3>(c.NextSubContext(), "Position");
        var age = new StructuredBufferAttribute<float>(c.NextSubContext(), "Age");
        var size = new StructuredBufferAttribute<float>(c.NextSubContext(), "Size");
        var writePosition = new AssignValue<Vector3>(c.NextSubContext(), position, new ConstantValue<Vector3>(Vector3.Zero));
        var writeAge = new AssignValue<float>(c.NextSubContext(), age, new ConstantValue<float>(1f));
        var writeSize = new AssignValue<float>(c.NextSubContext(), size, new ConstantValue<float>(2f));
        var stage = new CreateStageSource();
        stage.Update(first, writePosition, out var a1, out _, out _);
        stage.Update(first, writeAge, out var a2, out _, out _);
        stage.Update(first, null, out var aEmpty, out _, out _);
        stage.Update(second, writeSize, out var b, out _, out _);
        stage.Update(second, null, out var bEmpty, out _, out _);
        Assert.That(aEmpty.Graph, Is.Null);
        Assert.That(aEmpty.Resource, Is.SameAs(first));
        Assert.That(bEmpty.Graph, Is.Null);
        Assert.That(bEmpty.Resource, Is.SameAs(second));

        string[] Fields(StructuredBufferStorage storage)
        {
            storage.GetBuffer(out var input, out _);
            return input.Type.Ins.Select(m => m.Name).ToArray();
        }
        bool Run(int expected, params IComputeStageInput[] pins)
        {
            runtime.Update(pins.ToSpread(), out _, out var changed, out var count);
            Assert.That(count, Is.EqualTo(expected));
            return changed;
        }

        Assert.That(Run(1, a1, null, a2), Is.True);
        Assert.That(runtime.HasPrepared(first), Is.True);
        Assert.That(first.Stride, Is.EqualTo(16));
        Assert.That(Fields(first), Is.EqualTo(new[] { "Position", "Age" }));
        var generation = first.Generation;

        Assert.That(Run(1, a1, a2), Is.False);
        Assert.That(Run(1, a1, default(ComputeStageSource), a2), Is.False);
        Assert.That(Run(1, a1, aEmpty, a2), Is.False);
        Assert.That(Run(1, a1, bEmpty, a2), Is.False);
        Assert.That(Run(1, null, aEmpty, a1, default(ComputeStageSource), bEmpty, a2, aEmpty, null), Is.False);
        Assert.That(first.Generation, Is.EqualTo(generation));

        Assert.That(Run(1, a2, default(ComputeStageSource), a1), Is.True);
        Assert.That(first.Generation, Is.EqualTo(generation + 1));
        Assert.That(Fields(first), Is.EqualTo(new[] { "Age", "Position" }));
        Assert.That(Run(1, null, a2, aEmpty, a1, default(ComputeStageSource)), Is.False);

        Assert.That(Run(2, null, a1, default(ComputeStageSource), a2, aEmpty, b, null), Is.True);
        Assert.That(Fields(first), Is.EqualTo(new[] { "Position", "Age" }));
        Assert.That(Fields(second), Is.EqualTo(new[] { "Size" }));
        Assert.That(Run(2, a1, a2, b), Is.False);
        Assert.That(Run(0, null, default(ComputeStageSource), aEmpty, bEmpty), Is.True);
        Assert.That(runtime.PreparedBindings, Is.Null);
        Assert.That(Run(0, null, aEmpty), Is.False);
    }

    [Test]
    public void DirectStageGapsDoNotHideRealGroupBoundariesOrLoseRevisions()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        using var first = new StructuredBufferStorage(c.NextSubContext());
        using var second = new StructuredBufferStorage(c.NextSubContext());
        var age = new StructuredBufferAttribute<float>(c.NextSubContext(), "Age");
        var write = new AssignValue<float>(c.NextSubContext(), age, new ConstantValue<float>(1));
        new CreateStageSource().Update(first, write, out var a, out _, out _);
        var b = a with { Resource = second };
        using var sequence = new StageSequence();
        IStageBindings Resolve(params IComputeStageInput[] pins) => sequence.Resolve(pins);
        Assert.That(Resolve(a, null, a, b), Is.SameAs(sequence));
        var revision = StageSequence.ReadRevision(sequence);
        Assert.Throws<InvalidOperationException>(() => Resolve(a, null, b, default(ComputeStageSource), a));
        Assert.Throws<InvalidOperationException>(() => Resolve(a, b with { Enabled = false }, a));
        Assert.Throws<InvalidOperationException>(() => Resolve(a, b with { Resource = null }, a));
        Assert.That(Resolve(a, a, b), Is.SameAs(sequence));
        Assert.That(StageSequence.ReadRevision(sequence), Is.EqualTo(revision));
        Assert.That(Resolve(a, b), Is.SameAs(sequence));
        Assert.That(StageSequence.ReadRevision(sequence), Is.EqualTo(revision + 1));
        Resolve(a);
        using var group = new StructuredBufferBindings(c.NextSubContext());
        group.Update(second, new[] { b }.ToSpread(), out var bindings, out _, out _, out _, out _);
        Assert.Throws<InvalidOperationException>(() => Resolve(a, null, bindings, a));
        Assert.That(Resolve(a, default(ComputeStageSource), a, bindings), Is.SameAs(sequence));
    }

    [Test]
    public void VertexSetupPublishesCommittedFieldsFromOneRecordBeforeSpriteExpansion()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        using var storage = new StructuredBufferStorage(c.NextSubContext());
        storage.Update(0);
        storage.Prepare();
        storage.DeclareField(new StructuredBufferAttribute<Vector3>(c.NextSubContext(), "PPosition"));
        storage.DeclareField(new StructuredBufferAttribute<int>(c.NextSubContext(), "IsActive"));
        storage.DeclareField(new StructuredBufferAttribute<float>(c.NextSubContext(), "Size"));
        storage.Finish();
        storage.GetBuffer(out var input, out _);
        var index = new Semantic<uint>(c.NextSubContext(), "RecordIndex", true, "SV_VertexID");
        var record = new BufferGet<GpuStruct>(c.NextSubContext(), input,
            new IntrinsicFunction<int>(c.NextSubContext(), "int", null, [index]), input.Type);
        var setup = new VertexStreams(c.NextSubContext(), record, input.Type);
        var code = setup.BuildSourceCode();
        Assert.That(code.Split(input.ID + "["), Has.Length.EqualTo(2));
        foreach (var name in new[] { "PPosition", "IsActive", "Size" })
            Assert.That(code, Does.Contain($"streams.{name} = {record.ID}.{name};"));
        var declarations = setup.PropertyForTree<string>("Streams");
        Assert.That(declarations, Does.Contain("    stage stream float3 PPosition : PPOSITION;"));
        Assert.That(declarations, Does.Contain("    stage stream int IsActive : ISACTIVE;"));
        Assert.That(declarations, Does.Contain("    stage stream float Size : SIZE;"));
    }

    [Test]
    public void DrawGraphNeedsPreparedStorageAndExplicitMeshTakesPriority()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        using var storage = new StructuredBufferStorage(NodeContext.CurrentRoot);
        using var runtime = new ComputeRuntime(_ => { }, _ => { });
        using var view = new StructuredBufferRenderView(NodeContext.CurrentRoot);
        var mesh = new Stride.Rendering.Mesh();

        void Check(StructuredBufferStorage resource, ComputeRuntime system, Stride.Rendering.Mesh supplied,
            bool enabled, bool expectedDraw)
        {
            view.Update(resource, supplied, system, true, out var buffer, out var declaration, out var build,
                out var draw, out var selected, out var setup, out var invoke, enabled);
            Assert.That(buffer, Is.Null);
            Assert.That(declaration, Is.Null);
            Assert.That(build || invoke, Is.False);
            Assert.That(draw, Is.EqualTo(expectedDraw));
            Assert.That(selected, Is.SameAs(supplied));
            Assert.That(setup, Is.Null);
        }

        Check(storage, null, null, true, false);
        Check(null, runtime, null, true, false);
        Check(storage, runtime, null, true, false);
        Check(storage, runtime, mesh, true, true);
        Check(storage, runtime, mesh, false, false);
    }

    [Test]
    public void RenderViewSkipsEmptyStorageAndRespectsExplicitMeshAndEnabled()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        using var storage = new StructuredBufferStorage(NodeContext.CurrentRoot);
        using var view = new StructuredBufferRenderView();
        var mesh = new Stride.Rendering.Mesh();
        view.Update(storage, null, null, out var buffer, out var declaration, out var build, out var draw);
        Assert.That(buffer, Is.Null);
        Assert.That(declaration, Is.Null);
        Assert.That(build || draw, Is.False);
        view.Update(null, mesh, null, out _, out _, out build, out draw);
        Assert.That(build, Is.False);
        Assert.That(draw, Is.True);
        view.Update(storage, mesh, null, out _, out _, out build, out draw, enabled: false);
        Assert.That(build || draw, Is.False);
        storage.Dispose();
        view.Update(storage, null, null, out _, out _, out build, out draw);
        Assert.That(build || draw, Is.False);
        view.Dispose();
    }

    [Test]
    public void ResourceControlsAreUpdatePinsAndRenamingDoesNotInvalidateTheLayout()
    {
        var type = typeof(StructuredBufferStorage);
        var create = type.GetConstructors().Single(c => c.CustomAttributes.Any(a => a.AttributeType == typeof(FragmentAttribute)));
        var update = type.GetMethods().Single(m => m.CustomAttributes.Any(a => a.AttributeType == typeof(FragmentAttribute)));
        Assert.That(create.GetParameters().Select(p => p.Name), Is.EqualTo(new[] { "nodeContext" }));
        Assert.That(update.GetParameters().Where(p => !p.IsOut).Select(p => p.Name),
            Is.EqualTo(new[] { "name", "elementCount", "threadGroupSize" }));

        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        using var storage = new StructuredBufferStorage(NodeContext.CurrentRoot, "A");
        storage.Update(out _, out _, 0);
        Assert.That(storage.Name, Is.EqualTo("A"));
        var field = new StructuredBufferAttribute<float>(NodeContext.CurrentRoot, "Age");
        void Prepare()
        {
            storage.Prepare();
            storage.DeclareField(field);
            storage.Finish();
        }
        Prepare();
        var generation = storage.Generation;
        storage.Update("B", out _, out var stride, 0, 64);
        Prepare();
        Assert.That(storage.Name, Is.EqualTo("B"));
        Assert.That(stride, Is.EqualTo(sizeof(float)));
        Assert.That(storage.ThreadGroupSize, Is.EqualTo(64));
        Assert.That(storage.Generation, Is.EqualTo(generation));
        storage.Update(null, out _, out _, 0);
        Assert.That(storage.Name, Is.Empty);
    }

    [Test]
    public void ResourceDebugPinsUseTheCommittedViewAndDispatchWidthIsValidated()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        using var storage = new StructuredBufferStorage(NodeContext.CurrentRoot, "Test");
        storage.Update(out var buffer, out var stride);
        storage.GetSize(out var size);
        Assert.That(size.X, Is.EqualTo(1000));
        Assert.That(storage.ThreadGroupSize, Is.EqualTo(256));
        Assert.That(buffer, Is.Null);
        Assert.That(stride, Is.Zero);
        storage.Update(out _, out _, 257, 64);
        Assert.That(default(DispatchDomain).Resolve(257, StructuredKernel.ResourceThreads(storage)).Groups.X, Is.EqualTo(5));
        Assert.Throws<ArgumentOutOfRangeException>(() => storage.Update(out _, out _, 257, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => storage.Update(out _, out _, 257, 1025));
    }

    [Test]
    public void OrderedSourcesShareOneLayoutAndRecoverAfterAConflict()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        using var storage = new StructuredBufferStorage(c.NextSubContext());
        using var group = new StructuredBufferBindings(c.NextSubContext());
        using var runtime = new ComputeRuntime(_ => { }, _ => { });
        var mesh = new StructuredBufferMesh(c.NextSubContext());
        var position = new StructuredBufferAttribute<Vector3>(c.NextSubContext(), "Position");
        var colour = new StructuredBufferAttribute<Vector4>(c.NextSubContext(), "Color");
        var a = new ComputeStageSource(new AssignValue<Vector3>(c.NextSubContext(), position,
            new ConstantValue<Vector3>(Vector3.Zero)), "Position", true);
        var b = new ComputeStageSource(new AssignValue<Vector4>(c.NextSubContext(), colour,
            new ConstantValue<Vector4>(Vector4.One)), "Colour", true);

        bool Update(params ComputeStageSource[] sources)
        {
            group.UpdateSources(storage, sources, out var bindings, out _, out _, out _, out var stages);
            Assert.That(stages, Is.EqualTo(sources.Count(s => s.Graph != null)));
            // The native VL group supplies its revision through the single Compute Stage link.
            runtime.Update(bindings, 0, out var renderer, out var changed, out var resources);
            Assert.That(resources, Is.EqualTo(stages > 0 ? 1 : 0));
            mesh.Update(renderer, out var points, out var instance, out var count, out var stride, out var ready);
            Assert.That(ready, Is.False);
            Assert.That(points, Is.Null);
            Assert.That(instance, Is.Null);
            Assert.That(count, Is.Zero);
            Assert.That(stride, Is.EqualTo(stages > 0 ? storage.Stride : 0));
            mesh.Update(renderer, storage, out _, out _, out var setup, out _, out _, out var readyWithResource);
            Assert.That(readyWithResource, Is.False);
            Assert.That(setup, Is.Null);
            return changed;
        }

        Assert.That(Update(a, default, b), Is.True);
        Assert.That(storage.Stride, Is.EqualTo(28));
        var generation = storage.Generation;
        Assert.That(Update(a, default, b with { Enabled = false }), Is.False);
        Assert.That(Update(a, b), Is.True);
        Assert.That(storage.Generation, Is.EqualTo(generation));
        Assert.That(Update(b, a), Is.True);
        Assert.That(storage.Generation, Is.EqualTo(generation + 1));
        storage.GetBuffer(out var input, out _);
        Assert.That(input.Type.Ins.Select(m => m.Name), Is.EqualTo(new[] { "Color", "Position" }));
        var invalid = new StructuredBufferAttribute<float>(c.NextSubContext(), "Position");
        var conflict = new ComputeStageSource(new AssignValue<float>(c.NextSubContext(), invalid,
            new ConstantValue<float>(1f)), "Conflict", true);
        Assert.Throws<InvalidOperationException>(() => Update(a, conflict));
        Assert.That(runtime.PreparedBindings, Is.Null);
        Assert.That(Update(a, b), Is.True);
        Assert.That(Update(default, default), Is.True);
        Assert.That(group.Resource, Is.Null);
    }

    [Test]
    public void NativePassUsesRuntimeInvalidationAndReleasesItsResourceClaim()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        using var storage = new StructuredBufferStorage(c.NextSubContext());
        using var other = new StructuredBufferStorage(c.NextSubContext());
        using var pass = new StructuredBufferBindings(c.NextSubContext());
        using var second = new StructuredBufferBindings(c.NextSubContext());
        using var runtime = new ComputeRuntime(_ => { }, _ => { });
        var field = new StructuredBufferAttribute<float>(c.NextSubContext(), "Age");
        var graph = new AssignValue<float>(c.NextSubContext(), field, new ConstantValue<float>(1f));
        var source = new ComputeStageSource(graph, "Initialise", true);
        bool Update(StructuredBufferStorage target)
        {
            pass.Update(target, source, out var bindings, out var ticket, out _, out _);
            runtime.Update(bindings, ticket, out _, out var changed, out var count);
            Assert.That(count, Is.EqualTo(1));
            return changed;
        }
        Assert.That(Update(storage), Is.True);
        Assert.That(storage.Stride, Is.EqualTo(4));
        Assert.That(Update(storage), Is.False);
        Assert.Throws<InvalidOperationException>(() => second.Update(storage, source, out _, out _, out _, out _));
        Assert.That(Update(other), Is.True);
        second.Update(storage, source, out _, out _, out _, out _);
        second.Dispose();
        Assert.That(Update(storage), Is.True);
        pass.Update(storage, default, out var disconnected, out _, out _, out _);
        Assert.That(disconnected, Is.Null);
        using var replacement = new StructuredBufferBindings(c.NextSubContext());
        replacement.Update(storage, source, out _, out _, out _, out _);
        replacement.Update(null, source, out disconnected, out _, out _, out _);
        Assert.That(disconnected, Is.Null);
        Assert.That(Update(storage), Is.True);
    }
}
