using System;
using Stride.Core.Mathematics;

namespace Fuse.compute;

/// <summary>Regular affine grid with X as the fastest varying axis.</summary>
public sealed class GridSpace3D
{
    public Int3 Resolution { get; }
    public int Count { get; }
    public Matrix Transform { get; }
    public Matrix Inverse { get; }
    public bool FlipY { get; }

    /// <summary>Axis-aligned enclosure of the transformed unit cube, including reflection and shear.</summary>
    public BoundingBox WorldBounds
    {
        get
        {
            var m = Transform;
            var half = .5f * new Vector3(
                MathF.Abs(m.M11) + MathF.Abs(m.M21) + MathF.Abs(m.M31),
                MathF.Abs(m.M12) + MathF.Abs(m.M22) + MathF.Abs(m.M32),
                MathF.Abs(m.M13) + MathF.Abs(m.M23) + MathF.Abs(m.M33));
            return new BoundingBox(m.TranslationVector - half, m.TranslationVector + half);
        }
    }

    internal bool Matches(Int3 resolution, Matrix transform, bool flipY)
    {
        if (Resolution != resolution || FlipY != flipY) return false;
        // Stride Matrix.Equals tolerates small changes that can cross a cell boundary.
        var current = Transform;
        for (int i = 0; i < 16; ++i)
            if (current[i] != transform[i]) return false;
        return true;
    }

    private static bool Positive(Int3 size) => size.X > 0 && size.Y > 0 && size.Z > 0;

    internal static int CountCells(Int3 resolution)
    {
        if (!Positive(resolution))
            throw new ArgumentOutOfRangeException(nameof(resolution));
        return checked(resolution.X * resolution.Y * resolution.Z);
    }

    public GridSpace3D(Int3 resolution, Matrix transform, bool flipY = false)
        : this(resolution, transform, flipY, CountCells(resolution), InvertAffine(transform) ??
            throw new ArgumentException("Expected a finite, invertible affine grid transform.", nameof(transform)))
    {
    }

    internal static GridSpace3D FromProvider(Int3 resolution, Matrix transform, bool flipY, int count)
    {
        // VL stores the product as a signed Int32. A wrapped product can still be positive.
        var plane = (long)resolution.X * resolution.Y;
        if (!Positive(resolution) || plane > int.MaxValue || plane * resolution.Z != count)
            return null;
        return InvertAffine(transform) is Matrix inverse
            ? new GridSpace3D(resolution, transform, flipY, count, inverse)
            : null;
    }

    private GridSpace3D(Int3 resolution, Matrix transform, bool flipY, int count, Matrix inverse)
    {
        Count = count;
        Resolution = resolution;
        Inverse = inverse;
        Transform = transform;
        FlipY = flipY;
    }

    private static Matrix? InvertAffine(Matrix transform)
    {
        if (transform.M14 != 0 || transform.M24 != 0 || transform.M34 != 0 || transform.M44 != 1 || !Finite(transform))
            return null;
        var inverse = Matrix.Invert(transform);
        return inverse.M44 != 0 && Finite(inverse) ? inverse : null;
    }

    private static bool Finite(Matrix m)
    {
        for (int i = 0; i < 16; ++i)
            if (!float.IsFinite(m[i])) return false;
        return true;
    }

    public int CellToId(Int3 cell)
    {
        if ((uint)cell.X >= Resolution.X || (uint)cell.Y >= Resolution.Y || (uint)cell.Z >= Resolution.Z)
            throw new ArgumentOutOfRangeException(nameof(cell));
        return cell.X + Resolution.X * (cell.Y + Resolution.Y * cell.Z);
    }

    public Int3 IdToCell(int id)
    {
        if ((uint)id >= Count) throw new ArgumentOutOfRangeException(nameof(id));
        var row = id / Resolution.X;
        return new Int3(id % Resolution.X, row % Resolution.Y, row / Resolution.Y);
    }

    public Vector3 CellToUVW(Int3 cell)
    {
        CellToId(cell);
        return new Vector3((cell.X + .5f) / Resolution.X,
            (cell.Y + .5f) / Resolution.Y, (cell.Z + .5f) / Resolution.Z);
    }

    public Vector3 CellCenter(Int3 cell) => UVWToPosition(CellToUVW(cell));
    public Vector3 IdToPosition(int id) => CellCenter(IdToCell(id));

    public Vector3 UVWToPosition(Vector3 uvw) => UVWToPosition(uvw, new Vector3(.5f));

    /// <summary>Blend offsets the center along the local axes after the grid's Y reflection.</summary>
    public Vector3 UVWToPosition(Vector3 uvw, Vector3 blend)
    {
        var local = uvw - new Vector3(.5f);
        if (FlipY) local.Y = -local.Y;
        local += (blend - new Vector3(.5f)) / new Vector3(Resolution.X, Resolution.Y, Resolution.Z);
        return Vector3.TransformCoordinate(local, Transform);
    }

    public Vector3 PositionToUVW(Vector3 position)
    {
        var local = Vector3.TransformCoordinate(position, Inverse);
        if (FlipY) local.Y = -local.Y;
        return local + new Vector3(.5f);
    }

    public bool TryGetCell(Vector3 position, out Int3 cell) => TryUVWToCell(PositionToUVW(position), out cell);

    public bool TryUVWToCell(Vector3 uvw, out Int3 cell)
    {
        if (!(uvw.X >= 0 && uvw.X < 1 && uvw.Y >= 0 && uvw.Y < 1 && uvw.Z >= 0 && uvw.Z < 1))
        {
            cell = default;
            return false;
        }
        cell = new Int3((int)(uvw.X * Resolution.X), (int)(uvw.Y * Resolution.Y), (int)(uvw.Z * Resolution.Z));
        return true;
    }
}
