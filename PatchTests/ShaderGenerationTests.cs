using System.Collections.Generic;
using Fuse;
using Fuse.compute;
using Fuse.ShaderFX;
using NUnit.Framework;
using VL.App.ConsoleHost;
using VL.Core;
using VL.Lib.Basics.Resources;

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
}
