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
}
