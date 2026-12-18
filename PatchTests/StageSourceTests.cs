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
public class StageSourceTests
{
    [Test]
    [Apartment(ApartmentState.STA)]
    public void LiveControlsPreserveTheVelocityWriteGraph()
    {
        using var host = new ConsoleAppHost(context => null, state => state);
        using var frame = host.MakeCurrent();
        var producer = new VelocityDamping(NodeContext.CurrentRoot);
        var split = new SplitStageSource();
        producer.Update(2, 0.5f, true, out var first);
        split.Update(first, out var graph, out var name, out var enabled);

        Assert.That(enabled, Is.True);
        Assert.That(name, Is.EqualTo("VelocityDamping"));
        var velocity = (StructuredBufferAttribute<Vector3>)graph.Ins[0];
        Assert.That(velocity.Name, Is.EqualTo("Velocity"));
        Assert.That(velocity.WriteCounter, Is.EqualTo(1));
        Assert.That(velocity.GetProperties<IStructureBufferAttribute>(), Does.Contain(velocity));
        var uniform = (ValueInput<float>)graph.Ins[1].Ins[1];
        Assert.That(uniform.Value, Is.EqualTo(MathF.Exp(-1)));
        var shader = graph.BuildSourceCode();
        Assert.That(shader, Does.Contain("streams.Velocity * "));
        Assert.That(shader, Does.Contain("streams.Velocity = "));

        producer.Update(4, 0.5f, false, out var next);
        split.Update(next, out var sameGraph, out _, out enabled);
        Assert.That(enabled, Is.False);
        Assert.That(sameGraph, Is.SameAs(graph));
        Assert.That(uniform.Value, Is.EqualTo(MathF.Exp(-2)));
        Assert.That(sameGraph.BuildSourceCode(), Is.EqualTo(shader));
    }

    [Test]
    [Apartment(ApartmentState.STA)]
    public void ClassicStageReceivesLiveControlsAndOneRecompilePerRequest()
    {
        using var host = new ConsoleAppHost(context => null, state => state);
        using var frame = host.MakeCurrent();
        var producer = new VelocityDamping(NodeContext.CurrentRoot);
        producer.Update(2, 0.5f, true, out var damping);
        var create = new CreateStageSource();
        var split = new SplitStageSource();
        create.Update(null, damping.Graph, out var stage, out _, out _, name: "Damp",
            profilingName: "Velocity", writeAttributes: false, iterationCount: 3);
        split.Update(stage, out var graph, out var bang, out var name, out var profile,
            out var writes, out var iterations, out var enabled);
        Assert.That(graph, Is.SameAs(damping.Graph));
        Assert.That((bang, name, profile, writes, iterations, enabled),
            Is.EqualTo((false, "Damp", "Velocity", false, 3, true)));

        create.Update(null, graph, out stage, out _, out _, forceRecompile: true, iterationCount: 0, enabled: false);
        split.Update(stage, out _, out bang, out _, out profile, out writes, out iterations, out enabled);
        Assert.That((bang, profile, writes, iterations, enabled), Is.EqualTo((true, "", true, 0, false)));
        split.Update(stage, out _, out bang, out _, out _, out _, out _, out _);
        Assert.That(bang, Is.False);
        new SplitStageSource().Update(stage, out _, out bang, out _, out _, out _, out _, out _);
        Assert.That(bang, Is.True);

        using var storage = new StructuredBufferStorage(NodeContext.CurrentRoot);
        create.Update(storage, graph, out stage, out _, out _);
        Assert.Throws<InvalidOperationException>(() => split.Update(stage, out _, out _, out _));
    }

    [Test]
    public void ProfilingSuffixStaysSeparateAcrossTheVLBridge()
    {
        var create = new CreateStageSource();
        ComputeStageSource Source(string profile, string suffix, int count)
        {
            create.Update(null, null, null, null, null, out var source, out _, out _,
                name: "Damp", profilingName: profile, profilingAppend: suffix, iterationCount: count);
            return source;
        }

        var stage = Source("Simulation", "/Pressure", 4);
        Assert.That(stage.EffectName, Is.EqualTo("Simulation/Pressure"));
        Assert.That(Source("Simulation", "/Pressure", 0).NeedsRebuild(stage), Is.False);
        Assert.That(Source("Simulation", "/Diffuse", 4).NeedsRebuild(stage), Is.True);
        Assert.That(Source("Simulation", " #2", 4).EffectName, Is.EqualTo("Simulation #2"));
        Assert.That(Source("", "/Pressure", 4).EffectName, Is.EqualTo("Damp/Pressure"));
        Assert.That(Source("", null, 2).EffectName, Is.EqualTo("Damp"));
        new SplitStageSource().Update(stage, out _, out _, out var name, out var profile, out var suffix,
            out _, out var count, out _);
        Assert.That((name, profile, suffix, count), Is.EqualTo(("Damp", "Simulation", "/Pressure", 4)));
    }

    [Test]
    public void MissingGraphDisablesTheStage()
    {
        var split = new SplitStageSource();
        split.Update(new ComputeStageSource(null, null, true), out var graph, out var name, out var enabled);
        Assert.That(graph, Is.Null);
        Assert.That(name, Is.Empty);
        Assert.That(enabled, Is.False);
    }

    [Test]
    public void TwoHalfStepsGiveTheSameRetentionAsOneFullStep()
    {
        var half = VelocityDamping.Retention(1.5f, 0.5f);
        Assert.That(half * half, Is.EqualTo(VelocityDamping.Retention(1.5f, 1)).Within(1e-6f));
    }

    [TestCase(0f)]
    [TestCase(-1f)]
    [TestCase(float.NaN)]
    [TestCase(float.PositiveInfinity)]
    public void InvalidOrZeroInputLeavesVelocityUnchanged(float input)
    {
        Assert.That(VelocityDamping.Retention(input, 1), Is.EqualTo(1));
        Assert.That(VelocityDamping.Retention(1, input), Is.EqualTo(1));
    }
}
