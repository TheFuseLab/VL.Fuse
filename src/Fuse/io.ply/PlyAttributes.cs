using System.Collections.Generic;
using Fuse.compute;
using Stride.Core.Mathematics;
using VL.Core;

namespace Fuse.io.ply;

public static class PlyAttributes
{
    /// <summary>
    /// Reads an optional normal from an interleaved PLY vertex. An incomplete
    /// channel has no normal, so it must not read adjacent fields or vertices.
    /// </summary>
    public static void ReadNormal(NodeContext nodeContext, IBufferInput<float> buffer,
        ShaderNode<int> vertexOffset, IReadOnlyList<string> fields, out ShaderNode<Vector3> normal)
    {
        if (fields == null || buffer == null || vertexOffset == null)
        {
            normal = new ConstantValue<Vector3>(Vector3.Zero);
            return;
        }

        int x = -1, y = -1, z = -1;
        for (var i = 0; i < fields.Count; i++)
        {
            switch (fields[i])
            {
                case "nx": x = i; break;
                case "ny": y = i; break;
                case "nz": z = i; break;
            }
        }

        if (x < 0 || y < 0 || z < 0)
        {
            normal = new ConstantValue<Vector3>(Vector3.Zero);
            return;
        }

        var contexts = new NodeSubContextFactory(nodeContext);
        ShaderNode<float> Read(int offset)
        {
            var index = new Operator<int>(contexts.NextSubContext(),
                [vertexOffset, new ConstantValue<int>(offset)], null, "+");
            return new BufferGet<float>(contexts.NextSubContext(), buffer, index, null);
        }

        normal = new Float3Join(contexts.NextSubContext(), Read(x), Read(y), Read(z));
    }
}
