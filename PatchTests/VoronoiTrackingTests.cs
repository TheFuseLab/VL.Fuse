using System;
using System.IO;
using NUnit.Framework;

namespace PatchTests;

[TestFixture]
public class VoronoiTrackingTests
{
    [Test]
    public void UpdateNeighborsAppliesInclusiveRadiusToAllCandidateSources()
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory,
            "../../../../vl/shaders/FuseComputeVoronoiTracking.sdsl");
        var source = File.ReadAllText(path);
        var functions = source[(source.IndexOf('{') + 1)..source.IndexOf("int GetClosestNeighborToPosition(", StringComparison.Ordinal)];
        // The unmodified loop code reuses counter names and the compiler unrolls empty
        // insertion paths. Keep all other diagnostics fatal in this behavior test.
        var shader = "#pragma warning(disable: 3078 3557)\n" + functions + @"
            StructuredBuffer<float4> cases : register(t0);
            RWStructuredBuffer<float4> results : register(u0);
            RWStructuredBuffer<float3> positions : register(u1);
            RWStructuredBuffer<int> ids : register(u2);
            RWStructuredBuffer<int> states : register(u3);
            RWStructuredBuffer<float> distances : register(u4);

            [numthreads(1,1,1)]
            void main()
            {
                positions[0] = float3(0, 0, 0);
                positions[1] = float3(0, 0.5, 0);
                positions[2] = float3(0, 0, 1);
                positions[3] = float3(3, 0, 0);
                for (int i = 0; i < 4; ++i) states[i] = 0;

                for (int test = 0; test < 8; ++test)
                {
                    for (int j = 0; j < 32; ++j) ids[j] = -1;
                    // Recheck IDs 3 and 1, then find ID 2 via neighbor 1.
                    ids[0] = 3;
                    ids[1] = 1;
                    ids[8] = 2;
                    float4 args = cases[test];
                    int count = UpdateNeighbors(positions, ids, states, distances,
                        (int)args.y, 0, 0, 8, args.x, 0, (int)args.z, 4);
                    results[test] = float4(count, ids[0], ids[1], ids[2]);
                }
            }";

        float[] inputs =
        [
            // Radius, previous count, random samples, unused
            0.25f, 2, 0, 0,
            0.5f, 2, 0, 0,
            0.99f, 2, 0, 0,
            1, 2, 0, 0,
            0, 2, 0, 0,
            -1, 2, 0, 0,
            1, 0, 40, 0,
            0.25f, 0, 40, 0
        ];
        float[] expected =
        [
            // Count followed by sorted IDs, with -1 for cleared slots
            0, -1, -1, -1,
            1, 1, -1, -1,
            1, 1, -1, -1,
            2, 1, 2, -1,
            3, 1, 2, 3,
            3, 1, 2, 3,
            2, 1, 2, -1,
            0, -1, -1, -1
        ];
        var actual = ShaderTestRunner.RunFloat4(shader, 8, inputs,
            scratch: [(4, 12), (32, 4), (4, 4), (32, 4)]);
        Assert.That(actual, Is.EqualTo(expected));
    }
}
