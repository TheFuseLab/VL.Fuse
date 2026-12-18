using Fuse.compute;
using Stride.Core.Mathematics;
using VL.Core;
using VL.Core.Import;
using VL.Model;

[assembly: ImportType(typeof(MidpointVelocity<>), Category = "Fuse.Compute.Experimental")]

namespace Fuse.compute;

/// <summary>Trace the self-advection of Fluid3D velocity with an explicit midpoint step.</summary>
[ProcessNode]
public sealed class MidpointVelocity<T>
{
    private readonly NodeContext _context;
    private MidpointSample _cached;

    [Fragment(Order = 0)]
    public MidpointVelocity([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext)
        => _context = nodeContext;

    [Fragment(Order = 1)]
    public void Update(ShaderNode<T> linear, ShaderNode<float> forward, ShaderNode<Int3> coordsOffset,
        bool enabled, out ShaderNode<T> output)
    {
        output = linear;
        if (!enabled || forward == null || linear is not TextureFunction<Vector4> sample ||
            sample.Ins is not [TextureAttribute<Vector4> { Name: "Velocity" } field,
                SamplerInput sampler, ShaderNode<Vector3> uv, ShaderNode<float> level])
        {
            _cached = null;
            return;
        }

        if (_cached == null || _cached.Sample != sample || _cached.Forward != forward || _cached.Offset != coordsOffset)
            _cached = new MidpointSample(_context, sample, forward, coordsOffset, field, sampler, uv, level);
        output = (ShaderNode<T>)(AbstractShaderNode)_cached;
    }

    private sealed class MidpointSample : ShaderNode<Vector4>, ITextureExpression
    {
        internal readonly TextureFunction<Vector4> Sample;
        internal readonly ShaderNode<float> Forward;
        internal readonly ShaderNode<Int3> Offset;
        private readonly TextureAttribute<Vector4> _field;
        private readonly TextureAttribute<float> _mask;
        private readonly DynamicIndex _cell;
        private readonly SamplerInput _sampler;
        private readonly ShaderNode<Vector3> _uv;
        private readonly ShaderNode<float> _level;
        private readonly ShaderNode<Int3> _shift;

        internal MidpointSample(NodeContext context, TextureFunction<Vector4> sample,
            ShaderNode<float> forward, ShaderNode<Int3> offset, TextureAttribute<Vector4> field,
            SamplerInput sampler, ShaderNode<Vector3> uv, ShaderNode<float> level) : base(context, "midpointVelocity")
        {
            Sample = sample;
            Forward = forward;
            Offset = offset;
            _field = field;
            _sampler = sampler;
            _uv = uv;
            _level = level;
            _shift = offset ?? new ConstantValue<Int3>(Int3.Zero);
            var c = new NodeSubContextFactory(context);
            _mask = new TextureAttribute<float>(c.NextSubContext(), "Obstacle", true);
            _cell = new DynamicIndex(c.NextSubContext(), null);
            // Keep the original Euler coordinates, not its redundant texture fetch.
            SetInputs([field, sampler, uv, level, forward, _shift, _mask, _cell]);
        }

        protected override string SourceTemplate()
        {
            if (_field.TextureCoordinateCount() != 3) return $"float4 {ID} = (float4)0.0;";
            return MidpointTrace.Source(ID, _field.TextureID(), _mask.TextureID(), _sampler.ID,
                _cell.ID, Forward.ID, _uv.ID, _shift.ID, _level.ID, _field.TextureSize());
        }
    }
}

internal static class MidpointTrace
{
    // Both samples read the same frozen field. A blocked or invalid trace retains
    // Advect3D's clamped Euler coordinates, including its moving-grid offset.
    internal static string Source(string result, string field, string mask, string sampler,
        string cell, string dt, string euler, string shift, string level, Int3 size) => $$"""
        float4 {{result}};
        {
            float3 extent = float3({{size.X}}, {{size.Y}}, {{size.Z}});
            float3 departureUV = {{euler}};
            float4 initialFlow = {{field}}[{{cell}}];
            float3 halfway = float3({{cell}}) - (0.5 * {{dt}}) * initialFlow.xyz;
            if (all({{shift}} == int3(0,0,0)) && all(halfway >= 0.0) && all(halfway <= extent - 1.0))
            {
                float3 halfUV = (halfway + 0.5) / extent;
                float4 halfFlow = {{field}}.SampleLevel({{sampler}}, halfUV, {{level}});
                float3 departure = float3({{cell}}) - {{dt}} * halfFlow.xyz;
                float3 uv = (departure + 0.5) / extent;
                if (all(departure >= 0.0) && all(departure <= extent - 1.0) &&
                    {{mask}}.SampleLevel({{sampler}}, halfUV, 0) <= 0.0 &&
                    {{mask}}.SampleLevel({{sampler}}, uv, 0) <= 0.0)
                    departureUV = uv;
            }
            {{result}} = {{field}}.SampleLevel({{sampler}}, departureUV, {{level}});
        }
        """;
}
