using Fuse.ShaderFX;
using NUnit.Framework;

namespace PatchTests;

[TestFixture]
public class ComputeGraphReadinessTests
{
    private sealed class TestShader(bool compute) : AbstractToShaderFX<float>([], new(), compute, "")
    {
        public bool IsReady(string source) => IncompleteReason(source) == null;
    }

    [TestCase("struct GpuStruct{};", true, true)]
    [TestCase("struct GpuStruct {\r\n    };", true, true)]
    [TestCase("struct GpuStruct { int Parent; };", true, false)]
    [TestCase("struct GpuStructExtra {};", true, false)]
    [TestCase("struct GpuStruct{};", false, false)]
    public void DefersOnlyUnresolvedComputeLayouts(string declaration, bool compute, bool deferred)
    {
        var shader = new TestShader(compute);
        Assert.That(shader.IsReady(declaration), Is.EqualTo(!deferred));
    }

    [Test]
    public void RebuildWithBoundSkeletonCanRun()
    {
        var shader = new TestShader(true);
        Assert.That(shader.IsReady("struct GpuStruct {}; GpuStruct joint; int parent = 0;"), Is.False);
        Assert.That(shader.IsReady("struct Joint { int Parent; }; Joint joint; int parent = joint.Parent;"), Is.True);
    }
}
