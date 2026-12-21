using System;
using System.Collections.Generic;
using System.Linq;
using Fuse.ComputeSystem;
using Stride.Core.Mathematics;
using Stride.Rendering;
using VL.Core;

namespace Fuse.compute;

/// <summary>Field access and indices reachable from one stage root, before resource binding.</summary>
internal sealed class StageAnalysis<TField> where TField : class, IAttribute
{
    internal sealed record Field(TField[] Instances, bool Writes)
    {
        public TField Attribute => Instances[0];
    }

    public IReadOnlyList<Field> Fields { get; }
    public IReadOnlyList<DynamicIndex> Indices { get; }
    private readonly IAttribute[] _globals;
    private readonly TextureResolution.Size[] _resolutions;
    internal bool UsesGlobalIndex { get; }
    internal bool ReachesTextureStores { get; }
    internal StageRenderers Renderers { get; }
    private ValueInput<int> _iteration;
    private ValueInput<float> _deltaTime;

    public StageAnalysis(ShaderNode<GpuVoid> graph, string stageName = null)
    {
        var name = string.IsNullOrEmpty(stageName) ? graph.Name : stageName;
        var visitor = new AccessVisitor(name);
        graph.PreOrderVisit(visitor, new HashSet<AbstractShaderNode>(ReferenceEqualityComparer.Instance));
        Indices = visitor.Indices.ToArray();
        _globals = visitor.Globals.ToArray();
        _resolutions = visitor.Resolutions.Where(visitor.OwnsField).ToArray();
        UsesGlobalIndex = _globals.Any(g => g.Name == "Index");
        Renderers = visitor.Renderers;
        ReachesTextureStores = visitor.ReachesTextureStores && Renderers.IsEmpty;

        // Resolve aliases by identity before merging the backing field by name.
        // An overridden attribute can have the same name as a resource member.
        var fields = new List<Field>();
        foreach (var group in visitor.Attributes.GroupBy(a => a.Name, StringComparer.Ordinal))
        {
            if (string.IsNullOrEmpty(group.Key) || group.Any(a => a is not TField))
                throw new NotSupportedException($"{name} requires a named {typeof(TField).Name} for '{group.Key}'.");
            var instances = group.Cast<TField>().ToArray();
            var type = instances[0].ShaderNode.TypeName();
            if (instances.Any(a => a.ShaderNode.TypeName() != type))
                throw new InvalidOperationException($"{name} has conflicting types for field {group.Key}.");
            fields.Add(new Field(instances, instances.Any(visitor.Writes.Contains)));
        }
        Fields = fields;
    }

    // Each binding owns its parameter. Two stages can compile the same VL graph.
    internal void BindGlobals(StageBindingScope scope, NodeSubContextFactory contexts, Int3 size, ShaderNode<Int3> write)
    {
        _iteration = null;
        _deltaTime = null;
        foreach (var resolution in _resolutions) scope.BindResolution(resolution, size);
        foreach (var attribute in _globals) BindGlobal(attribute, scope, contexts, size, write);
    }

    private void BindGlobal(IAttribute attribute, StageBindingScope scope, NodeSubContextFactory contexts,
        Int3 size, ShaderNode<Int3> write)
    {
        // Assignments in the authored graph modify a shared shader local, never the uniform.
        // Each iteration starts with the frame delta. The authored graph can supply its own substep.
        AbstractShaderNode local = attribute switch
        {
            TemporaryAttribute<int> => scope.Iteration ??= new DeclareValue<int>(contexts.NextSubContext(),
                _iteration = new ValueInput<int>(contexts.NextSubContext(), "IterationIndex")),
            TemporaryAttribute<Int3> => scope.Index ??= new DeclareValue<Int3>(contexts.NextSubContext(), write),
            TemporaryAttribute<Vector3> => scope.Scale ??= new DeclareValue<Vector3>(contexts.NextSubContext(),
                new ConstantValue<Vector3>(new Vector3(size.X, size.Y, size.Z))),
            TemporaryAttribute<float> => scope.DeltaTime ??= new DeclareValue<float>(contexts.NextSubContext(),
                _deltaTime = new ValueInput<float>(contexts.NextSubContext(), "DeltaTime")),
            _ => throw new NotSupportedException(attribute.Name)
        };
        scope.BindField(attribute, local);
    }

    internal void SetDispatchGlobals(int index, float frameDelta)
    {
        if (_iteration != null) _iteration.Value = index;
        if (_deltaTime != null) _deltaTime.Value = frameDelta;
    }

    internal ShaderNode<GpuVoid> Wrap(IComputeGraphRegion region, ShaderNode<GpuVoid> input,
        StageBindingScope scope, ShaderNode<Int3> read, ShaderNode<Int3> write, NodeSubContextFactory contexts, Int3 size)
    {
        region.Invoke(input, out var output);
        if (output == null) throw new InvalidOperationException("Compute Graph returned no shader graph.");
        // The input is already bound. Only inspect the surrounding VL condition and branches.
        var visitor = new AccessVisitor("Compute Graph");
        output.PreOrderVisit(visitor, new HashSet<AbstractShaderNode>(ReferenceEqualityComparer.Instance) { input });
        if (!visitor.Renderers.IsEmpty)
            throw new NotSupportedException("Declare renderer callbacks in ShaderNode before wrapping the Compute Graph.");
        // Stores already belong to the bound input. A wrapper assignment would only
        // change a local copy, even when it targets the very same field instance.
        foreach (var field in visitor.Writes)
            if (field is IStructuredField or ITextureAttribute)
                throw new NotSupportedException($"Assign '{field.Name}' in ShaderNode, outside the Compute Graph wrapper.");
        foreach (var attribute in visitor.Globals)
            if (!_globals.Any(existing => ReferenceEquals(existing, attribute)))
                BindGlobal(attribute, scope, contexts, size, write);
        foreach (var attribute in visitor.Attributes)
            if (!Fields.Any(field => field.Instances.Any(instance => ReferenceEquals(attribute, instance))))
                throw new NotSupportedException($"Declare '{attribute.Name}' in ShaderNode before using it in Compute Graph.");
        foreach (var index in visitor.Indices)
            if (!Indices.Any(existing => ReferenceEquals(existing, index)))
                scope.BindIndices([index], read, write);
        foreach (var resolution in visitor.Resolutions)
            if (visitor.OwnsField(resolution) && !_resolutions.Contains(resolution))
                scope.BindResolution(resolution, size);
        return output;
    }

    private sealed class AccessVisitor(string stage) : IShaderNodeVisitor
    {
        private TextureWriteCoverage _coverage;
        public bool ReachesTextureStores = typeof(TField) == typeof(ITextureAttribute);
        public readonly List<IAttribute> Attributes = new();
        private readonly HashSet<IAttribute> _seen = new(ReferenceEqualityComparer.Instance);
        public readonly HashSet<IAttribute> Writes = new(ReferenceEqualityComparer.Instance);
        public readonly List<DynamicIndex> Indices = new();
        public readonly List<IAttribute> Globals = new();
        public readonly List<TextureResolution.Size> Resolutions = new();
        public readonly StageRenderers Renderers = new();

        // OverRideByTexture removes the field registration. Its input can have a
        // different extent even when another field in this stage has the same name.
        public bool OwnsField(TextureResolution.Size resolution) => _seen.Contains(resolution.Field);

        public void Visit(AbstractShaderNode node, int recursionLevel)
        {
            if (ReachesTextureStores && !_coverage.FallsThrough(node))
                ReachesTextureStores = false;
            if (node is CollectIndices && recursionLevel != 0)
                throw new NotSupportedException($"{stage} embeds a selection producer. Bind SelectIndices as a separate structured stage.");
            if (node.Property.TryGetValue("ComputeSystemAttribute", out var attributes))
                foreach (IAttribute attribute in attributes)
                {
                    if (attribute.IsOverridden || !_seen.Add(attribute)) continue;
                    if (attribute is TemporaryAttribute<int> { Name: "IterationIndex" } or
                        TemporaryAttribute<Int3> { Name: "Index" } or
                        TemporaryAttribute<Vector3> { Name: "ResourceScale" } or
                        TemporaryAttribute<float> { Name: "DeltaTime" })
                        Globals.Add(attribute);
                    else
                        Attributes.Add(attribute);
                }

            if (node is DynamicIndex index) Indices.Add(index);
            if (typeof(TField) == typeof(ITextureAttribute) && node is TextureResolution.Size resolution)
                Resolutions.Add(resolution);
            Renderers.Collect(node, stage);

            if (node is not IShaderWrite write) return;
            var target = write.Target;
            // Do and Output also have command inputs. Only the forwarded variable is written.
            HashSet<AbstractShaderNode> aliases = null;
            while (target is IShaderAlias alias && target is not IAttribute)
            {
                aliases ??= new(ReferenceEqualityComparer.Instance);
                if (!aliases.Add(target))
                    throw new InvalidOperationException($"{stage} has a cycle in the assignment target {target.Name}.");
                target = alias.Source;
            }
            if (target is IAttribute field && !field.IsOverridden) Writes.Add(field);
            // An assignment to an arbitrary l-value could redirect the write index.
            if (ReachesTextureStores && !TextureWriteCoverage.IsLocalTarget(target))
                ReachesTextureStores = false;
        }
    }
}

/// <summary>Borrowed graph renderers, once per phase in first traversal order.</summary>
internal sealed class StageRenderers
{
    private readonly List<IGraphicsRendererBase> _before = new();
    private readonly List<IGraphicsRendererBase> _after = new();
    internal bool IsEmpty => _before.Count == 0 && _after.Count == 0;

    internal void Collect(AbstractShaderNode node, string stage)
    {
        CollectPhase("PreRendererCall", _before);
        CollectPhase("PostRendererCall", _after);

        void CollectPhase(string key, List<IGraphicsRendererBase> phase)
        {
            if (!node.Property.TryGetValue(key, out var values)) return;
            foreach (var value in values)
            {
                if (value is not IGraphicsRendererBase renderer)
                    throw new NotSupportedException($"{stage} has an invalid {key} on {node.Name}.");
                if (!phase.Contains(renderer)) phase.Add(renderer);
            }
        }
    }

    internal void Before(RenderDrawContext context) => Draw(_before, context);
    internal void After(RenderDrawContext context) => Draw(_after, context);
    private static void Draw(List<IGraphicsRendererBase> phase, RenderDrawContext context)
    {
        foreach (var renderer in phase) renderer.Draw(context);
    }
}

/// <summary>Temporary substitutions while compiling a stage. The authored graph can feed other passes.</summary>
internal sealed class StageBindingScope : IDisposable
{
    internal DeclareValue<int> Iteration;
    internal DeclareValue<Int3> Index;
    internal DeclareValue<Vector3> Scale;
    internal DeclareValue<float> DeltaTime;
    private readonly List<(PassThroughNode<Int3> Node, ShaderNode<Int3> Input)> _bindings = new();
    private readonly List<(IAttribute Field, AbstractShaderNode Input, TextureInput Texture)> _fields = new();

    public void BindIndices(IReadOnlyList<DynamicIndex> indices, ShaderNode<Int3> read, ShaderNode<Int3> write)
    {
        foreach (var index in indices)
        {
            BindInput(index, index.UseReadIndex ? read : write);
        }
    }

    public void BindResolution(TextureResolution.Size resolution, Int3 size) =>
        BindInput(resolution, new ConstantValue<Int3>(size));

    private void BindInput(PassThroughNode<Int3> node, ShaderNode<Int3> input)
    {
        _bindings.Add((node, node.Input));
        SetInput(node, input);
    }

    public void BindField(IAttribute field, AbstractShaderNode value, TextureInput texture = null)
    {
        _fields.Add((field, field.InputAbstract, (field as ITextureAttribute)?.TextureInput));
        if (field is ITextureAttribute attribute) attribute.TextureInput = texture;
        field.InputAbstract = value;
    }

    public void Dispose()
    {
        foreach (var (field, input, texture) in _fields)
        {
            if (field is ITextureAttribute attribute) attribute.TextureInput = texture;
            field.InputAbstract = input;
        }
        for (int i = _bindings.Count - 1; i >= 0; --i)
            SetInput(_bindings[i].Node, _bindings[i].Input);
    }

    private static void SetInput(PassThroughNode<Int3> node, ShaderNode<Int3> input)
    {
        node.Input = input;
        node.SetInputs([input]);
    }
}
