using System.Linq;
using Fuse.function;
using Stride.Core.Mathematics;
using VL.Core;

namespace Fuse.Raymarching;

public static class VolumeTrace
{
    // TRay is the VL MarchRay record. Keep the delegate's original (near, far) range
    // even when an opaque surface cuts the last visible interval short.
    public static void Integrate<TRay>(NodeContext nodeContext,
        Delegate3In1Out<TRay, float, Vector2, Vector4> field, ShaderNode<TRay> ray,
        ShaderNode<float> minimum, ShaderNode<float> maximum, ShaderNode<int> iterations,
        ShaderNode<float> depth, ShaderNode<float> jitter, out ShaderNode<Vector4> color)
    {
        color = new Trace<TRay>(nodeContext, field, ray, minimum, maximum, iterations, depth, jitter);
    }

    private sealed class Trace<TRay> : ShaderNode<Vector4>
    {
        private readonly Delegate3In1Out<TRay, float, Vector2, Vector4> _field;

        public Trace(NodeContext context, Delegate3In1Out<TRay, float, Vector2, Vector4> field,
            ShaderNode<TRay> ray, ShaderNode<float> minimum, ShaderNode<float> maximum,
            ShaderNode<int> iterations, ShaderNode<float> depth, ShaderNode<float> jitter)
            : base(context, "volumeColor")
        {
            _field = field;
            maximum ??= new ConstantValue<float>(100);
            SetInputs([field, ray, minimum ?? new ConstantValue<float>(0.05f), maximum,
                iterations ?? new ConstantValue<int>(180), depth ?? maximum,
                jitter ?? new ConstantValue<float>(0), .. field?.CapturedIndices ?? []]);
        }

        protected override string SourceTemplate()
        {
            var captures = string.Concat(_field.CapturedIndices.Select(index => ", " + index.ID));
            var sample = _field.FunctionName;
            return $$"""
                float4 ${resultName} = 0;
                {
                    float startT = {{Ins[2].ID}};
                    float endT = {{Ins[3].ID}};
                    int count = max(1, {{Ins[4].ID}});
                    float depthT = {{Ins[5].ID}};
                    float stepT = (endT - startT) / float(count);
                    if (depthT > startT && stepT > 0 && asuint(stepT) < (uint)0x7f800000)
                    {
                        float visibleEnd = min(endT, depthT);
                        float2 limits = float2(startT, endT);
                        {{Ins[1].TypeName()}} sampleRay = {{Ins[1].ID}};
                        float3 eye = sampleRay.origin;
                        float leftT = startT;
                        sampleRay.origin = eye + sampleRay.direction * leftT;
                        float4 previousValue = {{sample}}(sampleRay, leftT, limits{{captures}});
                        // Preserve the existing opacity convention for a complete interval.
                        float opacityScale = 180.0 / float(count);
                        [loop]
                        for (int i = 0; i < count; ++i)
                        {
                            float rightT = i == count - 1 ? endT : startT + float(i + 1) * stepT;
                            float coverage = visibleEnd >= rightT ? 1.0 : saturate((visibleEnd - leftT) / stepT);
                            // Jitter interior samples only. Keep both integration endpoints exact.
                            bool lastStep = rightT >= visibleEnd;
                            float sampleT = lastStep ? visibleEnd : clamp(rightT + {{Ins[6].ID}} * stepT, startT, visibleEnd);
                            sampleRay.origin = eye + sampleRay.direction * sampleT;
                            float4 nextValue = {{sample}}(sampleRay, sampleT, limits{{captures}});
                            float4 meanValue = (previousValue + nextValue) * 0.5;
                            float alpha = (1.0 - ${resultName}.w) * meanValue.w * opacityScale * coverage;
                            ${resultName} += float4(meanValue.xyz * alpha, alpha);
                            if (lastStep || ${resultName}.w >= 0.99300003) break;
                            previousValue = nextValue;
                            leftT = rightT;
                        }
                        ${resultName} = saturate(${resultName});
                    }
                }
                """;
        }
    }
}
