using System;
using Fuse.compute;
using Stride.Core.Mathematics;
using VL.Core;
using VL.Core.Import;
using VL.Model;

[assembly: ImportType(typeof(DispatchBoundary), Category = "Fuse.Compute.Experimental")]
[assembly: ImportType(typeof(DispatchFluidBoundary2D), Category = "Fuse.Compute.Experimental")]

namespace Fuse.compute;

/// <summary>Visit a one-cell boundary once, reading the nearest interior cell.</summary>
[ProcessNode]
public sealed class DispatchBoundary
{
    public void Update(ComputeStageSource source, Int3 resolution, out ComputeStageSource output) =>
        output = source.OnBoundary(resolution);
}

/// <summary>Visit the bound texture's perimeter. Read one axial neighbour with the Fluid2D corner order.</summary>
[ProcessNode(Name = "DispatchBoundary (Fluid2D)", FragmentSelection = FragmentSelection.Explicit)]
public sealed class DispatchFluidBoundary2D
{
    [Fragment(Order = 0)]
    public DispatchFluidBoundary2D([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext) { }

    public DispatchFluidBoundary2D() { }

    // Keep the entry point used by existing exports.
    public void Update(ComputeStageSource source, out ComputeStageSource output) =>
        Update(source, out output, true);

    [Fragment(Order = 1)]
    public void Update(ComputeStageSource source, out ComputeStageSource output, bool enabled = true) =>
        output = enabled ? source.OnFluidBoundary2D() : source;

    internal sealed class ReadCell : ShaderNode<Int3>
    {
        private readonly Int3 _size;

        public ReadCell(NodeContext context, ShaderNode<Int3> write, Int3 size) : base(context, "fluidNeighbour")
        {
            _size = size;
            SetInputs([write]);
        }

        protected override string SourceTemplate()
        {
            // HandleBoundaries replaces the entire offset at each match, including at corners.
            var cell = Ins[0].ID;
            return $$"""
                int3 {{ID}} = {{cell}} + int3(1, 0, 0);
                if ({{cell}}.y == 0) {{ID}} = {{cell}} + int3(0, 1, 0);
                if ({{cell}}.x == {{_size.X - 1}}) {{ID}} = {{cell}} - int3(1, 0, 0);
                if ({{cell}}.y == {{_size.Y - 1}}) {{ID}} = {{cell}} - int3(0, 1, 0);
                """;
        }
    }
}

/// <summary>Boundary of an X-fastest grid. Z = 1 denotes a plane.</summary>
public readonly record struct GridBoundary
{
    public Int3 Resolution { get; }
    public int CellCount { get; }
    public int Count { get; }
    private int Plane => Resolution.X * Resolution.Y;
    private int Caps => Resolution.Z == 1 ? 0 : 2 * Plane;
    private int Ring => 2 * (Resolution.X + Resolution.Y - 2);

    public GridBoundary(Int3 resolution)
    {
        if (resolution.X < 3 || resolution.Y < 3 || resolution.Z < 1 || resolution.Z == 2)
            throw new ArgumentOutOfRangeException(nameof(resolution), "Each active axis needs two sides and an interior.");
        Resolution = resolution;
        CellCount = GridSpace3D.CountCells(resolution);
        Count = Caps + (resolution.Z == 1 ? 1 : resolution.Z - 2) * Ring;
    }

    public (Int3 Read, Int3 Write) Cells(int slot)
    {
        if ((uint)slot >= Count) throw new ArgumentOutOfRangeException(nameof(slot));
        var (w, h, d) = (Resolution.X, Resolution.Y, Resolution.Z);
        Int3 write;
        if (slot < Caps)
            write = new Int3(slot % w, slot % Plane / w, slot < Plane ? 0 : d - 1);
        else
        {
            // Complete first and last rows own the corners. The columns exclude both endpoints.
            var perimeter = (slot - Caps) % Ring;
            var z = d == 1 ? 0 : 1 + (slot - Caps) / Ring;
            write = perimeter < 2 * w
                ? new Int3(perimeter % w, perimeter < w ? 0 : h - 1, z)
                : new Int3(perimeter < 2 * w + h - 2 ? 0 : w - 1, 1 + (perimeter - 2 * w) % (h - 2), z);
        }
        var read = new Int3(System.Math.Clamp(write.X, 1, w - 2), System.Math.Clamp(write.Y, 1, h - 2),
            d == 1 ? 0 : System.Math.Clamp(write.Z, 1, d - 2));
        return (read, write);
    }

    internal DispatchPlan Resolve(int capacity)
    {
        if (CellCount > capacity || Count == 0)
            throw new ArgumentOutOfRangeException(nameof(capacity), "The complete grid must fit the structured buffer.");
        return DispatchPlan.Linear(Count);
    }

    internal sealed class WriteCell(NodeContext context, GridBoundary boundary)
        : ShaderNode<Int3>(context, "boundaryCell")
    {
        protected override string SourceTemplate()
        {
            var size = boundary.Resolution;
            var w = size.X;
            var h = size.Y;
            var z = size.Z == 1 ? "0" : $"1 + (slot - {boundary.Caps}) / {boundary.Ring}";
            var caps = size.Z == 1 ? "" : $$"""
                if (slot < {{boundary.Caps}})
                    {{ID}} = int3(slot % {{w}}, (slot % {{boundary.Plane}}) / {{w}}, slot < {{boundary.Plane}} ? 0 : {{size.Z - 1}});
                else
                """;
            return $$"""
                if (streams.DispatchThreadId.x >= {{boundary.Count}}) return;
                int3 {{ID}};
                {
                    int slot = (int)streams.DispatchThreadId.x;
                    {{caps}}
                    {
                        int edgeSlot = (slot - {{boundary.Caps}}) % {{boundary.Ring}};
                        int layer = {{z}};
                        if (edgeSlot < {{2 * w}})
                            {{ID}} = int3(edgeSlot % {{w}}, edgeSlot < {{w}} ? 0 : {{h - 1}}, layer);
                        else
                            {{ID}} = int3(edgeSlot < {{2 * w + h - 2}} ? 0 : {{w - 1}}, 1 + (edgeSlot - {{2 * w}}) % {{h - 2}}, layer);
                    }
                }
                """;
        }
    }

    internal sealed class ReadCell : ShaderNode<Int3>
    {
        private readonly Int3 _size;

        public ReadCell(NodeContext context, WriteCell write, Int3 size) : base(context, "interiorCell")
        {
            _size = size;
            SetInputs([write]);
        }

        protected override string SourceTemplate()
        {
            var z = _size.Z == 1 ? 0 : 1;
            return $"int3 {ID} = clamp({Ins[0].ID}, int3(1, 1, {z}), int3({_size.X - 2}, {_size.Y - 2}, {_size.Z - 1 - z}));";
        }
    }

    internal sealed class Address : ShaderNode<int>
    {
        private readonly Int3 _size;

        public Address(NodeContext context, ShaderNode<Int3> cell, Int3 size) : base(context, "gridAddress")
        {
            _size = size;
            SetInputs([cell]);
        }

        protected override string SourceTemplate() => $"int {ID} = {GridEncode.Linear(Ins[0].ID, _size)};";
    }
}
