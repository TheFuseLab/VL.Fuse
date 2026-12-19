using System;
using System.Collections.Generic;
using System.Linq;
using Fuse.compute;
using Fuse.ComputeSystem;
using Stride.Core.Mathematics;
using Stride.Graphics;
using VL.Core;
using VL.Core.Import;
using VL.Model;
using VL.Stride;
using Buffer = Stride.Graphics.Buffer;

[assembly: ImportType(typeof(StructuredBufferStorage), Category = "Fuse.Compute.Experimental")]

namespace Fuse.compute;

/// <summary>Owns one structured GPU buffer. A binding declares the layout before allocation.
/// Only the owner releases the buffer. Its readers borrow the current generation.</summary>
[ProcessNode(Name = "StructuredBufferResource", HasStateOutput = true, FragmentSelection = FragmentSelection.Explicit)]
public sealed class StructuredBufferStorage : IStructuredStageHost, IStructuredDispatchHost, IResourceBinding, IResourceGeneration, IDisposable
{
    private readonly NodeContext _context;
    private readonly Dictionary<string, AbstractShaderNode> _members = new(StringComparer.Ordinal);
    private (string Name, string Type)[] _layout = [];
    private BufferInput<GpuStruct> _input;
    private VertexDeclaration _vertices;
    private Buffer _vertexBuffer;
    private int _viewCount;
    private bool _published;
    private bool _dispatched;
    private int _requested;
    private int _count;
    private int _ticket;
    private bool _preparing;
    private bool _disposed;
    private object _owner;

    [Fragment(Order = 0)]
    public StructuredBufferStorage([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext) =>
        _context = nodeContext;

    // Keep the constructor and Update signatures used by earlier exports.
    public StructuredBufferStorage(NodeContext nodeContext, string name) : this(nodeContext) => Name = name ?? "";

    public string Name { get; private set; } = "";
    internal StructuredBufferBindings CreateGroup() => new(_context);
    internal int ThreadGroupSize { get; private set; } = DispatchPlan.LinearThreads;
    void IStructuredDispatchHost.GetThreadGroupSize(out Int3 threadGroupSize) =>
        threadGroupSize = new Int3(ThreadGroupSize, 1, 1);

    public long Generation { get; private set; }
    public int Stride => (_input?.Type as DynamicStruct<GpuStruct>)?.Stride ?? 0;

    public void Update(out Buffer buffer, out int stride,
        int elementCount = 1000, int threadGroupSize = DispatchPlan.LinearThreads) =>
        Update(Name, out buffer, out stride, elementCount, threadGroupSize);

    [Fragment(Order = 1)]
    public void Update([Pin(Visibility = PinVisibility.Optional)] string name,
        out Buffer buffer, [Pin(Visibility = PinVisibility.Optional)] out int stride,
        int elementCount = 1000, int threadGroupSize = DispatchPlan.LinearThreads)
    {
        if (threadGroupSize is < 1 or > 1024)
            throw new ArgumentOutOfRangeException(nameof(threadGroupSize), "Expected 1 to 1024 threads.");
        Update(elementCount);
        ThreadGroupSize = threadGroupSize;
        // Layout is committed downstream by ComputeSystem. Expose the last committed view.
        buffer = _input?.BufferValue;
        stride = Stride;
        name ??= "";
        if (Name == name) return;
        if (buffer is { IsDisposed: false }) buffer.Name = name;
        Name = name;
    }

    public void Update(int elementCount)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentOutOfRangeException.ThrowIfNegative(elementCount);
        _requested = elementCount;
    }

    // One binding owns the complete field declaration cycle. Two independent runtimes
    // must not continuously replace one another's layout on the same storage.
    internal void Acquire(object owner)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_owner != null && !ReferenceEquals(_owner, owner))
            throw new InvalidOperationException("This structured buffer already has a binding.");
        _owner = owner;
    }

    internal void Release(object owner)
    {
        if (ReferenceEquals(_owner, owner)) _owner = null;
    }

    public void NextTicket(out int ticket) => ticket = ++_ticket;
    public void GetSize(out Int3 size) => size = new Int3(_requested, 1, 1);

    public void Prepare()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _members.Clear();
        _preparing = true;
    }

    public void DeclareField(IAttribute attribute)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!_preparing) throw new InvalidOperationException("Prepare the buffer before declaring its fields.");
        ArgumentNullException.ThrowIfNull(attribute);
        if (attribute.IsOverridden) return;
        var member = attribute.ShaderNode;
        if (attribute is not IStructuredField { ArrayCount: 0 } ||
            attribute.AttributeType != AttributeType.StructuredBuffer ||
            member is not (ShaderNode<float> or ShaderNode<Vector2> or ShaderNode<Vector3> or ShaderNode<Vector4>
                or ShaderNode<int> or ShaderNode<uint> or ShaderNode<Int2> or ShaderNode<Int3> or ShaderNode<Int4>
                or ShaderNode<Color4>))
            throw new NotSupportedException($"Unsupported structured field '{attribute.Name}'. Expected 32-bit scalars or vectors.");
        if (string.IsNullOrWhiteSpace(attribute.Name))
            throw new ArgumentException("A structured field needs a name.", nameof(attribute));
        if (!_members.TryAdd(attribute.Name, member) && _members[attribute.Name].TypeName() != member.TypeName())
            throw new InvalidOperationException($"Conflicting declarations for '{attribute.Name}'.");
    }

    public void Finish()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!_preparing) throw new InvalidOperationException("Prepare the buffer before finishing its layout.");
        _preparing = false;
        if (_members.Count == 0 && _requested > 0)
            throw new InvalidOperationException("A nonempty structured buffer needs at least one field.");

        var layout = _members.Select(pair => (pair.Key, pair.Value.TypeName())).ToArray();
        if (_count == _requested && _layout.SequenceEqual(layout) &&
            (_count == 0 || _input?.BufferValue is { IsDisposed: false })) return;

        // Build the replacement first. A failed allocation leaves all existing readers valid.
        BufferInput<GpuStruct> replacement = null;
        if (layout.Length != 0)
        {
            var contexts = new NodeSubContextFactory(_context);
            var type = new DynamicStruct<GpuStruct>(contexts.NextSubContext(), _members.Values,
                "StructuredData", new GpuStruct());
            var bytes = checked(_requested * type.Stride);
            replacement = new BufferInput<GpuStruct>(contexts.NextSubContext(),
                new BufferTypeTracker<GpuStruct>(type, BufferType.RW), type);
            if (bytes != 0)
            {
                using var handle = _context.AppHost.Services.GetGameHandle();
                var buffer = Buffer.New(handle.Resource.GraphicsDevice, bytes, type.Stride,
                    BufferFlags.StructuredBuffer | BufferFlags.UnorderedAccess | BufferFlags.ShaderResource);
                try
                {
                    if (!string.IsNullOrWhiteSpace(Name)) buffer.Name = Name;
                    replacement.Value = buffer;
                    replacement.BufferType = BufferType.RW;
                }
                catch
                {
                    buffer.Dispose();
                    throw;
                }
            }
        }

        var previous = _input;
        _input = replacement;
        _dispatched = false;
        _vertices = null;
        ReleaseVertexBuffer();
        _layout = layout;
        _count = _requested;
        Generation++;
        previous?.BufferValue?.Dispose();
    }

    // Build from the committed field order, never from a pending declaration cycle.
    internal VertexDeclaration GetVertexDeclaration()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_input == null) return null;
        if (_vertices != null) return _vertices;
        var fields = _input.Type.Ins.Select(field =>
            new VertexElement(field.Name.ToUpperInvariant(), TypeHelpers.GetPixelFormat(field))).ToArray();
        var declaration = new VertexDeclaration(fields);
        if (declaration.VertexStride != Stride)
            throw new InvalidOperationException("The vertex declaration must match the structured record stride.");
        return _vertices = declaration;
    }

    internal void AttachView() => _viewCount++;

    internal void DetachView()
    {
        if (--_viewCount == 0) ReleaseVertexBuffer();
    }

    private void ReleaseVertexBuffer()
    {
        _vertexBuffer?.Dispose();
        _vertexBuffer = null;
        _published = false;
    }

    internal bool TryGetDirectBuffer(ComputeRuntime runtime, out BufferInput<GpuStruct> input, out int count)
    {
        input = null;
        count = 0;
        if (_disposed || _owner is not StructuredBufferBindings group ||
            _count == 0 || _count != _requested || _input?.BufferValue is not { IsDisposed: false } ||
            (!_dispatched && (!runtime.Enabled || !group.Enabled))) return false;
        input = _input;
        count = _count;
        return true;
    }

    internal bool TryGetRenderBuffer(ComputeRuntime runtime, out Buffer buffer)
    {
        buffer = null;
        if (_disposed || _owner is not StructuredBufferBindings group ||
            _count == 0 || _count != _requested || _input?.BufferValue is not { IsDisposed: false } current)
            return false;
        if (!_published && (!group.Enabled || runtime is { Enabled: false })) return false;
        // D3D11 rejects a buffer combining StructuredBuffer and VertexBuffer.
        // Every entity drawing this allocation shares one GPU-only copy.
        _vertexBuffer ??= Buffer.New(current.GraphicsDevice, current.SizeInBytes, BufferFlags.VertexBuffer);
        // Without an ordering link the renderer may update before the group.
        // Wait for the first successful copy before exposing the new allocation.
        if (!_published && runtime == null) return false;
        buffer = _vertexBuffer;
        return true;
    }

    internal void PublishVertices(CommandList commands)
    {
        _dispatched = true;
        if (_vertexBuffer == null) return;
        commands.Copy(_input.BufferValue, _vertexBuffer);
        _published = true;
    }

    public void GetBuffer(out BufferInput<GpuStruct> buffer, out int count)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        buffer = _input;
        count = _count;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        ReleaseVertexBuffer();
        _input?.BufferValue?.Dispose();
        _input = null;
        _vertices = null;
        _members.Clear();
        _owner = null;
    }
}
