using System;
using Fuse.compute;
using Stride.Graphics;
using VL.Core;
using VL.Core.Import;
using Buffer = Stride.Graphics.Buffer;

[assembly: ImportType(typeof(DispatchConsume), Category = "Fuse.Compute.Experimental")]

namespace Fuse.compute;

/// <summary>Take at most Amount indices from an existing append buffer. The producer owns its counter.</summary>
[ProcessNode]
public sealed class DispatchConsume
{
    public void Update(ComputeStageSource source, Buffer appendBuffer, int amount, out ComputeStageSource output) =>
        output = appendBuffer == null ? default : source.OnConsume(appendBuffer, amount);
}

/// <summary>Scope UAV resets to the producer, including when VL supplies the index graph.</summary>
internal sealed class IndexCounters
{
    private readonly IBufferInputIdentity[] _inputs;
    private readonly (Buffer Buffer, int Offset)[] _saved;
    private int _count;

    internal IndexCounters(params IBufferInputIdentity[] inputs)
    {
        _inputs = inputs;
        _saved = new (Buffer, int)[inputs.Length];
    }

    // BufferIn can change its handle between draws. Capture each live handle at draw time.
    internal void Preserve()
    {
        foreach (var input in _inputs)
        {
            var buffer = input.BufferValue;
            if (buffer == null || buffer.IsDisposed || !buffer.Flags.HasFlag(BufferFlags.StructuredAppendBuffer) ||
                buffer.InitialCounterOffset == -1) continue;
            _saved[_count++] = (buffer, buffer.InitialCounterOffset);
            buffer.InitialCounterOffset = -1;
        }
    }

    internal void Restore()
    {
        while (_count > 0)
        {
            var (buffer, offset) = _saved[--_count];
            _saved[_count] = default;
            if (!buffer.IsDisposed) buffer.InitialCounterOffset = offset;
        }
    }
}

/// <summary>One counter snapshot per consumer. Only the snapshot belongs to this kernel.</summary>
internal sealed class ConsumeBinding : IDisposable
{
    private Buffer _counter;
    internal readonly BufferInput<int> Indices;
    internal readonly BufferInput<int> Available;
    internal readonly ValueInput<int> Limit;

    internal ConsumeBinding(NodeSubContextFactory context)
    {
        Indices = new BufferInput<int>(context.NextSubContext(), new BufferTypeTracker<int>(null), null);
        Available = new BufferInput<int>(context.NextSubContext(), new BufferTypeTracker<int>(null), null);
        Limit = new ValueInput<int>(context.NextSubContext(), "ConsumeLimit");
    }

    internal void Bind(GraphicsDevice device, Buffer appendBuffer)
    {
        Indices.Value = appendBuffer;
        Indices.BufferType = BufferType.Consume;
        // CopyCount needs an argument buffer on the tested D3D11 path. The shader
        // reads the snapshot through a separate structured view of the same size.
        _counter = Buffer.New(device, 4 * sizeof(int), BufferFlags.ArgumentBuffer);
        Available.Value = Buffer.New(device, 4 * sizeof(int), sizeof(int),
            BufferFlags.StructuredBuffer | BufferFlags.ShaderResource);
        Available.BufferType = BufferType.Normal;
    }

    internal void Snapshot(CommandList commands, int limit)
    {
        Limit.Value = limit;
        // A previous emitter may have consumed part of the list in this same frame.
        commands.CopyCount(Indices.BufferValue, _counter, 0);
        commands.Copy(_counter, Available.BufferValue);
    }

    public void Dispose()
    {
        _counter?.Dispose();
        _counter = null;
        Available.BufferValue?.Dispose();
        Available.Value = null;
        Indices.Value = null;
    }
}
