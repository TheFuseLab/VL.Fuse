using System;
using Stride.Core.Mathematics;
using VL.Core;

namespace Fuse.compute;

/// <summary>Logical work and physical thread groups for one structured buffer.</summary>
public readonly record struct DispatchPlan
{
    public const int LinearThreads = 256;
    internal const int MaxGroups = 65535;
    public Int3 Extent { get; }
    public Int3 Threads { get; }
    public Int3 Groups { get; }
    public int Offset { get; }
    public int Stride { get; }
    public bool IsGrid { get; }
    public bool IsEmpty => Groups.X == 0;

    private DispatchPlan(Int3 extent, Int3 threads, int offset, int stride, bool grid)
    {
        Extent = extent;
        Threads = threads;
        Offset = offset;
        Stride = stride;
        IsGrid = grid;
        if (grid)
        {
            Groups = new Int3(Divide(extent.X, threads.X), Divide(extent.Y, threads.Y), Divide(extent.Z, threads.Z));
            if (Groups.X > MaxGroups || Groups.Y > MaxGroups || Groups.Z > MaxGroups)
                throw new ArgumentOutOfRangeException(nameof(extent), "At most 65535 groups per axis are supported.");
        }
        else
        {
            // Fixed pitch also works when a GPU selection or live offset changes the number of rows.
            int groups = Divide(extent.X, threads.X);
            Groups = new Int3(System.Math.Min(groups, MaxGroups), System.Math.Max(1, Divide(groups, MaxGroups)), 1);
        }

        static int Divide(int count, int size) => count == 0 ? 0 : 1 + (count - 1) / size;
    }

    // Run before the region and its shaders so that raw DispatchThreadIdX, global indices,
    // append operations and field reads see the same logical lane. The padded tail can exceed int.MaxValue.
    internal ShaderNode<GpuVoid> Prepare(NodeSubContextFactory contexts, ShaderNode<GpuVoid> graph, int capacity)
    {
        int pitch = MaxGroups * Threads.X;
        if (IsGrid || capacity <= pitch) return graph;
        return new Group(contexts.NextSubContext(), [new LinearLane(contexts.NextSubContext(), pitch, capacity), graph]);
    }

    private sealed class LinearLane(NodeContext context, int pitch, int capacity) : ShaderNode<GpuVoid>(context, "linearLane")
    {
        protected override string SourceTemplate() => $$"""
            streams.DispatchThreadId.x += streams.DispatchThreadId.y * (uint){{pitch}};
            streams.DispatchThreadId.y = 0;
            if (streams.DispatchThreadId.x >= (uint){{capacity}}) return;
            """;
    }

    public static DispatchPlan Linear(int capacity, int offset = 0, int stride = 1)
        => Linear(capacity, offset, stride, LinearThreads);

    internal static DispatchPlan Linear(int capacity, int offset, int stride, int threads, int limit = int.MaxValue)
    {
        if (threads is < 1 or > 1024) throw new ArgumentOutOfRangeException(nameof(threads));
        ArgumentOutOfRangeException.ThrowIfNegative(capacity);
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(stride);
        ArgumentOutOfRangeException.ThrowIfNegative(limit);
        int slots = offset >= capacity ? 0 : 1 + (capacity - 1 - offset) / stride;
        slots = System.Math.Min(slots, limit);
        return new DispatchPlan(new Int3(slots, 1, 1), new Int3(threads, 1, 1), offset, stride, false);
    }

    public static DispatchPlan Grid(int capacity, Int3 resolution)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(capacity);
        if (GridSpace3D.CountCells(resolution) > capacity)
            throw new ArgumentOutOfRangeException(nameof(resolution), "The grid must fit the structured buffer.");
        return new DispatchPlan(resolution, resolution.Z == 1 ? new Int3(16, 16, 1) : new Int3(8, 8, 4), 0, 1, true);
    }
}
