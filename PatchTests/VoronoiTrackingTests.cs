using System;
using System.IO;
using NUnit.Framework;

namespace PatchTests;

[TestFixture]
public class VoronoiTrackingTests
{
    private static readonly string ShaderPath = Path.Combine(TestContext.CurrentContext.TestDirectory,
        "../../../../vl/shaders/FuseComputeVoronoiTracking.sdsl");

    [Test]
    public void StrideCanParseTheVoronoiTrackingMixin()
    {
        Stride.Shaders.Parser.StrideShaderParser.Parse(File.ReadAllText(ShaderPath), Path.GetFileName(ShaderPath));
    }

    private static string TrackingShader()
    {
        var source = File.ReadAllText(ShaderPath);
        var functions = source[(source.IndexOf('{') + 1)..source.IndexOf("int GetClosestNeighborToPosition(", StringComparison.Ordinal)];
        // The compiler unrolls empty insertion paths for constant inputs.
        return "#pragma warning(disable: 3557)\n" + functions + @"
            StructuredBuffer<float4> cases : register(t0);
            RWStructuredBuffer<float4> results : register(u0);
            RWStructuredBuffer<float3> positions : register(u1);
            RWStructuredBuffer<int> ids : register(u2);
            RWStructuredBuffer<int> states : register(u3);
            RWStructuredBuffer<float> distances : register(u4);

            [numthreads(1,1,1)]
            void main()
            {";
    }

    [Test]
    public void UpdateNeighborsAppliesInclusiveRadiusToAllCandidateSources()
    {
        var shader = TrackingShader() + @"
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

    [Test]
    public void InvalidCountsAndStaleIdsCannotCrossRowBoundaries()
    {
        var shader = TrackingShader() + @"
                for (int p = 0; p < 6; ++p) positions[p] = float3(p, 0, 0);
                for (int t = 0; t < 7; ++t)
                {
                    for (int i = 0; i < 12; ++i) { ids[i] = -1; distances[i] = -9; }
                    ids[2] = 4;
                    ids[3] = 3;
                    ids[4] = 0; // A tempting closer candidate in the next row.
                    float4 args = cases[t];
                    int count = UpdateNeighbors(positions, ids, states, distances,
                        (int)args.x, 1, 0, 2, 0, 0, 0, 6);
                    results[t] = float4(count, ids[2], ids[3], distances[4]);
                    if (ids[4] != 0 || ids[1] != -1) results[t].w = 100;
                }

                // Both levels of the search can contain IDs from a larger population.
                ids[2] = 6;
                ids[3] = 5;
                int a = UpdateNeighbors(positions, ids, states, distances, 2, 1, 0, 2, 0, 0, 0, 4);
                results[7] = float4(a, ids[2], ids[3], ids[4]);
                ids[2] = 3;
                ids[3] = 1;
                ids[6] = 4;
                ids[7] = 0;
                int b = UpdateNeighbors(positions, ids, states, distances, 2, 1, 0, 2, 0, 0, 0, 4);
                results[8] = float4(b, ids[2], ids[3], distances[2]);
            }";
        float[] inputs =
        [
            -1, 0, 0, 0,  0, 0, 0, 0,  1, 0, 0, 0,  2, 0, 0, 0,
            3, 0, 0, 0,  65, 0, 0, 0,  1000000, 0, 0, 0
        ];
        float[] expected =
        [
            0, -1, -1, -9,  0, -1, -1, -9,  1, 4, -1, -9,  2, 3, 4, -9,
            2, 3, 4, -9,  2, 3, 4, -9,  2, 3, 4, -9,
            0, -1, -1, 0,  2, 0, 3, 1
        ];
        Assert.That(ShaderTestRunner.RunFloat4(shader, 9, inputs,
            scratch: [(6, 12), (12, 4), (6, 4), (12, 4)]), Is.EqualTo(expected));
    }

    [Test]
    public void FullRowsAreSortedAndCappedAt64()
    {
        var shader = TrackingShader() + @"
                for (int p = 0; p < 66; ++p) positions[p] = float3(p, 0, 0);
                for (int t = 0; t < 3; ++t)
                {
                    for (int i = 0; i < 66 * 64; ++i) ids[i] = -1;
                    // Row 1 contains 64 candidates in descending distance order.
                    for (int j = 0; j < 64; ++j) ids[64 + j] = 65 - j;
                    ids[63] = 123;
                    ids[128] = 0;
                    distances[128] = -9;
                    int count = UpdateNeighbors(positions, ids, states, distances,
                        1000000, 1, 0, (int)cases[t].x, 0, 0, 0, 66);
                    int wrong = 0;
                    for (int k = 0; k < 64; ++k)
                    {
                        if (ids[64+k] != k+2 || distances[64+k] != (k+1)*(k+1)) ++wrong;
                    }
                    results[t] = float4(count, wrong, ids[63], distances[128]);
                }
            }";
        float[] widths = [64, 0, 0, 0,  65, 0, 0, 0,  1000000, 0, 0, 0];
        float[] expected = [64, 0, 123, -9,  64, 0, 123, -9,  64, 0, 123, -9];
        Assert.That(ShaderTestRunner.RunFloat4(shader, 3, widths,
            scratch: [(66, 12), (66 * 64, 4), (66, 4), (66 * 64, 4)]), Is.EqualTo(expected));
    }

    [TestCase(4, 7, 8)]
    [TestCase(4, 8, 7)]
    [TestCase(3, 8, 8)]
    public void IncompleteRowsAreExcludedDuringResize(int positions, int ids, int distances)
    {
        var shader = TrackingShader() + @"
                for (int i = 0; i < 3; ++i) positions[i] = float3(i, 0, 0);
                for (int j = 0; j < 7; ++j) { ids[j] = -1; distances[j] = -9; }
                ids[6] = 42;
                for (int t = 0; t < 5; ++t)
                {
                    int count = UpdateNeighbors(positions, ids, states, distances,
                        42, (int)cases[t].x, 0, (int)cases[t].y, 0, 0, 40, 4);
                    results[t] = float4(count, ids[6], distances[6], ids[0]);
                }
                ids[0] = 3;
                ids[1] = 2;
                int n = UpdateNeighbors(positions, ids, states, distances, 2, 0, 0, 2, 0, 0, 0, 4);
                results[5] = float4(n, ids[0], ids[1], distances[0]);
            }";
        float[] inputs = [-1, 2, 0, 0,  3, 2, 0, 0,  4, 2, 0, 0,  0, 0, 0, 0,  0, -1, 0, 0];
        float[] expected =
        [
            0, 42, -9, -1,  0, 42, -9, -1,  0, 42, -9, -1,
            0, 42, -9, -1,  0, 42, -9, -1,  1, 2, -1, 4
        ];
        Assert.That(ShaderTestRunner.RunFloat4(shader, 6, inputs,
            scratch: [(positions, 12), (ids, 4), (4, 4), (distances, 4)]), Is.EqualTo(expected));
    }

    [Test]
    public void ReusingStorageAfterShrinkAndGrowthNeverConsumesAdjacentSlots()
    {
        var shader = TrackingShader() + @"
                for (int p = 0; p < 8; ++p) positions[p] = float3(p, 0, 0);
                for (int j = 0; j < 32; ++j) ids[j] = -1;
                ids[0] = 3;
                ids[1] = 2;
                ids[2] = 1;
                int count = UpdateNeighbors(positions, ids, states, distances, 3, 0, 0, 4, 0, 0, 0, 8);
                results[0] = float4(count, ids[0], ids[1], ids[2]);

                // Even if a stale count reaches the shader, width 1 owns only slot zero.
                ids[0] = 5;
                count = UpdateNeighbors(positions, ids, states, distances, count, 0, 0, 1, 0, 0, 0, 8);
                results[1] = float4(count, ids[0], ids[1], distances[1]);
                count = UpdateNeighbors(positions, ids, states, distances, count, 0, 0, 4, 0, 0, 0, 8);
                results[2] = float4(count, ids[0], ids[1], ids[2]);

                // Same storage, smaller population. The former target 5 no longer exists.
                count = UpdateNeighbors(positions, ids, states, distances, count, 0, 0, 4, 0, 0, 0, 4);
                results[3] = float4(count, ids[0], ids[1], distances[0]);
            }";
        float[] expected = [3, 1, 2, 3,  1, 5, 2, 4,  1, 5, -1, -1,  0, -1, -1, 1000000];
        Assert.That(ShaderTestRunner.RunFloat4(shader, 4,
            scratch: [(8, 12), (32, 4), (8, 4), (32, 4)]), Is.EqualTo(expected));
    }

    private static string PathShader()
    {
        var source = File.ReadAllText(ShaderPath);
        var functions = source[source.IndexOf("int GetNextNeighborTrajectory(", StringComparison.Ordinal)..
            source.IndexOf("void AtomicAddFloat(", StringComparison.Ordinal)];
        // Pass the lookahead through cases rather than folding the loop at compile time.
        return functions + @"
            StructuredBuffer<float4> cases : register(t0);
            RWStructuredBuffer<float4> results : register(u0);
            RWStructuredBuffer<float> costs : register(u1);
            RWStructuredBuffer<int> ids : register(u2);
            RWStructuredBuffer<int> counts : register(u3);
            RWStructuredBuffer<float3> positions : register(u4);
            RWStructuredBuffer<int> nextIds : register(u5);

            [numthreads(1, 1, 1)]
            void main()
            {";
    }

    [Test]
    public void TrajectoryClampsBothCountsAndReturnsTheFirstHop()
    {
        var shader = PathShader() + @"
                // 0 -> 1 -> 3 beats 0 -> 2 only with lookahead.
                costs[0] = 9; costs[1] = 7; costs[2] = 4; costs[3] = 2; costs[4] = 0;
                ids[0] = 1; ids[1] = 2;
                ids[4] = 4; ids[5] = 4; // An attractive target just beyond row 1.
                for (int i = 0; i < 5; ++i) counts[i] = 0;
                for (int t = 0; t < 5; ++t)
                {
                    int n = (int)cases[t].x;
                    counts[0] = n;
                    ids[2] = 4; ids[3] = 4; // Just beyond row 0.
                    int direct = GetNextNeighborTrajectory(costs, ids, counts, 2, 0, (int)cases[t].y);
                    counts[0] = 2; counts[1] = n;
                    ids[2] = 1; ids[3] = 0;
                    int bounded = GetNextNeighborTrajectory(costs, ids, counts, 2, 0, (int)cases[t].y + 1);
                    ids[3] = 3;
                    int via = GetNextNeighborTrajectory(costs, ids, counts, 2, 0, (int)cases[t].y + 1);
                    results[t] = float4(direct, bounded, via, ids[4]);
                }
            }";
        float[] inputs =
        [
            -1, 0, 0, 0,
            0, 0, 0, 0,
            1, 0, 0, 0,
            2, 0, 0, 0,
            1_000_000, 0, 0, 0
        ];
        float[] expected =
        [
            0, 2, 2, 4,
            0, 2, 2, 4,
            1, 2, 2, 4,
            2, 2, 1, 4,
            2, 2, 1, 4
        ];
        Assert.That(ShaderTestRunner.RunFloat4(shader, 5, inputs,
            scratch: [(5, 4), (10, 4), (5, 4)]), Is.EqualTo(expected));
    }

    [TestCase(4, 8, 4, 4)]
    [TestCase(3, 10, 5, 3)]
    [TestCase(5, 7, 5, 3)]
    [TestCase(5, 10, 3, 3)]
    public void TrajectoryRejectsStaleIdsAtEveryHop(int costs, int ids, int counts, int firstInvalid)
    {
        var shader = PathShader() + @"
                costs[0] = 9; costs[1] = 7; costs[2] = 4;
                counts[0] = 2; counts[1] = 2; counts[2] = 0;
                for (int t = 0; t < 3; ++t)
                {
                    int stale = (int)cases[t].x;
                    ids[0] = stale; ids[1] = 1;
                    ids[2] = stale; ids[3] = 2;
                    int a = GetNextNeighborTrajectory(costs, ids, counts, 2, 0, (int)cases[t].y);
                    int b = GetNextNeighborTrajectory(costs, ids, counts, 2, 0, (int)cases[t].y + 2);
                    ids[0] = 1; ids[1] = 2; ids[3] = stale;
                    int c = GetNextNeighborTrajectory(costs, ids, counts, 2, 0, (int)cases[t].y + 2);
                    int d = GetNextNeighborTrajectory(costs, ids, counts, 2, stale, (int)cases[t].y + 1);
                    results[t] = float4(a, b, c, d);
                }
            }";
        float[] inputs = [-1, 0, 0, 0,  firstInvalid, 0, 0, 0,  1_000_000, 0, 0, 0];
        float[] expected = [1, 1, 2, 0,  1, 1, 2, 0,  1, 1, 2, 0];
        Assert.That(ShaderTestRunner.RunFloat4(shader, 3, inputs,
            scratch: [(costs, 4), (ids, 4), (counts, 4)]), Is.EqualTo(expected));
    }

    [Test]
    public void TrajectoryUsesTheTrackingStrideAndRejectsEmptyLayouts()
    {
        var shader = PathShader() + @"
                costs[0] = 1; costs[1] = 9; costs[2] = 4;
                counts[1] = 1; ids[64] = 2; ids[65] = 0;
                for (int i = 0; i < 5; ++i)
                    results[i] = float4(GetNextNeighborTrajectory(costs, ids, counts,
                        (int)cases[i].x, 1, (int)cases[i].y), 0, 0, 0);
            }";
        float[] inputs =
        [
            -1, 0, 0, 0,
            0, 0, 0, 0,
            64, 0, 0, 0,
            65, 0, 0, 0,
            1_000_000, 0, 0, 0
        ];
        float[] expected =
        [
            -1, 0, 0, 0,
            -1, 0, 0, 0,
            2, 0, 0, 0,
            2, 0, 0, 0,
            2, 0, 0, 0
        ];
        Assert.That(ShaderTestRunner.RunFloat4(shader, 5, inputs,
            scratch: [(3, 4), (192, 4), (3, 4)]), Is.EqualTo(expected));
    }

    [Test]
    public void TrajectoryFollowsTwoHopsWithoutReturningTheFinalNode()
    {
        var shader = PathShader() + @"
                costs[0] = 9; costs[1] = 8; costs[2] = 4; costs[3] = 5; costs[4] = 1;
                counts[0] = 2; counts[1] = 1; counts[2] = 0; counts[3] = 2; counts[4] = 0;
                ids[0] = 1; ids[1] = 2; ids[2] = 3; ids[6] = -1; ids[7] = 4;
                int depth = (int)cases[0].x;
                int one = GetNextNeighborTrajectory(costs, ids, counts, 2, 0, depth);
                int two = GetNextNeighborTrajectory(costs, ids, counts, 2, 0, depth + 1);
                ids[7] = 5;
                int stale = GetNextNeighborTrajectory(costs, ids, counts, 2, 0, depth + 1);
                int empty = GetNextNeighborTrajectory(costs, ids, counts, 64, 0, depth);
                results[0] = float4(one, two, stale, empty);
            }";
        Assert.That(ShaderTestRunner.RunFloat4(shader, 1, [1, 0, 0, 0],
            scratch: [(5, 4), (10, 4), (5, 4)]), Is.EqualTo(new float[] { 2, 1, 2, -1 }));
    }

    [TestCase(3, 5, 3, 3)]
    [TestCase(2, 6, 3, 3)]
    [TestCase(3, 6, 2, 3)]
    [TestCase(3, 6, 3, 2)]
    public void ShortestPathsUsesOnlyCompleteRows(int costs, int ids, int positions, int nextIds)
    {
        var shader = PathShader() + @"
                positions[0] = float3(0, 0, 0); positions[1] = float3(1, 0, 0);
                costs[0] = 9; costs[1] = 0;
                nextIds[0] = -1; nextIds[1] = -1;
                ids[0] = -1; ids[1] = 2;
                ids[2] = 1; ids[3] = 1; ids[4] = 1;
                uint capacity, stride;
                costs.GetDimensions(capacity, stride);
                if (capacity > 2) costs[2] = 6;
                nextIds.GetDimensions(capacity, stride);
                if (capacity > 2) nextIds[2] = 99;
                positions.GetDimensions(capacity, stride);
                if (capacity > 2) positions[2] = float3(2, 0, 0);

                ProcessNeighborsCore(0, 2, positions, ids, costs, nextIds);
                ProcessNeighborsCore(2, 2, positions, ids, costs, nextIds);
                results[0] = float4(costs[0], nextIds[0], costs[1], nextIds[1]);
                float cost = 6;
                int next = 99;
                costs.GetDimensions(capacity, stride);
                if (capacity > 2) cost = costs[2];
                nextIds.GetDimensions(capacity, stride);
                if (capacity > 2) next = nextIds[2];
                results[1] = float4(cost, next, ids[2], ids[4]);

                ids[0] = 1000000; ids[1] = 1;
                ProcessNeighborsCore(0, 0, positions, ids, costs, nextIds);
                results[2].xy = float2(costs[0], nextIds[0]);
                ProcessNeighborsCore(0, 2, positions, ids, costs, nextIds);
                results[2].zw = float2(costs[0], nextIds[0]);
            }";
        float[] expected = [9, -1, 0, -1,   6, 99, 1, 1,   9, -1, 1, 1];
        Assert.That(ShaderTestRunner.RunFloat4(shader, 3,
            scratch: [(costs, 4), (ids, 4), (1, 4), (positions, 12), (nextIds, 4)]), Is.EqualTo(expected));
    }
}
