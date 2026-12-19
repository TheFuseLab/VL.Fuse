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

namespace PatchTests;

[TestFixture]
[Apartment(ApartmentState.STA)]
public class StageAnalysisTests
{
    [Test]
    public void GlobalIterationIsScopedToItsStageAndRestoredAfterBinding()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        var index = new TemporaryAttribute<int>(c.NextSubContext(), "IterationIndex");
        var alias = new TemporaryAttribute<int>(c.NextSubContext(), "IterationIndex");
        var prior = new ConstantValue<int>(19);
        index.InputAbstract = prior;
        var id = new StructuredBufferAttribute<int>(c.NextSubContext(), "Id");
        var field = new TextureAttribute<int>(c.NextSubContext(), "Heat", true);
        var first = new StageAnalysis<IStructuredField>(new Group(c.NextSubContext(), [id, index, alias]));
        var second = new StageAnalysis<ITextureAttribute>(new AssignValue<int>(c.NextSubContext(), field, index));
        Assert.That(first.Fields.Single().Attribute, Is.SameAs(id));
        Assert.That(second.Fields.Single().Attribute, Is.SameAs(field));
        ValueInput<int> one, two;
        using (var scope = new StageBindingScope())
        {
            first.BindGlobals(scope, c, Int3.One, null);
            Assert.That(index.Input, Is.SameAs(alias.Input));
            one = (ValueInput<int>)index.Input.Ins.Single();
        }
        Assert.That(index.Input, Is.SameAs(prior));
        Assert.That(alias.Input, Is.Null);
        using (var scope = new StageBindingScope())
        {
            second.BindGlobals(scope, c, Int3.One, null);
            two = (ValueInput<int>)index.Input.Ins.Single();
        }
        first.SetDispatchGlobals(3, 0);
        second.SetDispatchGlobals(6, 0);
        Assert.That((one.Value, two.Value), Is.EqualTo((3, 6)));
        first.SetDispatchGlobals(0, 0);
        Assert.That((one.Value, two.Value), Is.EqualTo((0, 6)));
        Assert.That(index.Input, Is.SameAs(prior));
    }

    [Test]
    public void IterationRecognitionRequiresTheGlobalTypeAndName()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        var field = new StructuredBufferAttribute<int>(c.NextSubContext(), "IterationIndex");
        var graph = new Group(c.NextSubContext(), [field]);
        Assert.That(new StageAnalysis<IStructuredField>(graph).Fields.Single().Attribute, Is.SameAs(field));
        foreach (var invalid in new AbstractShaderNode[] { new TemporaryAttribute<float>(c.NextSubContext(), "IterationIndex"),
                     new TemporaryAttribute<int>(c.NextSubContext(), "Other") })
        {
            var wrong = new Group(c.NextSubContext(), [field, invalid]);
            Assert.Throws<NotSupportedException>(() => new StageAnalysis<IStructuredField>(wrong));
        }
    }

    [Test]
    public void OnlyTheForwardedVariableIsWrittenThroughAliases()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        var age = new StructuredBufferAttribute<float>(c.NextSubContext(), "Age");
        var size = new StructuredBufferAttribute<float>(c.NextSubContext(), "Size");
        var otherSize = new StructuredBufferAttribute<float>(c.NextSubContext(), "Size");
        var output = new Output<float>(c.NextSubContext(), age, size);
        var alias = new Comment<float>(c.NextSubContext(), "destination", output);
        var set = new SetAbstract(c.NextSubContext(), alias, age);
        var root = new Group(c.NextSubContext(), [otherSize, set, age, set]);
        var analysis = new StageAnalysis<IStructuredField>(root);

        Assert.That(analysis.Fields.Select(f => f.Attribute.Name), Is.EqualTo(new[] { "Size", "Age" }));
        Assert.That(analysis.Fields[0].Instances, Is.EqualTo(new[] { otherSize, size }));
        Assert.That(analysis.Fields[0].Writes, Is.True);
        Assert.That(analysis.Fields[1].Writes, Is.False);
        Assert.That(age.InputAbstract, Is.Not.Null);
    }

    [Test]
    public void CompoundWriteIsLocalToItsStageEvenWhenTheTargetCounterIsZero()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        var field = new StructuredBufferAttribute<float>(c.NextSubContext(), "Age");
        var add = new AssignOperator<float>(c.NextSubContext(), field, new ConstantValue<float>(1), null, "+");
        var update = new Group(c.NextSubContext(), [add]);
        var read = new Group(c.NextSubContext(), [field]);

        Assert.That(new StageAnalysis<IStructuredField>(update).Fields.Single().Writes, Is.True);
        Assert.That(new StageAnalysis<IStructuredField>(read).Fields.Single().Writes, Is.False);
        Assert.That(field.WriteCounter, Is.Zero);
    }

    [Test]
    public void OverrideCannotMarkTheResourceMemberOfTheSameNameAsWritten()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        var age = new StructuredBufferAttribute<float>(c.NextSubContext(), "Age");
        var local = new ShaderNode<GpuStruct>(c.NextSubContext(), "local");
        var other = new StructuredBufferAttribute<float>(c.NextSubContext(), "Age", theOverrideInstance: local);
        var root = new AssignValue<float>(c.NextSubContext(), other, age);
        var field = new StageAnalysis<IStructuredField>(root).Fields.Single();
        Assert.That(field.Instances, Is.EqualTo(new[] { age }));
        Assert.That(field.Writes, Is.False);
    }

    [TestCase("PreRendererCall")]
    [TestCase("PostRendererCall")]
    public void InvalidCallbacksIdentifyTheStageBeforeBinding(string key)
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        var age = new StructuredBufferAttribute<float>(c.NextSubContext(), "Age");
        age.AddProperty(key, new object());
        var graph = new Group(c.NextSubContext(), [age]);
        var error = Assert.Throws<NotSupportedException>(() => new StructuredFields(graph, "Reset"));
        Assert.That(error.Message, Does.Contain("Reset").And.Contain("Age").And.Contain(key));
    }

    private sealed class Recorder(Action action) : Stride.Rendering.IGraphicsRendererBase
    {
        public void Draw(Stride.Rendering.RenderDrawContext context) => action();
    }

    [Test]
    public void SharedRenderersRunOncePerPhaseInGraphOrderOnEachRepeat()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        var log = "";
        var a = new Recorder(() => log += "A");
        var b = new Recorder(() => log += "B");
        var first = new Group(c.NextSubContext(), []);
        var second = new Group(c.NextSubContext(), []);
        first.AddProperty("PreRendererCall", a);
        second.AddProperty("PreRendererCall", b);
        second.AddProperty("PostRendererCall", a);
        var graph = new Group(c.NextSubContext(), [first, second, first]);
        graph.AddProperty("PreRendererCall", a);
        graph.AddProperty("PostRendererCall", b);
        var callbacks = new StructuredFields(graph).Renderers;
        var heat = new TextureAttribute<float>(c.NextSubContext(), "Heat", true);
        var texture = new Group(c.NextSubContext(), [heat, graph]);
        var textureCallbacks = new TextureFields(new ComputeStageSource(texture, "Texture", true)).Renderers;
        foreach (var renderers in new[] { callbacks, callbacks, textureCallbacks })
        {
            renderers.Before(null);
            log += "-";
            renderers.After(null);
        }
        Assert.That(log, Is.EqualTo("AB-BAAB-BAAB-BA"));
    }

    [TestCase(10000, 0, 0)]
    [TestCase(64, 32, 1)]
    public void StageDefaultsShareShaderLocalsAndRestoreTheAuthoredGraph(int x, int y, int z)
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        var index = new TemporaryAttribute<Int3>(c.NextSubContext(), "Index");
        var scale = new TemporaryAttribute<Vector3>(c.NextSubContext(), "ResourceScale");
        var alias = new TemporaryAttribute<Vector3>(c.NextSubContext(), "ResourceScale");
        var time = new TemporaryAttribute<float>(c.NextSubContext(), "DeltaTime");
        var prior = new ConstantValue<float>(7);
        time.InputAbstract = prior;
        var graph = new Group(c.NextSubContext(), [index, time, scale, alias]);
        var write = new ConstantValue<Int3>(new Int3(4, 5, 6));
        using (var scope = new StageBindingScope())
        {
            if (y == 0) Bind<IStructuredField>();
            else Bind<ITextureAttribute>();
            void Bind<T>() where T : class, IAttribute
            {
                var analysis = new StageAnalysis<T>(graph);
                Assert.That(analysis.Fields, Is.Empty);
                Assert.That(analysis.UsesGlobalIndex, Is.True);
                analysis.BindGlobals(scope, c, new Int3(x, y, z), write);
                var input = (ValueInput<float>)time.Input.Ins.Single();
                analysis.SetDispatchGlobals(0, 1f / 60);
                Assert.That(input.Value, Is.EqualTo(1f / 60));
                analysis.SetDispatchGlobals(3, 1f / 60);
                Assert.That(input.Value, Is.EqualTo(1f / 60));
                analysis.SetDispatchGlobals(0, 1f / 30);
                Assert.That(input.Value, Is.EqualTo(1f / 30));
            }
            Assert.That(index.Input.Ins.Single(), Is.SameAs(write));
            Assert.That(scale.Input, Is.SameAs(alias.Input));
            Assert.That(((ConstantValue<Vector3>)scale.Input.Ins.Single()).Value, Is.EqualTo(new Vector3(x, y, z)));
            Assert.That(time.Input, Is.TypeOf<DeclareValue<float>>());
        }
        Assert.That(index.Input, Is.Null);
        Assert.That(scale.Input, Is.Null);
        Assert.That(alias.Input, Is.Null);
        Assert.That(time.Input, Is.SameAs(prior));
    }

    [Test]
    public void FailedCompilationRestoresTextureAndBothIndexBindings()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        var texture = new TextureAttribute<float>(c.NextSubContext(), "Heat", true);
        var original = new TextureInput(c.NextSubContext(), new TextureTypeTracker(false));
        texture.TextureInput = original;
        var read = new DynamicIndex(c.NextSubContext(), null, true);
        var write = new DynamicIndex(c.NextSubContext(), null);
        var from = read.Input;
        var to = write.Input;
        var graph = new Group(c.NextSubContext(), [texture, read, write, read]);
        var analysis = new StageAnalysis<ITextureAttribute>(graph);
        Assert.That(analysis.Indices.Count, Is.EqualTo(2));
        Assert.Throws<ApplicationException>(() =>
        {
            using var scope = new StageBindingScope();
            scope.BindIndices(analysis.Indices, new ConstantValue<Int3>(new Int3(1)), new ConstantValue<Int3>(new Int3(2)));
            scope.BindField(texture, new ConstantValue<float>(1), new TextureInput(c.NextSubContext(), new TextureTypeTracker(false)));
            Assert.That(texture.TextureInput, Is.Not.SameAs(original));
            Assert.That(read.Input, Is.Not.SameAs(write.Input));
            throw new ApplicationException();
        });
        Assert.That(texture.TextureInput, Is.SameAs(original));
        Assert.That(texture.InputAbstract, Is.Null);
        Assert.That(read.Input, Is.SameAs(from));
        Assert.That(write.Input, Is.SameAs(to));
        Assert.That(read.Ins.Single(), Is.SameAs(from));
        Assert.That(write.Ins.Single(), Is.SameAs(to));
    }
}
