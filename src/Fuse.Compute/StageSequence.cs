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
        int count = 0;
        bool changed = false;
        // Release detached resources before an input changes order or owner.
        for (var i = _owned.Count - 1; i >= 0; --i)
        {
            var group = _owned[i];
            if (group.Resource != null && Uses(inputs, group.Resource)) continue;
            group.Dispose();
            _owned.RemoveAt(i);
        }

        for (var i = 0; i < inputs.Length; ++i)
        {
            if (inputs[i] == null) continue;
            IStageBindings binding;
            if (inputs[i] is ComputeStageSource source)
            {
                if (source.Graph == null) continue;
                var resource = source.Resource ??
                    throw new InvalidOperationException("Connect Resource on ComputeStage or use Group (ComputeStage).");
                _direct.Clear();
                _direct.Add(source);
                while (i + 1 < inputs.Length && inputs[i + 1] is ComputeStageSource next &&
                    ReferenceEquals(next.Resource, resource))
                {
                    _direct.Add(next);
                    i++;
                }
                var group = FindGroup(resource);
                if (_groups.IndexOf(group, 0, count) >= 0)
                    throw new InvalidOperationException("Keep direct stages for the same buffer on adjacent pins.");
                group.UpdateSources(resource, CollectionsMarshal.AsSpan(_direct), out binding, out _, out _, out _, out _);
                _direct.Clear();
            }
            else binding = inputs[i] as IStageBindings ??
                throw new NotSupportedException("Expected a stage group or ComputeStage.");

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

    private static bool Uses(ReadOnlySpan<IComputeStageInput> inputs, StructuredBufferStorage resource)
    {
        foreach (var input in inputs)
            if (input is ComputeStageSource { Graph: not null } source && ReferenceEquals(source.Resource, resource))
                return true;
        return false;
    }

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
        _groups.Clear();
        _revisions.Clear();
    }
}
