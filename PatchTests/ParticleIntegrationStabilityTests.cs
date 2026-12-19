using System;
using System.Linq;
using NUnit.Framework;

namespace PatchTests;

public partial class ParticleIntegrationTests
{
    [TestCase("EulerAccel")]
    [TestCase("RungeKutta2Accel")]
    [TestCase("RungeKutta4Accel")]
    [TestCase("VerletAccel")]
    [TestCase("LeapFrogAccel")]
    [TestCase("RungeKutta2Forward")]
    [TestCase("RungeKutta4Forward")]
    public void IntegrationLongRun(string mode)
    {
        const int seconds = 300;
        var forward = mode.EndsWith("Forward", StringComparison.Ordinal);
        // A spring has conserved energy. A prescribed circular flow instead
        // conserves radius. Both give a unit circle in the coordinates below.
        var field = forward ? "3 * float3(-p.y, p.x, 0)" : "-9 * p";
        var ordinate = forward ? "arg_0.y" : "-arg_1.x / omega";
        var shader = $$"""
            StructuredBuffer<float4> cases : register(t0);
            RWStructuredBuffer<float4> results : register(u0);
            float3 sampleField(float3 p, float3 v, float t) { return {{field}}; }
            [numthreads(1,1,1)]
            void main(uint3 id : SV_DispatchThreadID)
            {
                float4 scenario = cases[id.x];
                float arg_3 = scenario.y;
                float omega = 3 / sqrt(arg_3);
                float3 arg_0 = float3(1,0,0), arg_1 = 0;
                float y = 0, peak = 0, turns = 0;
                [loop] for (int i = 0; i < (int)scenario.w; i++)
                {
                    float arg_2 = (1 + ((i & 1) == 0 ? -scenario.z : scenario.z)) / scenario.x;
                    float t = (i - ((i & 1) == 0 ? 0 : scenario.z)) / scenario.x;
                    {{IntegrationBody(mode)}}
                    float prev = y;
                    y = {{ordinate}};
                    if (prev < 0 && y >= 0 && arg_0.x > 0) turns += 1;
                    peak = max(peak, abs(arg_0.x * arg_0.x + y * y - 1));
                }
                results[id.x] = float4(arg_0.x, y, turns, peak);
            }
            """;

        var cases = (from mass in new[] { 0.5f, 1f, 2f, 4f }
                     from fps in new[] { 15, 30, 60, 120 }
                     from jitter in new[] { 0f, 0.5f }
                     select (mass, fps, jitter)).ToArray();
        var input = cases.SelectMany(c => new[] { c.fps, c.mass, c.jitter, c.fps * seconds }).ToArray();
        var output = ShaderTestRunner.RunFloat4(shader, cases.Length, input, cases.Length);
        for (int i = 0; i < cases.Length; i++)
        {
            var (mass, fps, jitter) = cases[i];
            var w = forward ? 3 : 3 / Math.Sqrt(mass);
            double x = output[4 * i], y = output[4 * i + 1], turns = output[4 * i + 2], peak = output[4 * i + 3];
            var ratio = x * x + y * y;
            var phase = Math.Atan2(y, x) + Math.Tau * (turns + (y < 0 ? 1 : 0));
            var label = $"{mode} m={mass} fps={fps} jitter={jitter}";
            Console.WriteLine(FormattableString.Invariant($"{label} ratio={ratio:G10} peak={peak:G7} phase={phase - w * seconds:G8}"));
            Assert.That(double.IsFinite(phase) && double.IsFinite(peak) && double.IsFinite(ratio), Is.True, label);
            double lo = w * (1 - jitter) / fps, hi = w * (1 + jitter) / fps;
            if (mode.StartsWith("RungeKutta", StringComparison.Ordinal))
            {
                // Apply the RK stability polynomial to i*z. Its squared modulus
                // predicts both the gain of explicit midpoint and the loss of RK4.
                bool rk4 = mode.StartsWith("RungeKutta4", StringComparison.Ordinal);
                (double gain, double angle) Step(double z)
                {
                    var re = 1 - z * z / 2 + (rk4 ? Math.Pow(z, 4) / 24 : 0);
                    var im = z - (rk4 ? z * z * z / 6 : 0);
                    return (re * re + im * im, Math.Atan2(im, re));
                }
                var a = Step(lo);
                var b = Step(hi);
                var pairs = fps * seconds / 2;
                var expected = Math.Pow(a.gain * b.gain, pairs);
                Assert.That(ratio / expected, Is.EqualTo(1).Within(0.001), label);
                Assert.That(phase, Is.EqualTo((a.angle + b.angle) * pairs).Within(0.001), label);
            }
            else
            {
                bool euler = mode == "EulerAccel";
                var bound = euler ? hi / (2 - hi) : hi * hi / 4;
                Assert.That(peak, Is.LessThan(bound + 0.001), label);
                // The product of the short and long step matrices has determinant
                // one. Its half trace gives the cosine of the phase per pair.
                var sum = lo + hi;
                var product = lo * hi;
                var trace = 2 - sum * sum + (euler ? product * product : product * sum * sum / 4);
                var angle = Math.Acos(trace / 2) * (fps * seconds / 2);
                // The endpoint of the discrete ellipse adds a bounded phase offset.
                Assert.That(phase, Is.EqualTo(angle).Within(bound + 0.001), label);
            }
        }
    }
}
