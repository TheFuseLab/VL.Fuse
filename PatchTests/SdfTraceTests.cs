using Fuse;
using Fuse.function;
using Fuse.Raymarching;
using NUnit.Framework;
using Stride.Core.Mathematics;
using VL.App.ConsoleHost;
using VL.Core;

namespace PatchTests;

[TestFixture]
public class SdfTraceTests
{
    // Use runtime ray data so FXC cannot fold the loop or the degenerate cases.
    private sealed class Input<T>(string expression) : ShaderNode<T>(NodeContext.CurrentRoot, "input")
    {
        public override string ID => expression;
        protected override string SourceTemplate() => "";
    }

    private static float[] Run<T>(string fieldExpression, float scale, params float[] rays)
    {
        using var host = new ConsoleAppHost(_ => new object(), state => state);
        using var scope = host.MakeCurrent();
        var context = NodeContext.CurrentRoot;
        var point = new FunctionParameter<Vector3>(context, null);
        var field = new Delegate1In1Out<Vector3, T>(context,
            new Input<T>(fieldExpression.Replace("POINT", point.ID)), point);
        SdfTrace.Project(context, field, new Input<Vector3>("ray.xyz"), new Input<Vector3>("float3(ray.w,0,0)"),
            new Input<float>("limits.x"), new Input<float>("limits.y"), new Input<int>("int(limits.z)"),
            scale, out var position, out var distance, out var miss);
        var body = miss.BuildSourceCode();
        var shader = $$"""
            StructuredBuffer<float4> data : register(t0);
            RWStructuredBuffer<float4> result : register(u0);
            {{field.Functions[field.FunctionName]}}
            [numthreads(1,1,1)]
            void main(uint3 id : SV_DispatchThreadID)
            {
                float4 ray = data[2 * id.x];
                float4 limits = data[2 * id.x + 1];
                {{body}}
                result[id.x] = float4({{position.ID}}.x, {{position.ID}}.y, {{distance.ID}}, {{miss.ID}} ? 1 : 0);
            }
            """;
        return ShaderTestRunner.RunFloat4(shader, rays.Length / 8, rays, rays.Length / 8);
    }

    private static void Check(float[] results, int index, bool hit, float x, float t, float epsilon = 1e-5f)
    {
        var i = 4 * index;
        Assert.That(results[i + 3], Is.EqualTo(hit ? 0 : 1), $"Miss for ray {index}");
        Assert.That(results[i], Is.EqualTo(x).Within(epsilon), $"Position for ray {index}");
        Assert.That(results[i + 2], Is.EqualTo(t).Within(epsilon), $"Distance for ray {index}");
    }

    [Test]
    public void SphereTestsCurrentSampleIncludingBothEndsOfInterval()
    {
        var values = Run<float>("length(POINT) - 1", 1,
            // Origin, direction.x, min, max, iterations, padding
            -3,0,0,1, 0,5,1,0,         // budget ends before the predicted hit
            -3,0,0,1, 0,2,2,0,         // last permitted sample, exact far plane
            -3,0,0,1, 2,2,1,0,         // singleton interval
            -3,0,0,1, 0,1.9f,10,0,    // clipped before surface
            -1,0,0,1, 0,5,1,0,         // exact zero at t = 0
             0,0,0,1, 0,5,2,0,         // exit from inside
            -3,0,0,2, 0,5,2,0,         // non-unit direction
            -3,1,0,1, 0,5,200,0,       // tangent
            -3,1.01f,0,1, 0,5,200,0,   // near miss
            -3,0,0,1, 1.99995f,5,1,0); // already within tolerance, do not advance
        Check(values, 0, false, -3, 0);
        Check(values, 1, true, -1, 2);
        Check(values, 2, true, -1, 2);
        Check(values, 3, false, -1.1f, 1.9f);
        Check(values, 4, true, -1, 0);
        Check(values, 5, true, 1, 1);
        Check(values, 6, true, -1, 1);
        Check(values, 7, true, 0, 3, 0.015f);
        Check(values, 8, false, 2, 5);
        Check(values, 9, true, -1.00005f, 1.99995f);
    }

    [Test]
    public void InvalidRaysAndEmptyBudgetsMissEvenOnSurface()
    {
        var values = Run<float>("POINT.x", 1,
            0,0,0,1, 0,2,0,0,
            0,0,0,1, 0,2,-1,0,
            0,0,0,0, 0,2,10,0,
            0,0,0,1, 1,0,10,0,
            0,0,0,1, 0,float.NaN,10,0);
        for (int i = 0; i < 5; i++) Check(values, i, false, 0, 0);
    }

    [TestCase(1f)]
    [TestCase(0.1f)]
    [TestCase(0.05f)]
    [TestCase(0f)]
    public void PositiveFieldNeverHitsWhenStepsAreShortened(float scale)
    {
        var values = Run<float>("POINT.y", scale, 0,0.001f,0,1, 3,10,180,0);
        Check(values, 0, false, 3 + 179 * 0.001f * scale, 3 + 179 * 0.001f * scale, 0.00005f);
    }

    [Test]
    public void StepScaleCanResolveThinFeaturesWithoutRelaxingTolerance()
    {
        // This overestimate steps over the entire negative interval [0.8, 1.2] at full speed.
        const string field = "2 * (abs(POINT.x - 1) - 0.2)";
        var fast = Run<float>(field, 1, 0,0,0,1, 0,2,10,0);
        Check(fast, 0, false, 2, 2);
        var slow = Run<float>(field, 0.5f, 0,0,0,1, 0,2,2,0, 2,0,0,-1, 0,2,2,0);
        Check(slow, 0, true, 0.8f, 0.8f);
        Check(slow, 1, true, 1.2f, 0.8f);
    }

    [Test]
    public void ToleranceHasAnAbsoluteFloorAndDoesNotGrowUnbounded()
    {
        var values = Run<float>("POINT.y", 1,
            0,0.0000005f,0,1, 0,1,1,0,
            0,0.00025f,0,1, 5,6,1,0,
            0,0.001f,0,1, 1000000,1000010,180,0);
        Check(values, 0, true, 0, 0);
        Check(values, 1, false, 5, 5);
        Check(values, 2, false, 1000000, 1000000); // too small to advance a float
    }

    [Test]
    public void RefineOvershootWithinBudgetUsingFirstComponentOnly()
    {
        var values = Run<Vector2>("float2(POINT.x * 3, 42)", 1,
            -1,0,0,1, 0,5,2,0, -1,0,0,1, 0,5,20,0);
        Check(values, 0, false, 2, 3);
        Check(values, 1, true, 0, 1, 0.0001f);
    }

    [Test]
    public void DiscontinuityAndInvalidSamplesAreNotSurfaces()
    {
        var values = Run<float>("POINT.x < 0 ? -1 : 1", 1, -0.5f,0,0,1, 0,2,100,0);
        Assert.That(values[3], Is.EqualTo(1));
        values = Run<float>("POINT.y", 1, 0,float.NaN,0,1, 0,2,10,0, 0,float.PositiveInfinity,0,1, 0,2,10,0);
        Check(values, 0, false, 0, 0);
        Check(values, 1, false, 0, 0);
    }
}
