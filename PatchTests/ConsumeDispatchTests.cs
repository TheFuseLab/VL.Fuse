using System;
using System.Threading;
using Fuse;
using Fuse.compute;
using NUnit.Framework;
using Stride.Core.Mathematics;
using VL.App.ConsoleHost;
using VL.Core;

namespace PatchTests;

[TestFixture]
[Apartment(ApartmentState.STA)]
public class ConsumeDispatchTests
{
    [Test]
    public void MissingAppendBufferDoesNotDispatchTheWholeResource()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var producer = new VelocityDamping(NodeContext.CurrentRoot);
        producer.Update(1, 1, true, out var source);
        new DispatchConsume().Update(source, null, 50, out var output);
        Assert.That(output.Enabled, Is.False);
        Assert.That(output.Graph, Is.Null);
        Assert.Throws<ArgumentNullException>(() => source.OnConsume(null, 50));
    }

    [Test]
    public void AThreadConsumesOnceAndGuardsBothAddresses()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var context = new NodeSubContextFactory(NodeContext.CurrentRoot);
        using var binding = new ConsumeBinding(context);
        var read = new DynamicIndex(context.NextSubContext(), null, true);
        var write = new DynamicIndex(context.NextSubContext(), null);
        var age = new StructuredBufferAttribute<float>(context.NextSubContext(), "Age");
        var type = new DynamicStruct<GpuStruct>(context.NextSubContext(), [age], "Particle", new GpuStruct());
        var buffer = new BufferInput<GpuStruct>(context.NextSubContext(), new BufferTypeTracker<GpuStruct>(type), type);
        var set = new AssignValue<float>(context.NextSubContext(), age, new ConstantValue<float>(1));
        var fields = new StructuredFields(new Group(context.NextSubContext(), [read, write, set]));
        var code = fields.Bind(context.NextSubContext(), buffer, 513, pass =>
        {
            Assert.That(read.Input, Is.SameAs(write.Input));
            AbstractShaderNode.ResetBuildSourceCodeCache();
            return pass.BuildSourceCode();
        }, consume: binding);

        int At(string token)
        {
            var position = code.IndexOf(token, StringComparison.Ordinal);
            Assert.That(position, Is.GreaterThanOrEqualTo(0), token);
            return position;
        }

        Assert.That(code.Split(".Consume()").Length - 1, Is.EqualTo(1));
        var pop = At(binding.Indices.ID + ".Consume()");
        Assert.That(At(binding.Limit.ID), Is.LessThan(pop));
        Assert.That(At(binding.Available.ID + "[0]"), Is.LessThan(pop));
        Assert.That(At("return;"), Is.LessThan(pop));
        Assert.That(At("< 0 ||"), Is.GreaterThan(pop).And.LessThan(At(buffer.ID + "[")));
        Assert.That(code, Does.Contain("int3(elementIndex"));
        Assert.That(code.Split(buffer.ID + "[").Length - 1, Is.EqualTo(2));
    }
}
