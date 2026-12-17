using System;
using System.IO;
using NUnit.Framework;

namespace PatchTests;

[TestFixture]
public class DistanceGradientTests
{
    // Compile the actual mixin body. Keep positions and size parameters in a buffer
    // so the shader compiler cannot fold away the singular cases.
    private static float[] Sample(string expression, float x, float y, float a, float b)
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../vl/shaders/FuseCommonSDG.sdsl");
        var source = File.ReadAllText(path);
        var shader = source[(source.IndexOf('{') + 1)..source.LastIndexOf('}')] + $$"""
            StructuredBuffer<float4> cases : register(t0);
            RWStructuredBuffer<float4> results : register(u0);

            [numthreads(1,1,1)]
            void main(uint3 id : SV_DispatchThreadID)
            {
                float4 data = cases[id.x];
                float2 p = data.xy;
                float a = data.z;
                float b = data.w;
                float2 closest;
                results[id.x] = float4({{expression}}, 0);
            }
            """;
        return ShaderTestRunner.RunFloat4(shader, 1, [x, y, a, b]);
    }

    [TestCase(0, 0, 0.5f, -0.5f, 0, 0)]
    [TestCase(0, 0, 0, 0, 0, 0)]
    [TestCase(1e-8f, 0, 0.5f, -0.5f, 1, 0)]
    [TestCase(0, -1e-8f, 0, 1e-8f, 0, -1)]
    [TestCase(0.3f, 0.4f, 0.5f, 0, 0.6f, 0.8f)]
    [TestCase(-1, 0, 0.5f, 0.5f, -1, 0)]
    public void CirclePreservesSignedDistanceAndRadialDirection(float x, float y, float radius,
        float distance, float gx, float gy)
    {
        var result = Sample("sdgCircle(p, a)", x, y, radius, 0);
        Assert.That(result[0], Is.EqualTo(distance).Within(radius == 0 ? 1e-12 : 1e-6));
        Assert.That(result[1], Is.EqualTo(gx).Within(1e-6));
        Assert.That(result[2], Is.EqualTo(gy).Within(1e-6));
    }

    // The HLSL compiler also checks divisions while folding literal arguments.
    [TestCase("sdgCircle(float2(0,0), 1)", -1, 0, 0)]
    [TestCase("sdgEllipse(float2(0,0), float2(2,1))", -1, 0, 0)]
    [TestCase("sdMoon(float2(0.25,0), 0, 1, 0.5)", 0.25f, -1, 0)]
    [TestCase("sdParabola(float2(0,0.5), 1, 1, 0)", 0.5f, 0, -1)]
    public void LiteralArgumentsCompileAndReturnFiniteValues(string expression, float distance, float gx, float gy)
    {
        var result = Sample(expression, 0, 0, 0, 0);
        Assert.That(result[0], Is.EqualTo(distance).Within(1e-6));
        Assert.That(result[1], Is.EqualTo(gx).Within(1e-6));
        Assert.That(result[2], Is.EqualTo(gy).Within(1e-6));
    }

    [TestCase("sdgPie(p, float2(1,0), a)", 0, 0, 1, 0, 0)]
    [TestCase("sdgArc(p, float2(1,0), float2(1,0), a, b)", 0, 0, 1, 0.25f, 0.75f)]
    [TestCase("sdgTriangleIsosceles(p, float2(a,b))", 0, 1, 1, 1, 0)]
    [TestCase("sdgQuad(p, float2(-1,-1), float2(1,-1), float2(1,1), float2(-1,1))", 1, 0, 0, 0, 0)]
    [TestCase("sdgCross(p, float2(a,b))", 1, 0, 1, 0.5f, 0)]
    [TestCase("sdgSegment(p, float2(-1,0), float2(1,0), a)", 0, 0, 0.25f, 0, -0.25f)]
    [TestCase("sdgHexagon(p, a)", 0, 1, 1, 0, 0)]
    [TestCase("sdgVesica(p, a, b)", 0, 0, 1, 0, -1)]
    [TestCase("sdgParallelogram(p, a, b, 0)", 0, 1, 1, 1, 0)]
    [TestCase("sdMoon(p, a, 1, b)", 0.5f, 0, 0.5f, 0.75f, 0.75f)]
    [TestCase("sdgEllipse(p, float2(a,b))", 0, 0, 1, 1, -1)]
    [TestCase("sdgEllipse(p, float2(a,b))", 2, 0, 2, 1, 0)]
    [TestCase("sdParabola(p, a, b, 0)", 0, 1, 1, 1, 0)]
    [TestCase("sdBezier(p, float2(0,0), float2(1,1), float2(2,0))", 0, 0, 0, 0, 0)]
    [TestCase("sdgTrapezoid(p, a, b, 1, closest)", 0, 1, 1, 0.5f, 0)]
    [TestCase("sdgBox(p, float2(a,b), 0)", 1, 0, 1, 1, 0)]
    [TestCase("sdgHeart(p)", 0, 0, 0, 0, 0)]
    [TestCase("sdgPentagon(p, a)", 0, -1, 1, 0, 0)]
    public void CentersEdgesAndVerticesHaveFiniteGradients(string expression,
        float x, float y, float a, float b, float distance)
    {
        var result = Sample(expression, x, y, a, b);
        Assert.That(result[0], Is.EqualTo(distance).Within(1e-5));
        Assert.That(float.IsFinite(result[1]) && float.IsFinite(result[2]), Is.True,
            $"Gradient ({result[1]}, {result[2]})");
    }

    // Check both sides of a signed boundary as well as very short segments.
    [TestCase("sdgHexagon(p, a)", 0, 0.999f, 1, 0, -0.001f, 0, 1)]
    [TestCase("sdgHexagon(p, a)", 0, 1.001f, 1, 0, 0.001f, 0, 1)]
    [TestCase("sdgSegment(p, float2(0,0), float2(a,0), b)", 5e-9f, -1e-8f, 1e-8f, 0, 1e-8f, 0, -1)]
    [TestCase("sdgEllipse(p, float2(a,b))", 0, -1, 1, 1, 0, 0, -1)]
    [TestCase("sdgEllipse(p, float2(a,b))", 0, 0, 2, 1, -1, 0, 0)]
    [TestCase("sdMoon(p, a, 1, b)", 0.25f, 0, 0, 0.5f, 0.25f, -1, 0)]
    [TestCase("sdParabola(p, a, b, 0)", 0, 0.5f, 1, 1, 0.5f, 0, -1)]
    [TestCase("sdgSegment(p, float2(a,0), float2(a,0), b)", 1, 0, 0, 0.25f, 0.75f, 1, 0)]
    [TestCase("sdgSegment(p, float2(0,0), float2(a,0), b)", 0, 0, 0, 0, 0, 0, 0)]
    [TestCase("sdgEllipse(p, float2(a,b))", 0.5f, 0, 0, 1, 0.5f, 1, 0)]
    [TestCase("sdgEllipse(p, float2(a,b))", 0, 0.5f, 1, 0, 0.5f, 0, 1)]
    [TestCase("sdgEllipse(p, float2(a,b))", 0, 0, 0, 0, 0, 0, 0)]
    [TestCase("sdBezier(p, float2(0,0), float2(a,0), float2(b,0))", 1, 1, 1, 2, 1, 0, 1)]
    [TestCase("sdParabola(p, a, b, 0)", 0, 1, 1, 0, 1, 0, 1)]
    [TestCase("sdParabola(p, a, b, 0)", 1, 0.5f, 0, 1, 1, 1, 0)]
    [TestCase("sdgSMinSmooth(float3(p.x,1,0), float3(p.y,0,1), a)", -1, 1, 0, 0, -1, 1, 0)]
    [TestCase("sdgSMinSmooth(float3(p.x,1,0), float3(p.y,0,1), a)", 0, 0, 0, 0, 0, 0, 1)]
    [TestCase("sdgSMinSmooth(float3(p.x,1,0), float3(p.y,0,1), a)", 0, 0, 0.25f, 0, -0.25f, 0.5f, 0.5f)]
    public void SignedGradientsAndLimitingCasesMatchGeometry(string expression,
        float x, float y, float a, float b, float distance, float gx, float gy)
    {
        var result = Sample(expression, x, y, a, b);
        Assert.That(result[0], Is.EqualTo(distance).Within(1e-12 + Math.Abs(distance) * 1e-4));
        Assert.That(result[1], Is.EqualTo(gx).Within(1e-5));
        Assert.That(result[2], Is.EqualTo(gy).Within(1e-5));
    }
}
