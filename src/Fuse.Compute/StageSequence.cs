using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Stride.Rendering;

namespace Fuse.compute;

/// <summary>A group or an individual compute stage with its own resource.</summary>
public interface IComputeStageInput { }

// Keep the order of the VL pins at every phase, with one shared resource registry.
// Only implicit groups for direct connections are owned by this sequence.
internal sealed class StageSequence : IStageBindings, IStageRevision, IDisposable
{
    private readonly List<IStageBindings> _groups = new();
    private readonly List<int> _revisions = new();
    private readonly List<StructuredBufferBindings> _owned = new();
    private readonly List<ComputeStageSource> _direct = new();
    private readonly HashSet<StructuredBufferStorage> _seen = new(ReferenceEqualityComparer.Instance);
    private int _revision;
    void IStageRevision.GetRevision(out int revision) => revision = _revision;

    internal static int ReadRevision(IStageBindings group)
    {
        if (group is not IStageRevision versioned) return 0;
        versioned.GetRevision(out var revision);
        return revision;
    }

    internal IStageBindings At(int index) => (uint)index < (uint)_groups.Count ? _groups[index] : null;

    internal IStageBindings Resolve(ReadOnlySpan<IComputeStageInput> inputs)
    {
        ValidateAndDetach(inputs);
        int count = 0;
        bool changed = false;
        for (var i = 0; i < inputs.Length; ++i)
        {
            var input = inputs[i];
            if (IsEmpty(input)) continue;
            IStageBindings binding;
            if (input is ComputeStageSource source)
            {
                var resource = source.Resource;
                _direct.Clear();
                try
                {
                    _direct.Add(source);
                    while (i + 1 < inputs.Length)
                    {
                        var nextInput = inputs[i + 1];
                        if (IsEmpty(nextInput))
                        {
                            i++;
                            continue;
                        }
                        if (nextInput is not ComputeStageSource next || !ReferenceEquals(next.Resource, resource))
                            break;
                        _direct.Add(next);
                        i++;
                    }
                    var group = FindGroup(resource);
                    group.UpdateSources(resource, CollectionsMarshal.AsSpan(_direct), out binding, out _, out _, out _, out _);
                }
                finally
                {
                    _direct.Clear();
                }
            }
            else binding = (IStageBindings)input;

            var revision = ReadRevision(binding);
            if (count == _groups.Count)
            {
                _groups.Add(binding);
                _revisions.Add(revision);
                changed = true;
            }
            else if (!ReferenceEquals(_groups[count], binding) || _revisions[count] != revision)
            {
                _groups[count] = binding;
                _revisions[count] = revision;
                changed = true;
            }
            count++;
        }
        if (_groups.Count > count)
        {
            _groups.RemoveRange(count, _groups.Count - count);
            _revisions.RemoveRange(count, _revisions.Count - count);
            changed = true;
        }
        if (changed) _revision++;
        return count switch { 0 => null, 1 => _groups[0], _ => this };
    }

    // Validate before changing a binding. A failed A/B/A update must not leave the
    // previous A group truncated or silently consume its revision on the next update.
    private void ValidateAndDetach(ReadOnlySpan<IComputeStageInput> inputs)
    {
        try
        {
            StructuredBufferStorage current = null;
            foreach (var input in inputs)
            {
                if (IsEmpty(input)) continue;
                if (input is IStageBindings)
                {
                    current = null;
                    continue;
                }
                if (input is not ComputeStageSource source)
                    throw new NotSupportedException("Expected a stage group or ComputeStage.");
                var resource = source.Resource ??
                    throw new InvalidOperationException("Connect Resource on ComputeStage or use Group (ComputeStage).");
                if (!ReferenceEquals(current, resource) && !_seen.Add(resource))
                    throw new InvalidOperationException("Keep direct stages for the same buffer on adjacent pins.");
                current = resource;
            }

            // Release detached resources before an input changes order or owner.
            for (var i = _owned.Count - 1; i >= 0; --i)
            {
                var group = _owned[i];
                if (group.Resource != null && _seen.Contains(group.Resource)) continue;
                group.Dispose();
                _owned.RemoveAt(i);
            }
        }
        finally
        {
            _seen.Clear();
        }
    }

    private static bool IsEmpty(IComputeStageInput input) =>
        input == null || input is ComputeStageSource { Graph: null };

    private StructuredBufferBindings FindGroup(StructuredBufferStorage resource)
    {
        foreach (var group in _owned)
            if (ReferenceEquals(group.Resource, resource)) return group;
        var created = resource.CreateGroup();
        _owned.Add(created);
        return created;
    }

    public void ProcessMainResource() { foreach (var group in _groups) group.ProcessMainResource(); }
    public void CollectResources(ResourceRegistry registry) { foreach (var group in _groups) group.CollectResources(registry); }
    public void HandleAttributes() { foreach (var group in _groups) group.HandleAttributes(); }
    public void BuildComputeGraph() { foreach (var group in _groups) group.BuildComputeGraph(); }
    public void SetPreGraphRenderer() { foreach (var group in _groups) group.SetPreGraphRenderer(); }
    public void AddDispatchProvider() { foreach (var group in _groups) group.AddDispatchProvider(); }
    public void DrawStage(RenderDrawContext context) { foreach (var group in _groups) group.DrawStage(context); }

    public void Dispose()
    {
        foreach (var group in _owned) group.Dispose();
        _owned.Clear();
        _direct.Clear();
        _seen.Clear();
        _groups.Clear();
        _revisions.Clear();
    }
}
