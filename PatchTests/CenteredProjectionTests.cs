using Fuse.compute;
using NUnit.Framework;
using Int3 = Stride.Core.Mathematics.Int3;

namespace PatchTests;

[TestFixture]
public class CenteredProjectionTests
{
    // p=x² implies Gp=2x. The cell at x=1 sees one open X link
    // through x=2 to x=3. A wall at either location removes it.
    [TestCase(-1, 2f, 1f, -2f, 9f)]
    [TestCase(1, 0f, 0f, 0f, 9f)]
    [TestCase(2, 0f, 1f, 0f, 9f)]
    [TestCase(3, 0f, 1f, 0f, 0f)]
    public void GradientFieldIsAFixedPointOnBothSidesOfAWall(int wall, float leftD, float leftP,
        float rightD, float rightP)
    {
        string Pair(string cell) =>
            CenteredProjection.Source("div" + cell, cell, "mask", new Int3(4), "velocity", null, null, null) +
            CenteredProjection.Source("p" + cell, cell, "mask", new Int3(4), null, "pressure", "div" + cell, cell);
        var shader = $$"""
            Texture3D<float> mask : register(t0);
            Texture3D<float> pressure : register(t1);
            Texture3D<float4> velocity : register(t2);
            RWStructuredBuffer<float4> results : register(u0);
            [numthreads(1,1,1)]
            void main()
            {
                int3 left = int3(1,1,1);
                int3 right = int3(3,1,1);
                {{Pair("left")}}
                {{Pair("right")}}
                results[0] = float4(divleft, pleft, divright, pright);
            }
            """;
        var actual = ShaderTestRunner.RunWithVolumes(shader,
            (1, x => [x == wall ? 1 : 0]), (1, x => [x * x]), (4, x => [2 * x, 0, 0, 0]));
        Assert.That(actual, Is.EqualTo(new[] { leftD, leftP, rightD, rightP }).Within(1e-5));
    }

    [Test]
    public void OnlyThePressureReadMovesAndIsolatedCellsForgetPressure()
    {
        string Solve(string result, string origin, Int3 size) =>
            CenteredProjection.Source(result, "cell", "mask", size, null, "pressure", "1.5", origin);
        var shader = $$"""
            Texture3D<float> mask : register(t0);
            Texture3D<float> pressure : register(t1);
            RWStructuredBuffer<float4> results : register(u0);
            [numthreads(1,1,1)]
            void main()
            {
                int3 cell = int3(1,1,1);
                int3 shifted = int3(0,1,1);
                {{Solve("warm", "cell", new Int3(4))}}
                {{Solve("moved", "shifted", new Int3(4))}}
                {{Solve("isolated", "cell", new Int3(3))}}
                results[0] = float4(warm, moved, isolated, 0);
            }
            """;
        // Constant pressure on each of the two X parities. The three
        // open links give a damped change of -0.8 * 4 * 1.5 / 3.
        var actual = ShaderTestRunner.RunWithVolumes(shader,
            (1, x => [x == 0 ? 1 : 0]), (1, x => [x % 2 == 0 ? 7 : 5]));
        Assert.That(actual, Is.EqualTo(new[] { 3.4f, 5.4f, 0f, 0f }).Within(1e-5));
    }
}
