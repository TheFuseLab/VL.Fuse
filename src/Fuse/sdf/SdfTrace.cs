using System.Linq;
using Fuse.function;
using VL.Core;

namespace Fuse.Raymarching;

public static class SdfTrace
{
    // One trace supplies all three outputs, also when a caller only consumes the position.
    public static void Project<TDomain, T>(NodeContext nodeContext, Delegate1In1Out<TDomain, T> field,
        ShaderNode<TDomain> origin, ShaderNode<TDomain> direction, ShaderNode<float> minimum,
        ShaderNode<float> maximum, ShaderNode<int> iterations, float stepScale,
        out ShaderNode<TDomain> position, out ShaderNode<float> distance, out ShaderNode<bool> miss)
    {
        var factory = new NodeSubContextFactory(nodeContext);
        var t = new DeclareValue<float>(factory.NextSubContext(), new ConstantValue<float>(0));
        var missed = new DeclareValue<bool>(factory.NextSubContext(), new ConstantValue<bool>(true));
        position = new Trace<TDomain, T>(factory.NextSubContext(), field, origin, direction,
            minimum, maximum, iterations, stepScale, t, missed);
        distance = new Output<float>(factory.NextSubContext(), position, t);
        miss = new Output<bool>(factory.NextSubContext(), position, missed);
    }

    private sealed class Trace<TDomain, T> : ShaderNode<TDomain>
    {
        private readonly Delegate1In1Out<TDomain, T> _field;

        public Trace(NodeContext context, Delegate1In1Out<TDomain, T> field,
            ShaderNode<TDomain> origin, ShaderNode<TDomain> direction, ShaderNode<float> minimum,
            ShaderNode<float> maximum, ShaderNode<int> iterations, float scale,
            ShaderNode<float> t, ShaderNode<bool> missed) : base(context, "sdfPosition")
        {
            _field = field;
            SetInputs([t, missed, field, origin, direction, minimum ?? new ConstantValue<float>(0.05f),
                maximum ?? new ConstantValue<float>(100), iterations ?? new ConstantValue<int>(180),
                new ConstantValue<float>(float.IsFinite(scale) ? System.Math.Clamp(scale, 0, 1) : 0),
                .. field?.CapturedIndices ?? []]);
        }

        protected override string SourceTemplate()
        {
            var t = Ins[0].ID;
            var missed = Ins[1].ID;
            var captures = string.Concat(_field.CapturedIndices.Select(index => ", " + index.ID));
            // Keep t in ray parameter units. Test the raw field at the current sample before
            // advancing. A sign change brackets a root, but isn't itself proof of a hit.
            return $$"""
                ${resultType} ${resultName} = {{Ins[3].ID}};
                {
                    float speed = length({{Ins[4].ID}});
                    float startT = {{Ins[5].ID}};
                    float endT = {{Ins[6].ID}};
                    float safety = {{Ins[8].ID}};
                    // FXC can optimize isfinite away under fast math. Check the IEEE exponent instead.
                    if (speed > 0 && asuint(speed) < (uint)0x7f800000 && startT <= endT &&
                        asuint(abs(startT)) < (uint)0x7f800000 && asuint(abs(endT)) < (uint)0x7f800000)
                    {
                        float sampleT = startT;
                        float lowerT = startT;
                        float upperT = endT;
                        bool initialInside = false;
                        bool bracketed = false;
                        [loop]
                        for (int i = 0; i < {{Ins[7].ID}}; ++i)
                        {
                            {{t}} = sampleT;
                            ${resultName} = {{Ins[3].ID}} + {{Ins[4].ID}} * sampleT;
                            float d = {{_field.FunctionName}}(${resultName}{{captures}}).x;
                            if (asuint(abs(d)) >= (uint)0x7f800000) break;
                            float tolerance = clamp(abs(sampleT) * speed * 0.0001, 0.000001, 0.0001);
                            if (abs(d) <= tolerance)
                            {
                                {{missed}} = false;
                                break;
                            }
                            if (i == 0) initialInside = d < 0;
                            if ((d < 0) != initialInside)
                            {
                                bracketed = true;
                                upperT = sampleT;
                            }
                            else lowerT = sampleT;

                            if (bracketed)
                            {
                                sampleT = lowerT + (upperT - lowerT) * 0.5;
                                if (sampleT <= lowerT || sampleT >= upperT) break;
                            }
                            else
                            {
                                sampleT = min(endT, lowerT + abs(d) * safety / speed);
                                if (sampleT <= lowerT) break;
                            }
                        }
                    }
                }
                """;
        }
    }
}
