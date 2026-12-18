using Fuse.compute;
using Stride.Core.Mathematics;
using VL.Core;
using VL.Core.Import;
using VL.Model;

[assembly: ImportType(typeof(MacCormackDye<>), Category = "Fuse.Compute.Experimental")]

namespace Fuse.compute;

/// <summary>Correct a Fluid3D linear tracer sample before dissipation and reset.</summary>
[ProcessNode]
public sealed class MacCormackDye<T>
{
    private readonly NodeContext _context;
    private Correction _cached;

    [Fragment(Order = 0)]
    public MacCormackDye([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext)
        => _context = nodeContext;

    [Fragment(Order = 1)]
    public void Update(ShaderNode<T> linear, ShaderNode<float> forward, ShaderNode<Int3> coordsOffset,
        bool enabled, out ShaderNode<T> output)
    {
        output = linear;
        // Advect3D supplies SampleLevel(target, sampler, uvw, lod). Reuse its
        // sampler and target so both directions see the same texture binding.
        if (!enabled || forward == null || linear is not TextureFunction<T> ||
            linear.Ins is not [ITextureAttribute target, SamplerInput sampler, ShaderNode<Vector3>, ShaderNode<float>] ||
            !(target is TextureAttribute<float> { Name: "Density" } or TextureAttribute<Vector4> { Name: "DYE" }))
        {
            _cached = null;
            return;
        }
        if (_cached == null || _cached.Linear != linear || _cached.Forward != forward || _cached.Offset != coordsOffset)
            _cached = new Correction(_context, linear, forward, coordsOffset, target, sampler);
        output = _cached;
    }

    private sealed class Correction : ShaderNode<T>, ITextureExpression
    {
        internal readonly ShaderNode<T> Linear;
        internal readonly ShaderNode<float> Forward;
        internal readonly ShaderNode<Int3> Offset;
        private readonly ITextureAttribute _target;
        private readonly SamplerInput _sampler;
        private readonly TextureAttribute<Vector4> _velocity;
        private readonly TextureAttribute<float> _obstacle;
        private readonly DynamicIndex _cell;
        private readonly ShaderNode<Int3> _shift;

        public Correction(NodeContext context, ShaderNode<T> linear, ShaderNode<float> forward,
            ShaderNode<Int3> offset, ITextureAttribute target, SamplerInput sampler) : base(context, "correctedDye")
        {
            Linear = linear;
            Forward = forward;
            Offset = offset;
            _target = target;
            _sampler = sampler;
            var c = new NodeSubContextFactory(context);
            _velocity = new TextureAttribute<Vector4>(c.NextSubContext(), "Velocity", true);
            _obstacle = new TextureAttribute<float>(c.NextSubContext(), "Obstacle", true);
            _cell = new DynamicIndex(c.NextSubContext(), null);
            _shift = offset ?? new ConstantValue<Int3>(Int3.Zero);
            SetInputs([linear, forward, _shift, _velocity, _obstacle, _cell]);
        }

        protected override string SourceTemplate()
        {
            if (_target.TextureInput == null || _target.TextureInput.TextureCoordinateCount() != 3)
                return $"{TypeName()} {ID} = {Linear.ID};";
            var size = _target.TextureInput.TextureSize();
            return DyeCorrection.Source(TypeName(), ID, Linear.ID, Forward.ID, _shift.ID, _cell.ID,
                _target.TextureInput.ID, _velocity.TextureID(), _obstacle.TextureID(), _sampler.ID, size);
        }
    }
}

internal static class DyeCorrection
{
    // Reconstruct the eight forward samples needed for the reverse interpolation
    // directly from the original texture. No provisional volume or second swap.
    internal static string Source(string type, string result, string linear, string dt, string offset,
        string cell, string field, string velocity, string obstacle, string sampler, Int3 size) => $$"""
        {{type}} {{result}} = {{linear}};
        {
            float3 extent = float3({{size.X}}, {{size.Y}}, {{size.Z}});
            float4 centerFlow = {{velocity}}[{{cell}}];
            float3 delta = centerFlow.xyz * {{dt}};
            float3 departure = float3({{cell}}) - delta;
            float3 reversePos = float3({{cell}}) + delta;
            if (all({{offset}} == int3(0,0,0)) && all(departure >= 0.0) && all(departure < extent - 1.0)
                && all(reversePos >= 0.0) && all(reversePos < extent - 1.0) && {{obstacle}}[{{cell}}] <= 0.0)
            {
                int3 donorBase = int3(departure);
                int3 reverseBase = int3(reversePos);
                float3 fraction = frac(reversePos);
                {{type}} low = {{field}}[donorBase];
                {{type}} high = low;
                {{type}} reversed = ({{type}})0.0;
                bool validTrace = true;
                for (int corner = 0; corner < 8; ++corner)
                {
                    int3 side = int3(corner & 1, (corner >> 1) & 1, corner >> 2);
                    int3 donor = donorBase + side;
                    {{type}} value = {{field}}[donor];
                    low = min(low, value);
                    high = max(high, value);
                    int3 q = reverseBase + side;
                    float4 neighborFlow = {{velocity}}[q];
                    float3 p = float3(q) - neighborFlow.xyz * {{dt}};
                    float3 uv = (p + 0.5) / extent;
                    float3 weights = lerp(1.0 - fraction, fraction, float3(side));
                    float weight = weights.x * weights.y * weights.z;
                    validTrace = validTrace && {{obstacle}}[donor] <= 0.0 &&
                        (weight == 0.0 || (all(p >= 0.0) && all(p <= extent - 1.0) &&
                        {{obstacle}}[q] <= 0.0 && {{obstacle}}.SampleLevel({{sampler}}, uv, 0) <= 0.0));
                    {{type}} transported = {{field}}.SampleLevel({{sampler}}, uv, 0);
                    reversed += weight * transported;
                }
                {{type}} original = {{field}}[{{cell}}];
                {{type}} candidate = {{linear}} + 0.5 * (original - reversed);
                if (validTrace && all(isfinite(candidate)) && all(candidate >= low) && all(candidate <= high))
                    {{result}} = candidate;
            }
        }
        """;
}
