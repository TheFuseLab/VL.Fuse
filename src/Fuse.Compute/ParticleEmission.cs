using System;
using Fuse.compute;
using VL.Core;
using VL.Core.Import;
using VL.Lib.Collections;
using VL.Model;

[assembly: ImportType(typeof(ParticleProbabilityEmitter), Category = "Fuse.Compute.Experimental.Particles")]
[assembly: ImportType(typeof(BindParticleEmission), Category = "Fuse.Compute.Experimental.Particles")]

namespace Fuse.compute;

/// <summary>Keep the birth graph independent of the pool owned by the receiving EmissionStage.</summary>
public readonly record struct ParticleBirth(ShaderNode<float> Probability, ShaderNode<GpuVoid> OnEmit,
    int Limit, bool Enabled)
{
    internal StageDiagnostics Diagnostics { get; init; }
}

[ProcessNode(Name = "ProbabilityEmitter")]
public sealed class ParticleProbabilityEmitter
{
    private readonly StageDiagnostics _diagnostics = new();

    public void Update(ShaderNode<float> probability, ShaderNode<GpuVoid> onEmit,
        out ParticleBirth output, [Pin(Visibility = PinVisibility.Optional)] out string lastError,
        [Pin(Visibility = PinVisibility.Optional)] out string shaderCode,
        int maxEmittedParticlesCount = 1000000, bool enabled = true)
    {
        output = new(probability, onEmit, maxEmittedParticlesCount, enabled) { Diagnostics = _diagnostics };
        lastError = _diagnostics.LastError;
        shaderCode = _diagnostics.ShaderCode;
    }
}

/// <summary>Collect once, then try the emitters in pin order on disjoint windows of free slots.</summary>
[ProcessNode]
public sealed class BindParticleEmission
{
    private readonly NodeContext _context;
    private ProbabilityEmitter[] _emitters = [];
    private ComputeStageSource[] _passes = [];
    private StagePreparation _preparation;
    private FreeSlots _slots;
    private BufferGet<int> _count;

    public BindParticleEmission([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext) =>
        _context = nodeContext;

    public void Update(StructuredBufferStorage resource, Spread<ParticleBirth> emitter, ComputeStageSource collection,
        ShaderNode<float> randomSample, out ComputeStageSource output, out Stride.Graphics.Buffer header,
        out ShaderNode<int> availableGpu, bool enabled = true)
    {
        if (collection.Graph is not CollectIndices { Pool: { } pool })
        {
            _preparation = null;
            _slots = null;
            _count = null;
            _passes = [];
            _emitters = [];
            output = default;
            header = null;
            availableGpu = null;
            return;
        }

        if (_passes.Length != emitter.Count + 1 || !ReferenceEquals(pool, _slots))
        {
            var contexts = new NodeSubContextFactory(_context);
            _slots = pool;
            _count = new BufferGet<int>(contexts.NextSubContext(), pool.Selection.Header, new ConstantValue<int>(3), null);
            _emitters = new ProbabilityEmitter[emitter.Count];
            for (int i = 0; i < _emitters.Length; i++)
                _emitters[i] = new ProbabilityEmitter(contexts.NextSubContext());
            _passes = new ComputeStageSource[emitter.Count + 1];
        }
        header = pool.Selection.Header.BufferValue;
        availableGpu = _count;
        // Stopping births still lets particles die. Disabling the stage stops both passes.
        bool run = enabled && collection.Enabled;
        _passes[0] = collection with { Resource = resource, Enabled = run };
        int last = 0;
        for (int i = 0; i < emitter.Count; i++)
        {
            var spec = emitter[i];
            _emitters[i].Update(pool, spec.OnEmit, randomSample, spec.Probability, out var birth,
                spec.Limit, run && spec.Enabled);
            if (birth.Graph != null)
                _passes[++last] = birth with { Resource = resource, Diagnostics = spec.Diagnostics };
        }
        _passes.AsSpan(last + 1).Clear();
        if (last == 0)
        {
            _preparation = null;
            output = _passes[0];
            return;
        }
        var preceding = _passes.AsSpan(0, last);
        if (_preparation == null || !preceding.SequenceEqual(_preparation.Sources))
            _preparation = new(preceding);
        output = _passes[last] with { Preparation = _preparation };
    }
}
