using System;

namespace Fuse.compute;

/// <summary>One producer binding, any number of readers in the same execution.</summary>
internal sealed class SelectionLifetime
{
    private object _owner;
    private object _resource;
    private int _capacity;
    private long _generation;
    private long? _published;

    public long Version { get; private set; }
    public bool Ready => _published == ComputeExecution.Current;
    public bool Owns(object owner) => _owner != null && ReferenceEquals(_owner, owner);

    public bool Matches(object resource, int capacity, long generation) =>
        resource != null && ReferenceEquals(resource, _resource) && _capacity == capacity && _generation == generation;

    public bool CanRead(long version, object resource, int capacity, long generation) =>
        Ready && Version == version && Matches(resource, capacity, generation);

    // Check ownership before touching either publication state or GPU allocations.
    public void Bind(object owner, object resource, int capacity, long generation)
    {
        ArgumentNullException.ThrowIfNull(owner);
        if (_owner != null && !Owns(owner))
            throw new InvalidOperationException("SelectIndices already has a producer. Share its indices or create a separate SelectIndices node.");
        ArgumentOutOfRangeException.ThrowIfNegative(capacity);
        if (capacity > 0) ArgumentNullException.ThrowIfNull(resource);
        _owner = owner;
        _resource = capacity == 0 ? null : resource;
        _capacity = capacity;
        _generation = generation;
        Version++;
        Invalidate();
    }

    public void Invalidate() => _published = null;

    public void Publish(object owner)
    {
        if (!Owns(owner) || _resource == null)
            throw new InvalidOperationException("Only a bound selection producer can publish indices.");
        _published = ComputeExecution.Current;
    }

    public bool Release(object owner)
    {
        if (!Owns(owner)) return false;
        Clear();
        return true;
    }

    public void Clear()
    {
        Invalidate();
        _owner = _resource = null;
        _capacity = 0;
        Version++;
    }
}
