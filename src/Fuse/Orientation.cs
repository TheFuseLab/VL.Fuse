using Stride.Core.Mathematics;
using VL.Core;

namespace Fuse.Math;

public static class Orientation
{
    /// <summary>
    /// Build a right-handed frame with Y along direction and X along direction cross up.
    /// A zero direction gives the identity frame. Parallel vectors use a perpendicular X.
    /// </summary>
    public static void BuildAxes(NodeContext nodeContext, ShaderNode<Vector3> direction, ShaderNode<Vector3> up,
        out ShaderNode<Vector3> axisX, out ShaderNode<Vector3> axisY, out ShaderNode<Vector3> axisZ)
    {
        var factory = new NodeSubContextFactory(nodeContext);
        var y = new DeclareValue<Vector3>(factory.NextSubContext());
        var z = new DeclareValue<Vector3>(factory.NextSubContext());
        axisX = new Frame(factory.NextSubContext(), direction, up, y, z);
        axisY = new Output<Vector3>(factory.NextSubContext(), axisX, y);
        axisZ = new Output<Vector3>(factory.NextSubContext(), axisX, z);
    }

    private sealed class Frame : ShaderNode<Vector3>
    {
        public Frame(NodeContext context, ShaderNode<Vector3> direction, ShaderNode<Vector3> up,
            ShaderNode<Vector3> y, ShaderNode<Vector3> z) : base(context, "axisX")
        {
            // Preserve the defaults of the unconnected VL pins.
            SetInputs([direction ?? new ConstantValue<Vector3>(Vector3.UnitX),
                up ?? new ConstantValue<Vector3>(Vector3.UnitY), y, z]);
        }

        protected override string SourceTemplate()
        {
            // Select a usable vector before each normalize, even when the compiler
            // evaluates both sides of a conditional. Bit tests survive fast math.
            return $$"""
                ${resultType} ${resultName};
                {
                    float3 direction = {{Ins[0].GetReference()}};
                    float3 upVector = {{Ins[1].GetReference()}};
                    uint lengthBits = asuint(dot(direction, direction));
                    bool moving = lengthBits >= (uint)0x00800000 && lengthBits < (uint)0x7f800000;
                    float3 yAxis = normalize(moving ? direction : float3(0, 1, 0));
                    float3 side = cross(yAxis, upVector);
                    float sideSquared = dot(side, side);
                    uint sideBits = asuint(sideSquared);
                    bool usable = moving && sideBits >= (uint)0x00800000 && sideBits < (uint)0x7f800000
                        && sideSquared >= 1e-5 * dot(upVector, upVector);

                    // Project a non-parallel cardinal axis into the plane normal to Y.
                    // This keeps +X for vertical motion and also works for a custom up.
                    float3 seed = abs(yAxis.x) < 0.9 ? float3(1, 0, 0) : float3(0, 0, 1);
                    float3 fallback = seed - yAxis * dot(seed, yAxis);
                    ${resultName} = normalize(usable ? side : fallback);
                    {{Ins[2].ID}} = yAxis;
                    {{Ins[3].ID}} = cross(${resultName}, yAxis);
                }
                """;
        }
    }
}
