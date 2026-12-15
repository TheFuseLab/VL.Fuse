using System.Collections.Generic;
using Fuse;
using Fuse.compute;
using Fuse.ShaderFX;
using NUnit.Framework;
using VL.App.ConsoleHost;
using VL.Core;
using VL.Lib.Basics.Resources;
using Buffer = Stride.Graphics.Buffer;
using BufferFlags = Stride.Graphics.BufferFlags;

namespace PatchTests;

[TestFixture]
public class ShaderGenerationTests
{
    private ConsoleAppHost host;
    private System.IDisposable scope;

    [SetUp]
    public void SetUp()
    {
        host = new ConsoleAppHost(_ => new object(), state => state);
        scope = host.MakeCurrent();
        // Exercise source generation without registering shaders in a running Stride game.
        host.Services.RegisterService(ResourceProvider.Return<Stride.Engine.Game>(null));
    }

    [TearDown]
    public void TearDown()
    {
        scope?.Dispose();
        host?.Dispose();
    }

    private sealed class ComputeBody : SimpleKeyword
    {
        public ComputeBody(string field) : base(NodeContext.CurrentRoot, "float result = readValue();")
        {
            AddProperty(Declarations, new FieldDeclaration($"stage float {field};"));
            Functions = new Dictionary<string, string>
            {
                ["readValue"] = $"float readValue() {{ return {field}; }}"
            };
        }

        public override IDictionary<string, string> Functions { get; protected set; }
    }

    [Test]
    public void RecompilingEditedGraphMatchesFreshShader()
    {
        var group = new Group(NodeContext.CurrentRoot, [new ComputeBody("firstInput")]);
        var shader = new ToComputeFx<GpuVoid>(group);
        shader.GenerateShaderSource(null, default);
        var original = shader.ShaderCode;
        Assert.That(original, Does.Contain("return firstInput;"));

        group.SetInputs([new ComputeBody("secondInput")]);
        shader.GenerateShaderSource(null, default);
        var fresh = new ToComputeFx<GpuVoid>(group);
        fresh.GenerateShaderSource(null, default);
        Assert.That(shader.ShaderCode, Is.EqualTo(fresh.ShaderCode));
        Assert.That(shader.ShaderCode, Does.Contain("return secondInput;").And.Not.Contain("firstInput"));

        group.SetInputs([new ComputeBody("firstInput")]);
        shader.GenerateShaderSource(null, default);
        Assert.That(shader.ShaderCode, Is.EqualTo(original));
    }

    private sealed class NamedInput(NodeContext context, string name) : ValueInput<float>(context, name)
    {
        public string Binding => ParameterKey.Name;
    }

    [Test]
    public void SemanticInputsKeepDistinctBindingsAcrossRebuilds()
    {
        var context = NodeContext.CurrentRoot;
        var a = new NamedInput(context, "box Size");
        var b = new NamedInput(context, "boxSize");
        var group = new Group(context, [a, b]);
        var shader = new ToComputeFx<GpuVoid>(group);
        shader.GenerateShaderSource(null, default);
        var original = shader.ShaderCode;
        var first = a.ID;
        var second = b.ID;
        Assert.That(second, Is.Not.EqualTo(first));
        Assert.That(a.Binding, Is.EqualTo(first));
        Assert.That(b.Binding, Is.EqualTo(second));
        Assert.That(original, Does.Contain($"stage float {first};").And.Contain($"stage float {second};"));

        // Compile in another order, then return to the original graph.
        group.SetInputs([b, a]);
        shader.GenerateShaderSource(null, default);
        Assert.That(b.ID, Is.EqualTo(first));
        Assert.That(a.ID, Is.EqualTo(second));
        Assert.That(a.Binding, Is.EqualTo(second));
        Assert.That(b.Binding, Is.EqualTo(first));
        group.SetInputs([a, b]);
        shader.GenerateShaderSource(null, default);
        Assert.That(shader.ShaderCode, Is.EqualTo(original));
        Assert.That(b.SemanticName, Is.EqualTo("boxSize"));
    }

    [Test]
    public void ExplicitSuffixCannotClashWithGeneratedInstanceName()
    {
        var context = NodeContext.CurrentRoot;
        var a = new ValueInput<float>(context, "input_2");
        var b = new ValueInput<float>(context);
        var group = new Group(new NodeSubContextFactory(context).NextSubContext(), [a, b]);
        group.CheckHashCodes();
        Assert.That(b.ID, Is.Not.EqualTo(a.ID));
        var name = b.ID;
        group.CheckHashCodes();
        Assert.That(b.ID, Is.EqualTo(name));
    }

    private sealed class LiteralShader(string value) : AbstractToShaderFX<float>([], new(), false,
        "shader ${shaderID} : ComputeFloat { override float Compute() { return " + value + "; } };");

    [Test]
    public void DifferentShaderBodiesDoNotShareTheLegacyHashName()
    {
        // Both literals produce the same legacy hash, but return 12 and 267.
        var first = new LiteralShader("0x00C");
        var second = new LiteralShader("0x10b");
        first.GenerateShaderSource(null, default);
        second.GenerateShaderSource(null, default);

        Assert.That(second.ShaderName, Is.Not.EqualTo(first.ShaderName));
        Assert.That(first.ShaderCode, Does.Contain("shader " + first.ShaderName + " :"));
        Assert.That(second.ShaderCode, Does.Contain("shader " + second.ShaderName + " :"));
        var rebuilt = new LiteralShader("0x00C");
        rebuilt.GenerateShaderSource(null, default);
        Assert.That(rebuilt.ShaderName, Is.EqualTo(first.ShaderName));
    }

    [Test]
    public void ReadOnlyRawInputDoesNotRequestAnUnorderedAccessView()
    {
        using var device = Stride.Graphics.GraphicsDevice.New();
        using var raw = Buffer.Raw.New(device, 32, BufferFlags.ShaderResource | BufferFlags.UnorderedAccess);
        var tracker = new BufferTypeTracker<int>(null, BufferType.Normal);
        tracker.CheckDeclaration(raw);
        Assert.That(tracker.GpuType, Is.EqualTo("ByteAddressBuffer"));
        Assert.That(tracker.ComputeGpuType, Is.EqualTo("ByteAddressBuffer"));
        tracker.BufferType = BufferType.RW;
        tracker.CheckDeclaration(raw);
        Assert.That(tracker.GpuType, Is.EqualTo("RWByteAddressBuffer"));
        Assert.That(tracker.ComputeGpuType, Is.EqualTo("RWByteAddressBuffer"));
    }

    [Test]
    public void RawDrawInputReadsWithoutLosingComputeWriteAccess()
    {
        using var device = Stride.Graphics.GraphicsDevice.New();
        using var raw = Buffer.Raw.New(device, 32, BufferFlags.ShaderResource | BufferFlags.UnorderedAccess);
        var tracker = new BufferTypeTracker<int>(null);
        using var writeOnly = Buffer.Raw.New(device, 32, BufferFlags.UnorderedAccess);
        tracker.CheckDeclaration(writeOnly);
        Assert.That(tracker.GpuType, Is.EqualTo("RWByteAddressBuffer"));
        Assert.That(tracker.CheckDeclaration(raw), Is.True);
        Assert.That(tracker.GpuType, Is.EqualTo("ByteAddressBuffer"));
        Assert.That(tracker.ComputeGpuType, Is.EqualTo("RWByteAddressBuffer"));

        var context = NodeContext.CurrentRoot;
        var buffer = new BufferInput<int>(context, tracker, null) { Value = raw };
        var index = new ConstantValue<int>(1);
        Assert.That(new BufferGet<int>(context, buffer, index, null).SourceCode, Does.Contain(".Load("));
        Assert.That(new BufferSet<int>(context, buffer, index, index).SourceCode, Does.Contain(".Store("));
        Assert.That(tracker.ComputeGpuType, Is.EqualTo("RWByteAddressBuffer"));
    }

    private sealed class TestBuffer(NodeContext context, BufferTypeTracker<int> tracker)
        : BufferInput<int>(context, tracker, null)
    {
        public override void OnPassContext(Stride.Rendering.Materials.ShaderGeneratorContext context)
        {
            // This test binds directly to a parameter collection without a game.
            if (context != null) base.OnPassContext(context);
        }

        public Buffer Bound(Stride.Rendering.ParameterCollection parameters) => parameters.Get(ParameterKey);
    }

    [Test]
    public void SharedBufferBindingsSeparateAgainAfterResize()
    {
        using var device = Stride.Graphics.GraphicsDevice.New();
        using var shared = Buffer.Structured.New<int>(device, new[] { 1, 2, 3 });
        using var resized = Buffer.Structured.New<int>(device, new[] { 4, 5, 6, 7 });
        var contexts = new NodeSubContextFactory(NodeContext.CurrentRoot);
        TestBuffer Input()
        {
            var tracker = new BufferTypeTracker<int>(null, BufferType.Normal);
            tracker.CheckDeclaration(shared);
            return new TestBuffer(contexts.NextSubContext(), tracker) { Value = shared };
        }

        var a = Input();
        var b = Input();
        var index = new ConstantValue<int>(0);
        var readA = new BufferGet<int>(contexts.NextSubContext(), a, index, null);
        var readB = new BufferGet<int>(contexts.NextSubContext(), b, index, null);
        // The delegate stores its source before buffer sharing is known.
        var function = new Fuse.function.Delegate0In1Out<int>(contexts.NextSubContext(), readB);
        var call = new Fuse.function.Invoke0In1Out<int>(contexts.NextSubContext(), function);
        var shader = new ToComputeFx<GpuVoid>(new Group(contexts.NextSubContext(), [readA, readB, call]));
        var idA = a.ID;
        var idB = b.ID;
        Assert.That(idB, Is.Not.EqualTo(idA));

        shader.GenerateShaderSource(null, default);
        var merged = shader.ShaderCode;
        Assert.That(merged, Does.Contain("StructuredBuffer<int> " + idA).And.Not.Contain(idB));

        Assert.That(b.ID, Is.EqualTo(idB));
        Assert.That(merged, Does.Contain($"{idA}[0]"));

        b.Value = resized;
        shader.GenerateShaderSource(null, default);
        Assert.That(shader.ShaderCode, Does.Contain("StructuredBuffer<int> " + idA)
            .And.Contain("StructuredBuffer<int> " + idB));
        var parameters = new Stride.Rendering.ParameterCollection();
        a.SetParameterValue(parameters);
        b.SetParameterValue(parameters);
        Assert.That(a.Bound(parameters), Is.SameAs(shared));
        Assert.That(b.Bound(parameters), Is.SameAs(resized));
        var commands = new Stride.Graphics.GraphicsContext(device).CommandList;
        Assert.That(a.Bound(parameters).GetData<int>(commands), Is.EqualTo(new[] { 1, 2, 3 }));
        Assert.That(b.Bound(parameters).GetData<int>(commands), Is.EqualTo(new[] { 4, 5, 6, 7 }));

        b.Value = shared;
        shader.GenerateShaderSource(null, default);
        Assert.That(shader.ShaderCode, Is.EqualTo(merged));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void PreviewDoesNotExecuteResourceWrites(bool custom)
    {
        var context = NodeContext.CurrentRoot;
        var index = new ConstantValue<int>(0);
        var value = new ConstantValue<int>(7);
        var buffer = new BufferInput<int>(context, new BufferTypeTracker<int>(value), value);
        var typed = new ShaderNode<Stride.Graphics.Buffer<int>>(context, "buffer");
        var texture = new TextureInput(context, new TextureTypeTracker(true));
        var read = new BufferGet<int>(context, buffer, index, null);
        AbstractShaderNode[] writes =
        [
            new BufferSet<int>(context, buffer, index, value),
            new TypedBufferSet<int>(context, typed, index, value),
            new InterlockedBuffer<int>(context, "InterlockedAdd", buffer, index, value),
            new ComputeTextureSet<int, int>(context, texture, index, value),
            new ComputeTextureAbstractSet(context, texture, index, value),
            new InterlockedTexture<int, int>(context, "InterlockedAdd", texture, index, value)
        ];

        foreach (var write in writes)
        {
            var graph = new Do2<int>(context, read, [write]);
            var call = new Fuse.function.Invoke0In1Out<int>(context,
                new Fuse.function.Delegate0In1Out<int>(context, graph));
            foreach (var node in new AbstractShaderNode[] { write, graph, call })
            {
                node.SelectPreview(custom, out var viewer, out var fallback);
                Assert.That(viewer || fallback, Is.False, $"{write.GetType().Name} via {node.GetType().Name}");
            }
            Assert.That(write.SourceCode, Is.Not.Empty);
        }

        // Reading the same resource in a separate branch remains safe.
        read.SelectPreview(custom, out var useViewer, out var useFallback);
        Assert.That(useViewer, Is.EqualTo(custom));
        Assert.That(useFallback, Is.EqualTo(!custom));
    }
}
