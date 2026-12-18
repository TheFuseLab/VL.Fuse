using System;
using System.Threading;
using Fuse;
using Fuse.compute;
using NUnit.Framework;
using Stride.Core.Mathematics;
using VL.App.ConsoleHost;
using VL.Core;
using VL.Lib.Collections;

namespace PatchTests;

[TestFixture]
[Apartment(ApartmentState.STA)]
public class ObjectPoolTests
{
    [Test]
    public void ParticleEmissionCollectsOnceForAllPinsAndKeepsControlsLive()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        using var pool = new ObjectPool(c.NextSubContext());
        var field = new StructuredBufferAttribute<int>(c.NextSubContext(), "IsActive");
        var clear = new AssignValue<int>(c.NextSubContext(), field, new ConstantValue<int>(0));
        var birth = new AssignValue<int>(c.NextSubContext(), field, new ConstantValue<int>(1));
        var sample = new ConstantValue<float>(0.25f);
        pool.Update(new ConstantValue<bool>(false), clear, out var collect, out var slots);
        var stage = new BindParticleEmission(c.NextSubContext());
        var emitter = new ParticleProbabilityEmitter();
        emitter.Update(null, birth, out var first, out _, out _, 17);
        var second = new ParticleBirth(new ConstantValue<float>(1), birth, 43, true);
        using var storage = new StructuredBufferStorage(c.NextSubContext());
        using var group = new StructuredBufferBindings(c.NextSubContext());
        var integration = new ComputeStageSource(clear, "IntegrationStage", true);
        int Run(ParticleBirth spec, bool enabled, out ComputeStageSource output)
        {
            stage.Update(null, new[] { spec, second }.ToSpread(), collect, sample, out output,
                out _, out var gpu, enabled);
            Assert.That(gpu, Is.Not.Null);
            var before = output.Preparation.Sources.ToArray();
            Assert.That(before.Length, Is.EqualTo(2));
            Assert.That(before[0].Graph, Is.SameAs(collect.Graph));
            Assert.That(before[0].Enabled, Is.EqualTo(enabled));
            Assert.That(before[1].Domain.Pool, Is.SameAs(slots));
            Assert.That(before[1].Enabled, Is.EqualTo(enabled && spec.Enabled));
            Assert.That(before[1].ConsumeLimit, Is.EqualTo(spec.Limit));
            Assert.That(output.Domain.Pool, Is.SameAs(slots));
            Assert.That(output.ConsumeLimit, Is.EqualTo(43));
            Assert.That(output.Enabled, Is.EqualTo(enabled));
            group.UpdateSources(storage, [output, integration], out _, out var ticket, out _, out _, out var count);
            Assert.That(count, Is.EqualTo(4));
            return ticket;
        }

        var initial = Run(first, true, out var original);
        Assert.That(Run(first, true, out var same), Is.EqualTo(initial));
        Assert.That(same.Preparation, Is.SameAs(original.Preparation));
        Assert.That(Run(first with { Limit = 7, Enabled = false }, true, out _), Is.EqualTo(initial));
        Assert.That(Run(first, false, out _), Is.EqualTo(initial));
        Assert.That(original.Preparation.Sources[1].ConsumeLimit, Is.EqualTo(17));
        stage.Update(null, Array.Empty<ParticleBirth>().ToSpread(), collect, sample, out var empty, out _, out _);
        Assert.That(empty, Is.EqualTo(collect));
        group.UpdateSources(storage, [empty, integration], out _, out _, out _, out _, out var remaining);
        Assert.That(remaining, Is.EqualTo(2));
        stage.Update(null, new[] { first }.ToSpread(), default, sample, out var missing, out _, out var counter);
        Assert.That(missing.Graph, Is.Null);
        Assert.That(counter, Is.Null);
    }

    [Test]
    public void ReturningToAnAllocationPreservesItsRecordsUntilResetOrReplacement()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var pool = new FreeSlots(new NodeSubContextFactory(NodeContext.CurrentRoot));
        var a = new object();
        var b = new object();

        void Step(object allocation, long generation, bool initialize, bool publish = true)
        {
            pool.Begin(allocation, generation);
            Assert.That(pool.Initialize.Value, Is.EqualTo(initialize ? 1 : 0));
            if (publish) pool.Commit(allocation, generation);
        }

        Step(a, 1, true);
        Step(b, 1, true);
        Step(a, 1, false);
        Step(b, 1, false);
        pool.RequestReset();
        Step(b, 1, true, publish: false);
        Step(a, 1, false);
        Step(b, 1, true);
        Step(b, 1, false);
        Step(a, 2, true);
        Step(b, 1, false);
        Step(a, 2, false);
        Step(new object(), 2, true);
    }

    [Test]
    public void ReservationsAreDisjointClippedAndResetOnEveryExecution()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var pool = new FreeSlots(new NodeSubContextFactory(NodeContext.CurrentRoot));
        var buffer = new object();
        pool.Begin(buffer, 0);
        Assert.That(pool.Initialize.Value, Is.EqualTo(1));
        Assert.That(pool.Reserve(-1, 531), Is.EqualTo((0, 0)));
        Assert.That(pool.Reserve(257, 531), Is.EqualTo((0, 257)));
        Assert.That(pool.Reserve(int.MaxValue, 531), Is.EqualTo((257, 274)));
        Assert.That(pool.Reserve(12, 531), Is.EqualTo((531, 0)));
        pool.Commit(buffer, 0);
        pool.Begin(buffer, 0);
        Assert.That(pool.Initialize.Value, Is.Zero);
        Assert.That(pool.Reserve(1, 531), Is.EqualTo((0, 1)));
        pool.RequestReset();
        pool.Begin(buffer, 0);
        Assert.That(pool.Initialize.Value, Is.EqualTo(1));
        // An unsuccessful or skipped draw cannot acknowledge a pending reset.
        pool.Begin(buffer, 0);
        Assert.That(pool.Initialize.Value, Is.EqualTo(1));
        pool.Commit(buffer, 0);
        pool.Begin(buffer, 1);
        Assert.That(pool.Initialize.Value, Is.EqualTo(1));
        Assert.That(pool.Reserve(1, 0), Is.EqualTo((0, 0)));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void LiveAmountResetAndEnableDoNotRebuildTheGroup(bool persistent)
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        using var pool = new ObjectPool(c.NextSubContext(), persistent);
        var emitter = new EmissionStage();
        var keep = new ConstantValue<bool>(false);
        var field = new StructuredBufferAttribute<int>(c.NextSubContext(), "IsActive");
        var clear = new AssignValue<int>(c.NextSubContext(), field, new ConstantValue<int>(0));
        var birth = new AssignValue<int>(c.NextSubContext(), field, new ConstantValue<int>(1));
        using var storage = new StructuredBufferStorage(c.NextSubContext());
        using var group = new StructuredBufferBindings(c.NextSubContext());
        using var runtime = new ComputeRuntime(_ => { }, _ => { });
        bool Run(int amount, bool reset, bool enabled)
        {
            pool.Update(keep, clear, out var collect, out var slots, reset);
            emitter.Update(slots, birth, amount, out var emit, enabled);
            Assert.That(emit.ConsumeLimit, Is.EqualTo(System.Math.Max(0, amount)));
            Assert.That(emit.Enabled, Is.EqualTo(enabled));
            Assert.Throws<InvalidOperationException>(() => collect.OnRange(0, 2));
            Assert.Throws<InvalidOperationException>(() => emit.OnRange(0, 2));
            group.UpdateSources(storage, [collect, emit], out var bindings, out var ticket, out _, out _, out var stages);
            runtime.Update(bindings, ticket, out _, out var changed, out var count);
            Assert.That(stages, Is.EqualTo(2));
            Assert.That(count, Is.EqualTo(1));
            Assert.That(storage.Stride, Is.EqualTo(sizeof(int)));
            return changed;
        }

        Assert.That(Run(12, false, true), Is.True);
        Assert.That(Run(-2, true, true), Is.False);
        Assert.That(Run(257, false, false), Is.False);
        pool.Update(null, clear, out var missing, out var disconnected);
        Assert.That(missing.Graph, Is.Null);
        Assert.That(disconnected, Is.Null);
        emitter.Update(disconnected, birth, 5, out var empty);
        Assert.That(empty.Graph, Is.Null);
        pool.Dispose();
        Assert.Throws<ObjectDisposedException>(() => Run(1, false, true));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void EmissionChecksTheGpuCountBeforeReadingAnIndex(bool persistent)
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        using var pool = new ObjectPool(c.NextSubContext(), persistent);
        var field = new StructuredBufferAttribute<int>(c.NextSubContext(), "Occupied");
        var clear = new AssignValue<int>(c.NextSubContext(), field, new ConstantValue<int>(0));
        var birth = new AssignValue<int>(c.NextSubContext(), field, new ConstantValue<int>(1));
        pool.Update(new ConstantValue<bool>(true), clear, out var collect, out var slots);
        var emit = new EmissionStage();
        Assert.Throws<InvalidOperationException>(() => emit.Update(slots, collect.Graph, 1, out _));
        emit.Update(slots, birth, 257, out var source);
        var type = new DynamicStruct<GpuStruct>(c.NextSubContext(), [field], "Record", new GpuStruct());
        var input = new BufferInput<GpuStruct>(c.NextSubContext(),
            new BufferTypeTracker<GpuStruct>(type, BufferType.RW), type);
        var window = new ValueInput<Int2>(c.NextSubContext(), "Window");
        string Compile(ShaderNode<GpuVoid> graph)
        {
            AbstractShaderNode.ResetBuildSourceCodeCache();
            return graph.BuildSourceCode();
        }
        var gather = new StructuredFields(collect.Graph).Bind(c.NextSubContext(), input, 531, Compile);
        Assert.That(gather, Does.Contain(slots.Initialize.ID).And.Contain("InterlockedAdd"));
        var code = new StructuredFields(source.Graph).Bind(c.NextSubContext(), input, 531, Compile,
            source.Domain, window: window);
        if (persistent)
        {
            var queued = slots.Selection.Queued.ID + "[streams.DispatchThreadId.x]";
            Assert.That(gather.IndexOf(queued, StringComparison.Ordinal),
                Is.InRange(0, gather.IndexOf(input.ID + "[", StringComparison.Ordinal) - 1));
            Assert.That(gather, Does.Contain(queued + " = 0").And.Contain(queued + " = 1"));
            Assert.That(code, Does.Contain(slots.Selection.Snapshot.ID + "[3]")
                .And.Contain(slots.Selection.Header.ID + "[3] = availableSlots - takeSlots")
                .And.Contain(slots.Selection.Queued.ID + "["));
            Assert.That(code.IndexOf(">= takeSlots", StringComparison.Ordinal),
                Is.InRange(0, code.IndexOf(slots.Selection.Indices.ID + "[", StringComparison.Ordinal) - 1));
            return;
        }
        var amount = code.IndexOf(window.ID + ".y", StringComparison.Ordinal);
        var count = code.IndexOf(slots.Selection.Header.ID + "[3]", StringComparison.Ordinal);
        var index = code.IndexOf(slots.Selection.Indices.ID + "[slot]", StringComparison.Ordinal);
        Assert.That(amount, Is.GreaterThanOrEqualTo(0).And.LessThan(count));
        Assert.That(index, Is.GreaterThan(count).And.LessThan(code.IndexOf(input.ID + "[", StringComparison.Ordinal)));
    }

    [Test]
    public void FilteredEmittersReuseGraphsAndRejectBeforeBirthWrites()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        using var pool = new PersistentObjectPool(c.NextSubContext());
        var field = new StructuredBufferAttribute<int>(c.NextSubContext(), "Occupied");
        var clear = new AssignValue<int>(c.NextSubContext(), field, new ConstantValue<int>(0));
        var birth = new AssignValue<int>(c.NextSubContext(), field, new ConstantValue<int>(1));
        var condition = new ValueInput<bool>(c.NextSubContext(), "Allow");
        var sample = new ValueInput<float>(c.NextSubContext(), "Sample");
        var threshold = new ValueInput<float>(c.NextSubContext(), "Probability");
        pool.Update(condition, clear, out var collect, out var slots);
        Assert.That(collect.Name, Is.EqualTo(nameof(PersistentObjectPool)));
        var gated = new ConditionalEmitter(c.NextSubContext());
        var random = new ProbabilityEmitter(c.NextSubContext());
        gated.Update(slots, birth, condition, out var first);
        gated.Update(slots, birth, condition, out var paused, -1, false);
        Assert.That(paused.Enabled, Is.False);
        Assert.That(paused.ConsumeLimit, Is.Zero);
        Assert.That(paused.Graph, Is.SameAs(first.Graph));
        Assert.That(first.ConsumeLimit, Is.EqualTo(1000000));
        gated.Update(slots, birth, null, out var noCondition);
        Assert.That(noCondition.Graph, Is.Null);
        random.Update(slots, birth, null, threshold, out var noSample);
        Assert.That(noSample.Graph, Is.Null);
        random.Update(slots, birth, sample, null, out var fallback);
        Assert.That(fallback.Graph, Is.Not.Null);
        random.Update(slots, birth, sample, threshold, out var second, 29);
        threshold.Value = 0.7f;
        random.Update(slots, birth, sample, threshold, out var changed, 43);
        Assert.That(changed.Graph, Is.SameAs(second.Graph).And.Not.SameAs(fallback.Graph));
        Assert.That(changed.ConsumeLimit, Is.EqualTo(43));
        Assert.Throws<InvalidOperationException>(() => gated.Update(slots, collect.Graph, condition, out _));
        var type = new DynamicStruct<GpuStruct>(c.NextSubContext(), [field], "Record", new GpuStruct());
        var input = new BufferInput<GpuStruct>(c.NextSubContext(),
            new BufferTypeTracker<GpuStruct>(type, BufferType.RW), type);
        foreach (var (source, expression) in new[] { (first, condition.ID), (second, sample.ID + " < " + threshold.ID) })
        {
            AbstractShaderNode.ResetBuildSourceCodeCache();
            var code = new StructuredFields(source.Graph).Bind(c.NextSubContext(), input, 531,
                graph => graph.BuildSourceCode(), source.Domain, window: new ValueInput<Int2>(c.NextSubContext(), "Window"));
            var gate = code.IndexOf($"if (!({expression})) return;", StringComparison.Ordinal);
            Assert.That(gate, Is.GreaterThan(code.IndexOf(slots.Selection.Queued.ID + "[", StringComparison.Ordinal))
                .And.LessThan(code.LastIndexOf(input.ID + "[", StringComparison.Ordinal)));
        }
    }
}
