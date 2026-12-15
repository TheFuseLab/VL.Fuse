using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using NUnit.Framework;

namespace PatchTests;

[TestFixture]
public class BoxGridProjectionTests
{
    [Test]
    public void ProjectionAndCullingAgreeOnFacesAndMisses()
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../vl/shaders/FuseRenderingBoxGridProject.sdsl");
        var source = File.ReadAllText(path);
        // Compile the projection and culling functions without the unrelated inverse mapping.
        var end = source.IndexOf("float3 projectToSingleFace(", StringComparison.Ordinal);
        var shader = source[(source.IndexOf('{') + 1)..end] + @"
            StructuredBuffer<float4> data : register(t0);
            RWStructuredBuffer<float4> results : register(u0);

            [numthreads(1,1,1)]
            void main(uint3 id : SV_DispatchThreadID)
            {
                uint i = 6 + 4 * id.x;
                float3 eye = data[i].xyz;
                float3 samplePos = data[i+1].xyz;
                float3 size = data[i+2].xyz;
                float4 zoom = data[i+3];
                float3 center = float3(0,0,0);
                float4 grid = float4(4,3,0,0);
                float4x4 world = float4x4(1,0,0,0, 0,1,0,0, 0,0,1,0, 0,0,0,1);
                int face, rawFace;
                float2 localUV, rawUV, uv;
                float3 hit;
                float3 pos = projectParticleByViewPosition(samplePos,center,size,zoom,eye,
                    face,localUV,data,data,data,data,data);
                float3 raw = projectParticleRaw(samplePos,world,center,size,zoom,eye,
                    hit,rawFace,rawUV,uv,data,grid);
                int visible = cullParticleAABB(samplePos,world,center,size,zoom,eye,data,grid,0);
                results[3*id.x] = float4(pos,face);
                results[3*id.x+1] = float4(raw,rawFace);
                results[3*id.x+2] = float4(localUV,visible,length(rawUV - localUV));
            }";

        var input = new List<float>();
        // Six unit tiles in a 4 x 3 atlas, then four float4 records per ray.
        for (int i = 0; i < 6; i++)
            input.AddRange([i % 4, i / 4, 1, 1]);

        var expected = new List<float>();
        var cases = new List<string>();
        void Ray(Vector3 eye, Vector3 direction, int face, float u = .5f, float v = .5f,
                 float depth = 0, Vector3? size = null, Vector4? zoom = null)
        {
            var samplePos = eye + direction;
            var dims = size ?? new Vector3(2);
            var region = zoom ?? new Vector4(0, 0, 1, 1);
            cases.Add($"Eye {eye}, direction {direction}, dimensions {dims}, zoom {region}");
            input.AddRange([eye.X, eye.Y, eye.Z, 0, samplePos.X, samplePos.Y, samplePos.Z, 0,
                dims.X, dims.Y, dims.Z, 0, region.X, region.Y, region.Z, region.W]);
            if (face < 0) u = v = 0;
            float x = face < 0 ? 0 : face % 4 + u;
            float y = face < 0 ? 0 : face / 4 + v;
            expected.AddRange([x, y, depth, face, x, y, depth, face, u, v, face, 0]);
        }

        var x = Vector3.UnitX;
        var y = Vector3.UnitY;
        var z = Vector3.UnitZ;
        var origin = Vector3.Zero;
        Ray(origin, -y, 0);
        Ray(origin, y, 1);
        Ray(origin, x, 2);
        Ray(origin, z, 3);
        Ray(origin, -x, 4);
        Ray(origin, -z, 5);
        Ray(2 * x, -x, 2);
        Ray(2 * x, x, -1);
        Ray(2 * x, y, -1);
        Ray(x, y, 1, 1);
        Ray(-x, y, 1, 0);
        Ray(.99999f * x, y, 1, .999995f);
        Ray(-.99999f * x, y, 1, .000005f);
        Ray(x, -x, 4, depth: 1);
        Ray(origin, origin, -1);
        Ray(origin, x, -1, size: new(2, 0, 2));
        Ray(origin, x, -1, zoom: new(0, 0, 0, 1));
        Ray(origin, x, -1, zoom: new(0, 1, 1, 1));
        Ray(origin, x + y + z, 3, 0, 1);
        Ray(origin, new(.5f, .2f, .1f), 2, .6f, .7f, MathF.Sqrt(.3f));
        var far = new Vector3(3000, 300, 300);
        Ray(far, -far, 2, .55f, .55f, MathF.Sqrt(1.02f));

        var farther = new Vector3(10000, 1000, 1000);
        Ray(farther, -farther, 2, .55f, .55f, MathF.Sqrt(1.02f));

        var actual = ShaderTestRunner.RunFloat4(shader, expected.Count / 4, input.ToArray(), cases.Count);
        for (int i = 0; i < cases.Count; i++)
            Assert.That(actual.AsSpan(i * 12, 12).ToArray(),
                Is.EqualTo(expected.GetRange(i * 12, 12)).Within(1e-4f), cases[i]);
    }
}
