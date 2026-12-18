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
public class VelocitySourceTests
{
    [TestCase(128, 30)]
    [TestCase(128, 60)]
    [TestCase(256, 60)]
    [TestCase(256, 120)]
    public void UniformFlowTravelsTheSameWorldDistance(int width, int steps)
    {
        var grid = new GridSpace3D(new Int3(width, width, width / 2), Matrix.Scaling(12, 12, 6));
        var world = new Vector3(3, -1.5f, .75f);
        Assert.That(VelocitySourceInputs.TryConvert(grid, world, out var velocity), Is.True);
        var uvw = new Vector3(.5f);
        var start = grid.UVWToPosition(uvw);
        for (var i = 0; i < steps; i++)
            uvw += velocity * (6f / steps) / new Vector3(width, width, width / 2);
        Assert.That(Vector3.Distance(grid.UVWToPosition(uvw), start + world), Is.LessThan(.0001f));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void VelocityFollowsTheFullGridBasisButIgnoresTranslation(bool flip)
    {
        var transform = Matrix.Scaling(-2, 4, 7) * Matrix.RotationZ(.6f) * Matrix.Translation(12, 9, -17);
        transform.M31 = .5f;
        var grid = new GridSpace3D(new Int3(16, 20, 32), transform, flip);
        var world = new Vector3(.3f, .4f, -.7f);
        Assert.That(VelocitySourceInputs.TryConvert(grid, world, out var velocity), Is.True);
        var start = new Vector3(.5f);
        var end = start + velocity * 6f / new Vector3(16, 20, 32);
        Assert.That(Vector3.Distance(grid.UVWToPosition(end) - grid.UVWToPosition(start), world),
            Is.LessThan(.00001f));
    }

    [Test]
    public void ParticleSamplingConvertsStoredVelocityOnceAndUpdatesWithTheGrid()
    {
        var convert = new FluidVelocityBasis();
        foreach (var width in new[] { 128, 256, 128 })
        {
            var grid = new GridSpace3D(new Int3(width, width, width / 2), Matrix.Scaling(12, 12, 6));
            convert.Update(grid, out var matrix);
            var sample = new Vector3(width / 24f, -width / 48f, width / 96f);
            var velocity = Vector3.TransformNormal(sample, matrix);
            Assert.That(velocity, Is.EqualTo(new Vector3(3, -1.5f, .75f)));
        }
        convert.Update(null, out var empty);
        Assert.That(Vector3.TransformNormal(Vector3.One, empty), Is.EqualTo(Vector3.Zero));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void SourceAndParticleSampleRoundTripOnAnAffineGrid(bool flip)
    {
        var transform = Matrix.Scaling(-3, 5, 8) * Matrix.RotationY(.4f) * Matrix.Translation(50, -9, 6);
        transform.M32 = .45f;
        var grid = new GridSpace3D(new Int3(67, 83, 21), transform, flip);
        var world = new Vector3(-2, .5f, 4);
        Assert.That(VelocitySourceInputs.TryConvert(grid, world, out var stored), Is.True);
        new FluidVelocityBasis().Update(grid, out var matrix);
        Assert.That(matrix.TranslationVector, Is.EqualTo(Vector3.Zero));
        Assert.That(Vector3.Distance(Vector3.TransformNormal(stored, matrix), world), Is.LessThan(1e-5f));
    }

    [Test]
    public void JetUsesLiveUniformsAndUnscaledSeconds()
    {
        using var host = new ConsoleAppHost(context => null, state => state);
        using var frame = host.MakeCurrent();
        var jet = new VelocitySourceInputs(NodeContext.CurrentRoot);
        var mask = new ConstantValue<float>(.5f);
        var grid = new GridSpace3D(new Int3(128, 128, 64), Matrix.Scaling(12, 12, 6));
        var velocity = new Vector3(-5.810625f, 0, 0);
        jet.Update(grid, velocity, mask, false, 8, 0, true, out var target, out var direct);
        var vector = (ValueInput<Vector4>)target;
        var gain = (ValueInput<float>)direct.Ins[1];
        Assert.That(vector.Value.X, Is.EqualTo(-10.33f).Within(.00001f));
        Assert.That(gain.Value, Is.EqualTo(1));
        Assert.That(direct.BuildSourceCode(), Does.Not.Contain("exp("));

        var finer = new GridSpace3D(new Int3(256, 256, 128), grid.Transform);
        jet.Update(finer, velocity, mask, true, 8, 0, true, out var second, out var relaxed);
        Assert.That(second, Is.SameAs(target));
        Assert.That(vector.Value.X, Is.EqualTo(-20.66f).Within(.00001f));
        Assert.That(gain.Value, Is.EqualTo(-8f / 60).Within(1e-6));
        Assert.That(relaxed.BuildSourceCode(), Does.Contain("exp(").And.Contain("saturate("));
        jet.Update(finer, Vector3.Zero, mask, true, 4, .05f, true, out _, out var same);
        Assert.That(same, Is.SameAs(relaxed));
        Assert.That(gain.Value, Is.EqualTo(-.2f).Within(1e-6));
        Assert.That(vector.Value, Is.EqualTo(Vector4.Zero));
        jet.Update(grid, velocity, mask, false, 8, 0, false, out _, out var disabled);
        Assert.That(disabled, Is.SameAs(direct));
        Assert.That(gain.Value, Is.Zero);
        jet.Update(null, velocity, mask, false, 8, 0, true, out _, out _);
        Assert.That(gain.Value, Is.Zero);
        Assert.That(vector.Value, Is.EqualTo(Vector4.Zero));
        jet.Update(grid, new Vector3(float.NaN), mask, true, 8, 0, true, out _, out _);
        Assert.That(gain.Value, Is.Zero);
        Assert.That(vector.Value, Is.EqualTo(Vector4.Zero));
        jet.Update(grid, velocity, mask, true, -1, 0, true, out _, out _);
        Assert.That(gain.Value, Is.Zero);
        jet.Update(grid, velocity, null, false, 8, 0, true, out _, out var missing);
        Assert.That(((ConstantValue<float>)missing).Value, Is.Zero);
        jet.Update(grid, velocity, new ConstantValue<float>(1), true, 8, .01f, true, out _, out var changed);
        Assert.That(changed, Is.Not.SameAs(relaxed));
    }
}
