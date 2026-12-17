using Fuse;
using Fuse.function;
using Fuse.Raymarching;
using NUnit.Framework;
using Stride.Core.Mathematics;
using VL.App.ConsoleHost;
using VL.Core;

namespace PatchTests;

[TestFixture]
public class VolumeTraceTests
{
    private sealed class Input<T>(string expression) : ShaderNode<T>(NodeContext.CurrentRoot, "input")
    {
        public override string ID => expression;
        protected override string SourceTemplate() => "";
    }

    // One float4 per ray: entry, exit, opaque depth, number of intervals.
    private static float[] Run(string expression, bool checkDepth, float jitter, params float[] rays)
    {
        using var host = new ConsoleAppHost(_ => new object(), state => state);
        using var scope = host.MakeCurrent();
        var context = NodeContext.CurrentRoot;
        var ray = new FunctionParameter<MarchRay>(context, null);
        var distance = new FunctionParameter<float>(context, null, theId: 1);
        var limits = new FunctionParameter<Vector2>(context, null, theId: 2);
        var value = new Input<Vector4>(expression.Replace("RAY", ray.ID).Replace("DIST", distance.ID)
            .Replace("LIMITS", limits.ID));
        var field = new Delegate3In1Out<MarchRay, float, Vector2, Vector4>(context, value, ray, distance, limits);
        VolumeTrace.Integrate(context, field, new Input<MarchRay>("cameraRay"),
            new Input<float>("paramsIn.x"), new Input<float>("paramsIn.y"), new Input<int>("int(paramsIn.w)"),
            checkDepth ? new Input<float>("paramsIn.z") : null, new ConstantValue<float>(jitter), out var color);
        var body = color.BuildSourceCode();
        var shader = $$"""
            struct MarchRay { float3 origin; float3 direction; };
            StructuredBuffer<float4> data : register(t0);
            RWStructuredBuffer<float4> result : register(u0);
            {{field.Functions[field.FunctionName]}}
            [numthreads(1,1,1)]
            void main(uint3 id : SV_DispatchThreadID)
            {
                float4 paramsIn = data[id.x];
                MarchRay cameraRay;
                cameraRay.origin = float3(1, 0, 0);
                cameraRay.direction = float3(2, 0, 0);
                {{body}}
                result[id.x] = {{color.ID}};
            }
            """;
        return ShaderTestRunner.RunFloat4(shader, rays.Length / 4, rays, rays.Length / 4);
    }

    private const string Fog = "float4(0.8, 0.4, 0.2, 0.5 / 180.0)";

    private static void Check(float[] values, int index, float alpha, float r = 0.8f,
        float g = 0.4f, float b = 0.2f)
    {
        float[] expected = [r * alpha, g * alpha, b * alpha, alpha];
        for (var c = 0; c < 4; c++)
            Assert.That(values[4 * index + c], Is.EqualTo(expected[c]).Within(0.000002f),
                $"Ray {index}, component {c}");
    }

    [Test]
    public void OneStepWeightsOnlyThePartInFrontOfTheSurface()
    {
        var values = Run(Fog, true, 0,
            2,6,1,1, 2,6,2,1, 2,6,3,1, 2,6,4,1, 2,6,6,1, 2,6,7,1);
        Check(values, 0, 0);
        Check(values, 1, 0);
        Check(values, 2, 0.125f);
        Check(values, 3, 0.25f);
        Check(values, 4, 0.5f);
        Check(values, 5, 0.5f);
    }

    [Test]
    public void PreviousStepsKeepTheirFullWeightAtAndBetweenBoundaries()
    {
        var values = Run(Fog, true, 0, 2,6,3,2, 2,6,4,2, 2,6,5,2, 2,6,6,2);
        Check(values, 0, 0.125f);
        Check(values, 1, 0.25f);
        Check(values, 2, 0.25f + 0.75f * 0.125f);
        Check(values, 3, 0.25f + 0.75f * 0.25f);
    }

    [TestCase(-0.5f)]
    [TestCase(0f)]
    [TestCase(0.5f)]
    public void ClippedEndpointAndRayPositionAgreeAndKeepTheOriginalRange(float jitter)
    {
        // With entry 2 and depth 4 the sampled distances are 2 and 4, positions 5 and 9.
        var values = Run("float4(DIST / 10, RAY.origin.x / 10, (LIMITS.y - LIMITS.x) / 10, 0.5 / 180.0)",
            true, jitter, 2,6,4,1);
        Check(values, 0, 0.25f, 0.3f, 0.7f, 0.4f);
    }

    [Test]
    public void JitterCannotBringColorFromBehindTheOccluder()
    {
        var values = Run("float4(DIST > 4.1 ? 1 : 0, RAY.origin.x > 9.2 ? 1 : 0, 1, 0.5 / 180.0)",
            true, 0.5f, 2,6,4.1f,2);
        Check(values, 0, 0.25f + 0.75f * 0.0125f, 0, 0, 1);
    }

    [TestCase(-0.5f, 3f)]
    [TestCase(0f, 4f)]
    [TestCase(0.5f, 5f)]
    public void OnlyTheInteriorSampleMovesWithBlueNoise(float jitter, float middle)
    {
        var values = Run("float4(DIST / 10, 0, 0, 0.5 / 180.0)", true, jitter, 2,6,6,2);
        // Two trapezoids with one shared sample, composited front to back.
        float red = (2 + middle) / 20 * 0.25f + (middle + 6) / 20 * 0.75f * 0.25f;
        Assert.That(values[0], Is.EqualTo(red).Within(0.000002f));
        Assert.That(values[3], Is.EqualTo(0.4375f).Within(0.000002f));
    }

    [Test]
    public void FinalTrapezoidSamplesDensityAtDepthInsteadOfBehindIt()
    {
        // At entry 2 the opacity is zero. At depth 3 it is 1/180, at the hidden exit it is 4/180.
        var values = Run("float4(1, 0, 0, (DIST - LIMITS.x) / 180.0)", true, 0, 2,6,3,1);
        Check(values, 0, 0.125f, 1, 0, 0);
    }

    [Test]
    public void EmptyAndReversedIntervalsContributeNothing()
    {
        var values = Run(Fog, true, 0, 2,2,5,1, 3,2,4,2, 0,0,0,0, 2,float.PositiveInfinity,5,3);
        for (int i = 0; i < 4; i++) Check(values, i, 0);
    }

    [Test]
    public void MissingDepthUsesTheWholeIntervalAndPreservesTheOneStepMinimum()
    {
        var values = Run(Fog, false, 0, 2,6,1,1, 2,6,1,0, 2,6,1,-1, 2,6,1,2);
        for (int i = 0; i < 3; i++) Check(values, i, 0.5f);
        Check(values, 3, 0.4375f);
    }
}
