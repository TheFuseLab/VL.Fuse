using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;

namespace PatchTests;

[TestFixture]
public class OctreeDepthTests
{
    [Test]
    public void WorkItemsRespectNonnegativeMinimumDepthAndScreenSize()
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../vl/shaders");
        var common = File.ReadAllText(Path.Combine(path, "FuseCommonOctreeCulling.sdsl"));
        var box = File.ReadAllText(Path.Combine(path, "FuseCommonOctreeCullingBoxGrid.sdsl"));

        // Exercise both first passes on a fully visible subtree. The test populates
        // the input buffers in the same thread, so bind them as writable here.
        var passes = common[(common.IndexOf('{') + 1)..common.IndexOf("void ProcessWorkItem_AndSelectLOD(", StringComparison.Ordinal)]
            + @"
            uint BoxGridNodeVisibility(int id, RWStructuredBuffer<float3> uv, float margin, float height, out float size)
            {
                size = height;
                return 2;
            }
            " + box[box.IndexOf("void GenerateWorkItems_BoxGrid(", StringComparison.Ordinal)..box.IndexOf("void ProcessWorkItem_AndSelectLOD_BoxGrid(", StringComparison.Ordinal)];
        var shader = passes.Replace("StructuredBuffer<GPUOctreeNode>", "RWStructuredBuffer<GPUOctreeNode>")
            .Replace("StructuredBuffer<float2>", "RWStructuredBuffer<float2>")
            .Replace("StructuredBuffer<float4>", "RWStructuredBuffer<float4>") + @"
            StructuredBuffer<int4> cases : register(t0);
            RWStructuredBuffer<float4> results : register(u0);
            RWStructuredBuffer<GPUOctreeNode> nodes : register(u1);
            RWStructuredBuffer<int> work : register(u2);
            RWStructuredBuffer<int> counter : register(u3);
            RWStructuredBuffer<float2> projection : register(u4);
            RWStructuredBuffer<float4> planes : register(u5);
            RWStructuredBuffer<float3> uv : register(u6);
            RWStructuredBuffer<int> flags : register(u7);

            [numthreads(1,1,1)]
            void main()
            {
                planes[0] = float4(1,0,0,1);
                planes[1] = float4(-1,0,0,1);
                planes[2] = float4(0,1,0,1);
                planes[3] = float4(0,-1,0,1);
                planes[4] = float4(0,0,1,1);
                planes[5] = float4(0,0,-1,1);
                uint count, stride;
                cases.GetDimensions(count, stride);
                for (uint i = 0; i < count; ++i)
                {
                    int4 c = cases[i];
                    GPUOctreeNode node = (GPUOctreeNode)0;
                    node.BoundsMin = -0.5;
                    node.BoundsMax = 0.5;
                    node.BoundsSize = 1;
                    node.LODLevel = (uint)c.y;
                    node.ChildStartIndex = 1;
                    nodes[0] = node;
                    node.ChildStartIndex = 0xffffffffu;
                    node.IndexCount = 1;
                    node.LODLevel++;
                    for (int j = 1; j <= 8; ++j) nodes[j] = node;

                    // At distance 1 with focal length 2, the projected size is c.z.
                    projection[0] = float2(2, c.z);
                    counter[0] = 0;
                    GenerateWorkItems(planes, projection, c.w, 6, 0, float3(0,0,1), 1, c.x, 0, nodes, work, counter);
                    int2 regular = int2(counter[0], work[0]);
                    counter[0] = 0;
                    GenerateWorkItems_BoxGrid(uv, 0, c.z, 1, c.x, 0, nodes, work, counter, flags);
                    results[i] = float4(regular, counter[0], work[0]);
                }
            }";

        var inputs = new List<float>();
        var expected = new List<float>();
        foreach (var depth in new[] { int.MinValue, -1, 0, 1, 3, int.MaxValue })
        foreach (var level in new[] { 0, 1, 2, 3, 4, 5, 6, int.MaxValue })
        foreach (var size in new[] { 2, 3 })
        {
            // Pass integer bits through the runner's float4 upload buffer.
            inputs.AddRange([BitConverter.Int32BitsToSingle(depth), BitConverter.Int32BitsToSingle(level),
                BitConverter.Int32BitsToSingle(size), BitConverter.Int32BitsToSingle(1)]);
            long minimum = Math.Max(0, depth);
            bool descend = level < minimum || (size > 2 && level < minimum + 3);
            // The stack visits the last child first. BoxGrid delegates LOD to pass two.
            expected.AddRange(descend ? [8, 8] : [1, 0]);
            expected.AddRange(level < minimum ? [8, 8] : [1, 0]);
        }

        var actual = ShaderTestRunner.RunFloat4(shader, inputs.Count / 4, inputs.ToArray(),
            scratch: [(9, 48), (8, 4), (1, 4), (1, 8), (6, 16), (1, 12), (9, 4)]);
        Assert.That(actual, Is.EqualTo(expected));
    }
}
