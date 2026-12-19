using System;
using System.Collections.Generic;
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
public class StructuredKernelTests
{
    private class Host : IStructuredStageHost
    {
        private int _ticket;
        public bool FailGet;
        public List<IAttribute> Fields { get; } = new();
        public void NextTicket(out int ticket) => ticket = ++_ticket;
        public void DeclareField(IAttribute attribute) => Fields.Add(attribute);
        public void GetBuffer(out BufferInput<GpuStruct> buffer, out int count)
        {
            if (FailGet) throw new InvalidOperationException("Provider unavailable.");
            buffer = null;
            count = 0;
        }
    }

    private sealed class DispatchHost : Host, IStructuredDispatchHost
    {
        public int Width { get; set; }
        public void GetThreadGroupSize(out Int3 threadGroupSize) => threadGroupSize = new Int3(Width, 1, 1);
    }

    [Test]
    public void DefaultDispatchUsesTheCurrentResourceWidthAndPreservesLegacyHosts()
    {
        static DispatchPlan Resolve(IStructuredStageHost host) =>
            default(DispatchDomain).Resolve(257, StructuredKernel.ResourceThreads(host));

        var host = new DispatchHost { Width = 64 };
        var first = Resolve(host);
        Assert.That(first.Threads, Is.EqualTo(new Int3(64, 1, 1)));
        Assert.That(first.Groups, Is.EqualTo(new Int3(5, 1, 1)));
        host.Width = 256;
        var second = Resolve(host);
        Assert.That(second.Threads, Is.EqualTo(new Int3(256, 1, 1)));
        Assert.That(second.Groups, Is.EqualTo(new Int3(2, 1, 1)));
        Assert.That(Resolve(new Host()), Is.EqualTo(second));
        host.Width = 0;
        Assert.Throws<ArgumentOutOfRangeException>(() => Resolve(host));
    }

    private static BufferInput<GpuStruct> Buffer(NodeSubContextFactory context, params IStructuredField[] fields)
    {
        var members = Array.ConvertAll(fields, f => f.ShaderNode);
        var type = new DynamicStruct<GpuStruct>(context.NextSubContext(), members, "Particle", new GpuStruct());
        return new BufferInput<GpuStruct>(context.NextSubContext(), new BufferTypeTracker<GpuStruct>(type), type);
    }

    [Test]
    public void ResourceIdentityAdvancesTicketOnlyOnReassignment()
    {
        using var kernel = new StructuredKernel(null);
        var host = new Host();
        int Ticket(object resource)
        {
            kernel.Update(default, host, out var ticket, out _, out _, out _, out _, resource);
            return ticket;
        }

        // Even providers with equal values can own different GPU buffers.
        var a = new string('A', 1);
        var b = new string('A', 1);
        var first = Ticket(a);
        Assert.That(Ticket(a), Is.EqualTo(first));
        var second = Ticket(b);
        Assert.That(second, Is.GreaterThan(first));
        Assert.That(Ticket(b), Is.EqualTo(second));
        var third = Ticket(a);
        Assert.That(third, Is.GreaterThan(second));
        var inherited = Ticket(null);
        Assert.That(inherited, Is.GreaterThan(third));
        Assert.That(Ticket(null), Is.EqualTo(inherited));
    }

    [TestCase(0, 0)]
    [TestCase(1, 1)]
    [TestCase(255, 1)]
    [TestCase(256, 1)]
    [TestCase(257, 2)]
    [TestCase(100000, 391)]
    [TestCase(65535 * 256, 65535)]
    public void DispatchCoversTheTail(int count, int groups) =>
        Assert.That(DispatchPlan.Linear(count).Groups, Is.EqualTo(new Int3(groups, 1, 1)));

    [Test]
    public void NegativeCapacityIsInvalid() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => DispatchPlan.Linear(-1));

    [Test]
    public void DuplicateFieldsShareOneReadAndOnlyModifiedFieldsAreWritten()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var context = new NodeSubContextFactory(NodeContext.CurrentRoot);
        var a = new StructuredBufferAttribute<Vector3>(context.NextSubContext(), "Velocity");
        var b = new StructuredBufferAttribute<Vector3>(context.NextSubContext(), "Velocity");
        var scale = new StructuredBufferAttribute<float>(context.NextSubContext(), "Scale");
        var scaled = new Operator<Vector3>(context.NextSubContext(), [b, scale], null, "*");
        var assign = new AssignValue<Vector3>(context.NextSubContext(), a, scaled);
        var buffer = Buffer(context, a, scale);
        var fields = new StructuredFields(assign);
        var host = new Host();
        fields.Declare(host);
        Assert.That(host.Fields.Count, Is.EqualTo(2));
        var input = a.InputAbstract;
        var code = fields.Bind(context.NextSubContext(), buffer, 257, graph =>
        {
            Assert.That(a.InputAbstract, Is.SameAs(b.InputAbstract));
            AbstractShaderNode.ResetBuildSourceCodeCache();
            return graph.BuildSourceCode();
        });
        Assert.That(a.InputAbstract, Is.SameAs(input));
        Assert.That(code.Split(".Velocity").Length - 1, Is.EqualTo(2));
        Assert.That(code, Does.Contain(".Velocity ="));
        Assert.That(code, Does.Not.Contain(".Scale ="));
        Assert.That(code, Does.Contain("streams.DispatchThreadId.x"));
        Assert.That(code.IndexOf("return;", StringComparison.Ordinal), Is.GreaterThanOrEqualTo(0)
            .And.LessThan(code.IndexOf(buffer.ID + "[", StringComparison.Ordinal)));
        Assert.That(code.Split(buffer.ID + "[").Length - 1, Is.EqualTo(2));
    }

    [Test]
    public void TupleMembersResolveInsideEachStageBinding()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        var angle = new StructuredBufferAttribute<float>(c.NextSubContext(), "PAngle");
        var tuple = new DynamicStruct<GpuStruct>(c.NextSubContext(),
            new Dictionary<string, AbstractShaderNode> { ["Item0"] = angle, ["Item1"] = new ConstantValue<float>(1) },
            new GpuStruct());
        var fields = new StructuredFields(new Group(c.NextSubContext(), [tuple]));
        var original = tuple.SourceCode;
        Assert.That(original, Does.Contain("streams.PAngle"));
        Assert.That(tuple.Stride, Is.EqualTo(2 * sizeof(float)));
        for (var i = 0; i < 2; i++)
        {
            var source = fields.Bind(c.NextSubContext(), Buffer(c, angle), 50, _ =>
            {
                Assert.That(tuple.SourceCode, Does.Contain(".Item0 = " + angle.ID + ";"));
                return tuple.SourceCode;
            });
            Assert.That(source, Does.Not.Contain("streams.PAngle"));
            Assert.That(tuple.SourceCode, Is.EqualTo(original));
        }
    }

    [Test]
    public void BoundaryGlobalIndexTracksTheWriteCellAndScaleTracksBufferResize()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        var age = new StructuredBufferAttribute<float>(c.NextSubContext(), "Age");
        var index = new TemporaryAttribute<Int3>(c.NextSubContext(), "Index");
        var scale = new TemporaryAttribute<Vector3>(c.NextSubContext(), "ResourceScale");
        var read = new DynamicIndex(c.NextSubContext(), null, true);
        var write = new DynamicIndex(c.NextSubContext(), null);
        var fields = new StructuredFields(new Group(c.NextSubContext(), [age, read, write, index, scale]));
        var buffer = Buffer(c, age);
        var domain = new DispatchDomain(Boundary: new GridBoundary(new Int3(17, 19, 5)));
        foreach (var count in new[] { 2000, 4000 })
        {
            fields.Bind(c.NextSubContext(), buffer, count, _ =>
            {
                Assert.That(read.Input, Is.Not.SameAs(write.Input));
                Assert.That(index.Input.Ins[0], Is.SameAs(write.Input));
                Assert.That(((ConstantValue<Vector3>)scale.Input.Ins[0]).Value, Is.EqualTo(new Vector3(count, 0, 0)));
                return true;
            }, domain);
            Assert.That(index.Input, Is.Null);
            Assert.That(scale.Input, Is.Null);
        }
    }

    [Test]
    public void BoundaryStoresOnlyReachableWritesAcrossReconnectedStages()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        var age = new StructuredBufferAttribute<float>(c.NextSubContext(), "Age");
        var size = new StructuredBufferAttribute<float>(c.NextSubContext(), "Size");
        var copy = new AssignValue<float>(c.NextSubContext(), size, age);
        var buffer = Buffer(c, age, size);
        var domain = new DispatchDomain(Boundary: new GridBoundary(new Int3(17, 19, 5)));
        string Compile(ShaderNode<GpuVoid> root) =>
            new StructuredFields(root).Bind(c.NextSubContext(), buffer, 8191, graph =>
            {
                AbstractShaderNode.ResetBuildSourceCodeCache();
                return graph.BuildSourceCode();
            }, domain);

        Assert.That(Compile(copy), Does.Contain(".Size =").And.Not.Contain(".Age ="));
        var writer = new AssignValue<float>(c.NextSubContext(), age, new ConstantValue<float>(300));
        Assert.That(Compile(copy), Does.Not.Contain(".Age ="));
        Assert.That(Compile(writer), Does.Contain(".Age =").And.Not.Contain(".Size ="));
        Assert.That(Compile(new Group(c.NextSubContext(), [copy, writer])),
            Does.Contain(".Age =").And.Contain(".Size ="));
        Assert.That(Compile(copy), Does.Contain(".Size =").And.Not.Contain(".Age ="));
    }

    [Test]
    public void EmptySelectionHasOneOwnerUntilDetachFailureOrDisposal()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        using var producer = new SelectIndices(c.NextSubContext());
        producer.Update(new ConstantValue<bool>(true), out var source, out var selection);
        var host = new Host();
        using var first = new StructuredKernel(c.NextSubContext());
        using var second = new StructuredKernel(c.NextSubContext());
        first.Update(source, host, out _, out _, out _, out _, out _);
        second.Update(source, host, out _, out _, out _, out _, out _);
        first.Bind();
        Assert.Throws<InvalidOperationException>(second.Bind);
        first.Dispatch(null);
        Assert.That(selection.Ready, Is.False);
        first.Update(default, host, out _, out _, out _, out _, out _);
        second.Bind();
        host.FailGet = true;
        Assert.Throws<InvalidOperationException>(second.Bind);
        host.FailGet = false;
        first.Update(source, host, out _, out _, out _, out _, out _);
        first.Bind();
        first.Dispose();
        Assert.Throws<ObjectDisposedException>(first.Bind);
        second.Bind();
        producer.Dispose();
        Assert.DoesNotThrow(() => second.Dispatch(null));
        Assert.Throws<ObjectDisposedException>(second.Bind);
    }

    [Test]
    public void AProducerCannotBypassOwnershipInsideAnArbitraryStage()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        using var producer = new SelectIndices(c.NextSubContext());
        producer.Update(new ConstantValue<bool>(true), out var source, out _);
        var field = new StructuredBufferAttribute<float>(c.NextSubContext(), "Age");
        var nested = new Group(c.NextSubContext(), [field, source.Graph]);
        Assert.Throws<NotSupportedException>(() => new StructuredFields(nested));
    }

    [Test]
    public void CompilerFailureRestoresSourceGraph()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var context = new NodeSubContextFactory(NodeContext.CurrentRoot);
        var field = new StructuredBufferAttribute<float>(context.NextSubContext(), "Age");
        var assign = new AssignValue<float>(context.NextSubContext(), field, new ConstantValue<float>(1));
        var original = field.InputAbstract;
        var fields = new StructuredFields(assign);
        var buffer = Buffer(context, field);
        Assert.Throws<ApplicationException>(() => fields.Bind<string>(context.NextSubContext(), buffer, 5,
            _ => throw new ApplicationException()));
        Assert.That(field.InputAbstract, Is.SameAs(original));
    }

    [Test]
    public void MismatchedResourceLayoutFailsBeforeCompilation()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var context = new NodeSubContextFactory(NodeContext.CurrentRoot);
        var velocity = new StructuredBufferAttribute<Vector3>(context.NextSubContext(), "Velocity");
        var wrong = new StructuredBufferAttribute<float>(context.NextSubContext(), "Velocity");
        var fields = new StructuredFields(new Group(context.NextSubContext(), [velocity]));
        var buffer = Buffer(context, wrong);
        var error = Assert.Throws<InvalidOperationException>(() =>
            fields.Bind(context.NextSubContext(), buffer, 1, _ => true));
        Assert.That(error.Message, Does.Contain("Velocity"));
    }

    [Test]
    public void ConflictingFieldTypesFailBeforeRegistration()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var context = new NodeSubContextFactory(NodeContext.CurrentRoot);
        var a = new StructuredBufferAttribute<float>(context.NextSubContext(), "Velocity");
        var b = new StructuredBufferAttribute<Vector3>(context.NextSubContext(), "Velocity");
        var graph = new Group(context.NextSubContext(), [a, b]);
        Assert.Throws<InvalidOperationException>(() => new StructuredFields(graph));
    }

    [Test]
    public void UniformChangesReuseTheTicketAndEmptyBuffersSkipDispatch()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var context = new NodeSubContextFactory(NodeContext.CurrentRoot);
        using var kernel = new StructuredKernel(context.NextSubContext());
        var host = new Host();
        var producer = new VelocityDamping(context.NextSubContext());
        producer.Update(1, 1, true, out var first);
        kernel.Update(first, host, out var ticket, out var enabled, out _, out _, out _);
        Assert.That(enabled, Is.True);
        kernel.Declare();
        Assert.That(host.Fields[0].Name, Is.EqualTo("Velocity"));
        kernel.Bind();
        kernel.Dispatch(null);
        producer.Update(2, 1, false, out var next);
        kernel.Update(next, host, out var current, out enabled, out _, out _, out _);
        Assert.That(current, Is.EqualTo(ticket));
        Assert.That(enabled, Is.False);
        kernel.Update(default, host, out current, out enabled, out _, out _, out _);
        Assert.That(current, Is.GreaterThan(ticket));
        Assert.That(enabled, Is.False);
    }
}
