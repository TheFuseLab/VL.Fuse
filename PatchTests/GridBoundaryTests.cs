using System;
using System.Collections.Generic;
using System.Threading;
using Fuse;
using Fuse.compute;
using Fuse.Core.Base;
using NUnit.Framework;
using Stride.Core.Mathematics;
using VL.App.ConsoleHost;
using VL.Core;

namespace PatchTests;

[TestFixture]
[Apartment(ApartmentState.STA)]
public class GridBoundaryTests
{
    [Test]
    public void ProviderReusesOnlyTheCurrentConfiguredGrid()
    {
        var provider = new GridProvider();
        var size = new Int3(8, 15, 10);
        var transform = Matrix.Translation(3, -1, 2);
        provider.Update(size, transform, false, true, 1200, out var first, out var box, out var valid);
        Assert.That(valid, Is.True);
        Assert.That(first.Count, Is.EqualTo(1200));
        Assert.That(box.Minimum, Is.EqualTo(new Vector3(2.5f, -1.5f, 1.5f)));
        provider.Update(size, transform, false, true, 1200, out var same, out _, out _);
        Assert.That(same, Is.SameAs(first));
        provider.Update(size, transform, true, true, 1200, out var flipped, out var unchanged, out _);
        Assert.That(flipped.FlipY, Is.True);
        Assert.That(unchanged, Is.EqualTo(box));
        provider.Update(size, Matrix.Identity, true, true, 1200, out var moved, out _, out _);
        Assert.That(moved.Transform, Is.EqualTo(Matrix.Identity));
        var tinyMove = Matrix.Translation(5e-7f, 0, 0);
        provider.Update(size, tinyMove, true, true, 1200, out var nudged, out _, out _);
        Assert.That(nudged.Transform.M41, Is.EqualTo(tinyMove.M41));
        Assert.That(nudged, Is.Not.SameAs(moved));
        provider.Update(new Int3(10, 15, 8), tinyMove, true, true, 1200, out var resized, out _, out _);
        Assert.That(resized.Resolution, Is.EqualTo(new Int3(10, 15, 8)));
        provider.Update(resized.Resolution, tinyMove, true, true, 1199, out var stale, out _, out _);
        Assert.That(stale, Is.Null);
        provider.Update(new Int3(257, 257, 255), Matrix.Identity, false, true, 16842495, out var large, out _, out _);
        Assert.That(large.Count, Is.EqualTo(16842495));
    }

    [Test]
    public void ProviderDropsStaleStateWhenInputsAreInvalid()
    {
        var provider = new GridProvider();
        var unit = new Int3(1, 1, 1);
        var projective = Matrix.Identity;
        projective.M14 = 1;
        Reject(unit, Matrix.Identity, false, 0);
        Reject(unit, Matrix.Identity, false, 1);
        Reject(new Int3(2, 0, 3), Matrix.Identity, true, 0);
        Reject(new Int3(-2, -2, 1), Matrix.Identity, true, 4);
        Reject(new Int3(65537, 65536, 1), Matrix.Identity, true, 65536);
        Reject(new Int3(65536, 1, 65537), Matrix.Identity, true, 65536);
        Reject(unit, Matrix.Scaling(1, 0, 1), true, 1);
        Reject(unit, projective, true, 1);
        Reject(unit, Matrix.Translation(float.NaN, 0, 0), true, 1);

        void Reject(Int3 resolution, Matrix transform, bool set, int count)
        {
            provider.Update(unit, Matrix.Identity, false, true, 1, out _, out _, out var configured);
            Assert.That(configured, Is.True);
            provider.Update(resolution, transform, false, set, count, out var grid, out var bounds, out var valid);
            Assert.That(grid, Is.Null);
            Assert.That(valid, Is.False);
            Assert.That(bounds, Is.EqualTo(default(BoundingBox)));
        }
    }

    [Test]
    public void ProviderFeedsLookupAndClearsAllPinsOnDisconnect()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var lookup = new GridLookup(NodeContext.CurrentRoot);
        var position = new ConstantValue<Vector3>(Vector3.Zero);
        var provider = new GridProvider();
        var size = new Int3(8, 15, 10);
        provider.Update(size, Matrix.Identity, false, true, 1200, out var first, out _, out _);
        lookup.Update(first, position, out var uvw, out var cell, out var inside);
        Assert.That(cell, Is.Not.Null);
        provider.Update(new Int3(3, 5, 7), Matrix.Translation(1, 2, 3), true, true, 105, out var moved, out _, out _);
        lookup.Update(moved, position, out var updated, out var current, out var guard);
        Assert.That(updated, Is.SameAs(uvw));
        Assert.That(current, Is.SameAs(cell));
        Assert.That(guard, Is.SameAs(inside));
        Assert.That(((ValueInput<Int3>)current.Ins[1]).Value, Is.EqualTo(moved.Resolution));
        provider.Update(new Int3(1, 1, 1), Matrix.Identity, false, false, 0, out var empty, out _, out _);
        lookup.Update(empty, position, out var noUvw, out var noCell, out var noGuard);
        Assert.That(noUvw, Is.Null);
        Assert.That(noCell, Is.Null);
        Assert.That(noGuard, Is.Null);
    }

    [Test]
    public void LegacyBoxUsesSignedScaleAndWorldBoundsEncloseAllCorners()
    {
        var m = Matrix.Scaling(-3, 5, 7) * Matrix.RotationZ(.52f) * Matrix.Translation(3, -1, 2);
        m.M31 = .75f;
        new GridBox().Update(m, out var box, out var center, out var size);
        Assert.That(center, Is.EqualTo(new Vector3(3, -1, 2)));
        Assert.That(size, Is.EqualTo(new Vector3(m.M11, m.M22, m.M33)));
        Assert.That(box.Minimum.X, Is.GreaterThan(box.Maximum.X));
        var world = new GridSpace3D(new Int3(3, 5, 7), m, true).WorldBounds;
        var lo = new Vector3(float.PositiveInfinity);
        var hi = new Vector3(float.NegativeInfinity);
        for (int i = 0; i < 8; i++)
        {
            var corner = new Vector3(i & 1, (i >> 1) & 1, (i >> 2) & 1) - new Vector3(.5f);
            var point = Vector3.TransformCoordinate(corner, m);
            lo = Vector3.Min(lo, point);
            hi = Vector3.Max(hi, point);
        }
        Assert.That(Vector3.Distance(world.Minimum, lo), Is.LessThan(1e-5f));
        Assert.That(Vector3.Distance(world.Maximum, hi), Is.LessThan(1e-5f));
    }

    [TestCase(PickTwoXYZ.XY, 8, 15)]
    [TestCase(PickTwoXYZ.XZ, 8, 10)]
    [TestCase(PickTwoXYZ.ZY, 10, 15)]
    [TestCase((PickTwoXYZ)(-1), 10, 15)]
    [TestCase((PickTwoXYZ)3, 8, 15)]
    [TestCase((PickTwoXYZ)4, 8, 10)]
    public void PlaneBoundsPreserveVlAxisOrder(PickTwoXYZ orientation, int x, int y)
    {
        new GridPlane().Update(new Int3(8, 15, 10), orientation, out var output);
        Assert.That(output, Is.EqualTo(new Int2(x, y)));
    }

    [TestCase(3, 3, 1)]
    [TestCase(3, 3, 3)]
    [TestCase(4, 17, 1)]
    [TestCase(17, 19, 1)]
    [TestCase(17, 19, 5)]
    [TestCase(3, 5, 11)]
    [TestCase(66, 64, 1)]
    [TestCase(66, 65, 1)]
    public void OneWriterPerBoundaryCellAndNoReadsFromTheBoundary(int w, int h, int d)
    {
        var size = new Int3(w, h, d);
        var grid = new GridSpace3D(size, Matrix.Identity);
        var boundary = new GridBoundary(size);
        var plan = boundary.Resolve(grid.Count + 13);
        var expected = new HashSet<Int3>();
        for (int id = 0; id < grid.Count; id++)
        {
            var c = grid.IdToCell(id);
            if (c.X == 0 || c.X == w - 1 || c.Y == 0 || c.Y == h - 1 || d > 1 && (c.Z == 0 || c.Z == d - 1))
                expected.Add(c);
        }
        Assert.That(plan.Groups.X, Is.EqualTo((expected.Count + 255) / 256));
        Assert.That(plan.Extent.X, Is.EqualTo(expected.Count));
        var seen = new HashSet<Int3>();
        for (int slot = 0; slot < boundary.Count; slot++)
        {
            var (read, write) = boundary.Cells(slot);
            Assert.That(seen.Add(write), Is.True);
            Assert.That(expected.Contains(read), Is.False);
            Assert.That(read.X, Is.EqualTo(Math.Clamp(write.X, 1, w - 2)));
            Assert.That(read.Y, Is.EqualTo(Math.Clamp(write.Y, 1, h - 2)));
            Assert.That(read.Z, Is.EqualTo(d == 1 ? 0 : Math.Clamp(write.Z, 1, d - 2)));
        }
        Assert.That(seen.SetEquals(expected), Is.True);
        Assert.Throws<ArgumentOutOfRangeException>(() => boundary.Resolve(grid.Count - 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => boundary.Cells(boundary.Count));
        Assert.Throws<ArgumentOutOfRangeException>(() => boundary.Cells(-1));
    }

    [TestCase(2, 4, 1)]
    [TestCase(3, 2, 1)]
    [TestCase(7, 5, 0)]
    [TestCase(7, 5, 2)]
    public void MissingInteriorIsRejected(int w, int h, int d) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new GridBoundary(new Int3(w, h, d)));

    [Test]
    public void GridCapacityCannotWrap() =>
        Assert.Throws<OverflowException>(() => new GridBoundary(new Int3(65536, 65536, 1)));

    [Test]
    public void BoundaryReadsInteriorAndPreservesOtherDestinationFields()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        var read = new DynamicIndex(c.NextSubContext(), null, true);
        var write = new DynamicIndex(c.NextSubContext(), null);
        var readOriginal = read.Input;
        var writeOriginal = write.Input;
        var age = new StructuredBufferAttribute<float>(c.NextSubContext(), "Age");
        var id = new StructuredBufferAttribute<int>(c.NextSubContext(), "Id");
        var type = new DynamicStruct<GpuStruct>(c.NextSubContext(), [age, id], "Particle", new GpuStruct());
        var buffer = new BufferInput<GpuStruct>(c.NextSubContext(), new BufferTypeTracker<GpuStruct>(type), type);
        var set = new AssignValue<float>(c.NextSubContext(), age, new ConstantValue<float>(1));
        var graph = new Group(c.NextSubContext(), [read, write, set]);
        new CreateStageSource().Update(graph, out var source);
        new DispatchBoundary().Update(source, new Int3(7, 9, 3), out var mapped);
        Assert.That(mapped.Enabled, Is.True);
        Assert.That(mapped.Graph, Is.SameAs(graph));
        Assert.Throws<InvalidOperationException>(() => mapped.OnRange(1, 2));
        var code = new StructuredFields(graph).Bind(c.NextSubContext(), buffer, 201, pass =>
        {
            Assert.That(read.Input, Is.TypeOf<GridBoundary.ReadCell>());
            Assert.That(write.Input, Is.TypeOf<GridBoundary.WriteCell>());
            AbstractShaderNode.ResetBuildSourceCodeCache();
            return pass.BuildSourceCode();
        }, mapped.Domain);
        Assert.That(read.Input, Is.SameAs(readOriginal));
        Assert.That(write.Input, Is.SameAs(writeOriginal));
        Assert.That(code.Split(buffer.ID + "[").Length - 1, Is.EqualTo(3));
        Assert.That(code.IndexOf("return;", StringComparison.Ordinal), Is.GreaterThanOrEqualTo(0)
            .And.LessThan(code.IndexOf(buffer.ID + "[", StringComparison.Ordinal)));
        Assert.That(code, Does.Contain("clamp(").And.Contain(".Age =").And.Not.Contain(".Id ="));
    }

    [Test]
    public void GridAdaptersKeepIntegerIdsAndUpdateUniformsInPlace()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        var decode = new GridDecode(c.NextSubContext());
        var encode = new GridEncode(c.NextSubContext());
        var center = new GridCellCenter(c.NextSubContext());
        var world = new GridToWorld(c.NextSubContext());
        var local = new GridFromWorld(c.NextSubContext());
        var index = new GridCellIndex(c.NextSubContext());
        var id = new ConstantValue<int>(16777217);
        var size = new Int3(257, 257, 255);
        decode.Update(size, id, out var cell);
        encode.Update(size, cell, out var address);
        AbstractShaderNode.ResetBuildSourceCodeCache();
        var code = address.BuildSourceCode();
        Assert.That(code, Does.Contain($"int {cell.ID}_row = ").And.Contain(" % ").And.Not.Contain("float"));
        center.Update(size, cell, out var uvw);
        world.Update(size, Matrix.Identity, false, uvw, null, out var position);
        local.Update(Matrix.Identity, false, position, out var restored, out var centered);
        index.Update(size, restored, out var raw);
        AbstractShaderNode.ResetBuildSourceCodeCache();
        Assert.That(raw.BuildSourceCode(), Does.Not.Contain("int3(-1, -1, -1)"));

        var resized = new Int3(301, 257, 255);
        var transform = Matrix.Translation(3, 7, 5);
        decode.Update(resized, id, out var cell2);
        encode.Update(resized, cell2, out var address2);
        center.Update(resized, cell2, out var uvw2);
        world.Update(resized, transform, true, uvw2, null, out var position2);
        local.Update(Matrix.Invert(transform), true, position2, out var restored2, out var centered2);
        index.Update(resized, restored2, out var raw2);
        Assert.That(address2, Is.SameAs(address));
        Assert.That(raw2, Is.SameAs(raw));
        Assert.That(centered2, Is.SameAs(centered));
        foreach (var node in new AbstractShaderNode[] { cell, address, uvw, raw })
            Assert.That(((ValueInput<Int3>)node.Ins[1]).Value, Is.EqualTo(resized));
        Assert.That(((ValueInput<Matrix>)position.Ins[1]).Value, Is.EqualTo(transform));
        Assert.That(((ValueInput<Matrix>)centered.Ins[1]).Value, Is.EqualTo(Matrix.Invert(transform)));
        Assert.That(((ValueInput<Vector3>)centered.Ins[2]).Value.Y, Is.EqualTo(-1));

        var blend = new ConstantValue<Vector3>(new Vector3(.25f));
        world.Update(resized, transform, true, uvw, blend, out var offset);
        Assert.That(offset, Is.Not.SameAs(position));
        Assert.That(offset.Ins, Does.Contain(blend));
        local.Update(Matrix.Identity, false, null, out var missing, out var missingLocal);
        Assert.That(missing, Is.Null);
        Assert.That(missingLocal, Is.Null);
    }

    [Test]
    public void MovingGridReusesGraphAndUpdatesWorldCoordinates()
    {
        using var app = new ConsoleAppHost(_ => new object(), state => state);
        using var frame = app.MakeCurrent();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        var coordinates = new GridCoordinates(c.NextSubContext());
        var lookup = new GridLookup(c.NextSubContext());
        var resolution = new Int3(7, 5, 3);
        coordinates.Update(resolution, Matrix.Identity, false, out var first, out var read, out var write);
        lookup.Update(first, read, out var uvw, out var cell, out var inside);
        AbstractShaderNode.ResetBuildSourceCodeCache();
        Assert.That(cell.BuildSourceCode(), Does.Contain(">= 0.0").And.Contain("< 1.0").And.Contain("int3(-1, -1, -1)"));
        coordinates.Update(resolution, Matrix.Translation(3, 7, 5), true, out var grid, out var r, out var w);
        Assert.That(grid, Is.Not.SameAs(first));
        Assert.That(r, Is.SameAs(read));
        Assert.That(w, Is.SameAs(write));
        Assert.That(grid.CellCenter(new Int3(3, 2, 1)), Is.EqualTo(new Vector3(3, 7, 5)));
        lookup.Update(grid, r, out var updated, out var current, out var valid);
        Assert.That(updated, Is.SameAs(uvw));
        Assert.That(current, Is.SameAs(cell));
        Assert.That(valid, Is.SameAs(inside));
        lookup.Update(grid, write, out _, out var other, out _);
        Assert.That(other, Is.Not.SameAs(cell));
        lookup.Update(grid, null, out _, out var missing, out _);
        Assert.That(missing, Is.Null);
    }
}
