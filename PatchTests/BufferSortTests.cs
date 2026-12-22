using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Xml.Linq;
using NUnit.Framework;
using SharpDX.D3DCompiler;
using SharpDX.Direct3D;
using SharpDX.Direct3D11;
using Buffer = SharpDX.Direct3D11.Buffer;

namespace PatchTests;

[TestFixture]
public class BufferSortTests
{
    private static string Root => Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../..", "vl");

    [Test]
    public void SortBufferPassesFullRangePaddingToShader()
    {
        var sort = XDocument.Load(Path.Combine(Root, "Fuse.Core.vl")).Descendants("Node")
            .Single(n => (string)n.Attribute("Name") == "SortBuffer");
        var elements = sort.Descendants().Where(e => e.Attribute("Id") != null)
            .ToDictionary(e => e.Attribute("Id").Value);
        var links = sort.Descendants("Link").Select(l => l.Attribute("Ids").Value.Split(',')).ToArray();
        XElement Source(XElement target)
        {
            var path = links.Single(l => l.Last() == target.Attribute("Id").Value);
            var source = elements[path.First()];
            return source.Name == "ControlPoint" ? Source(source) : source;
        }
        static XElement Pin(XElement parent, string name) =>
            parent.Elements("Pin").Single(p => (string)p.Attribute("Name") == name);
        var padding = sort.Descendants("Pin").Single(p => (string)p.Attribute("Name") == "_Padding Value");
        var select = Source(padding).Parent;
        Assert.That(Source(Pin(select, "Condition")).Attribute("Name").Value, Is.EqualTo("Reverse"));
        Assert.That(Source(Pin(select, "Input")).Attribute("Name").Value, Is.EqualTo("Max Value"));
        Assert.That(Source(Pin(select, "Input 2")).Attribute("Name").Value, Is.EqualTo("Min Value"));
        Assert.That(Pin(sort.Element("Patch").Elements("Patch").Single(p => (string)p.Attribute("Name") == "Update"),
            "Is Float").Attribute("DefaultValue").Value, Is.EqualTo("False").IgnoreCase);
    }

    private static ComputeShader Kernel(Device device, string name)
    {
        var file = Path.Combine(Root, "shaders", $"FuseCompute{name}_ComputeFX.sdsl");
        var body = File.ReadAllText(file).Split("override void Compute()")[1]
            .Replace("streams.DispatchThreadId", "tid").Replace("MAX_DIM_THREADS", "262144");
        var hlsl = """
            cbuffer Args : register(b0) {
                uint _Count; uint _NextPowerOfTwo; int _PaddingValue; bool _FloatKeys;
                int _Block; int _Dimension; bool _Reverse; int unused;
            };
            RWStructuredBuffer<uint> _Keys : register(u0);
            RWStructuredBuffer<int> _Values : register(u1);
            RWStructuredBuffer<int> _ExternalKeys : register(u2);
            [numthreads(256,1,1)] void main(uint3 tid : SV_DispatchThreadID)
            """ + body[..body.LastIndexOf('}')];
        using var compiled = ShaderBytecode.Compile(hlsl, "main", "cs_5_0");
        return new ComputeShader(device, compiled);
    }

    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public void PaddingNeverDisplacesARealIndexAndTiesStayStable(bool floats, bool reverse)
    {
        using var device = new Device(DriverType.Warp);
        using var init = Kernel(device, "InitKeys");
        using var pad = Kernel(device, "PadKeysBuffer");
        using var compare = Kernel(device, "BitonicSort");
        var dc = device.ImmediateContext;
        const int count = 257, size = 512;
        var examples = floats
            ? new[] { 0f, -0f, -1.5f, 4f, -12f, float.PositiveInfinity, float.NegativeInfinity }
                .Select(BitConverter.SingleToInt32Bits).ToArray()
            : new[] { int.MaxValue, 0, int.MinValue, 1, -3, -3 };
        var data = Enumerable.Range(0, count).Select(i => examples[i % examples.Length]).ToArray();
        double Value(int i) => floats ? (double)BitConverter.Int32BitsToSingle(data[i]) : data[i];
        var expected = Enumerable.Range(0, count).OrderBy(i => reverse ? -Value(i) : Value(i)).ToArray();
        Buffer New(int length) => new(device, length * 4, ResourceUsage.Default, BindFlags.UnorderedAccess,
            CpuAccessFlags.None, ResourceOptionFlags.BufferStructured, 4);
        using var indices = New(size);
        using var keys = New(size);
        using var external = New(count);
        using var args = new Buffer(device, 32, ResourceUsage.Default, BindFlags.ConstantBuffer,
            CpuAccessFlags.None, ResourceOptionFlags.None, 0);
        using var u0 = new UnorderedAccessView(device, indices);
        using var u1 = new UnorderedAccessView(device, keys);
        using var u2 = new UnorderedAccessView(device, external);
        dc.UpdateSubresource(data, external);
        dc.ComputeShader.SetConstantBuffer(0, args);
        dc.ComputeShader.SetUnorderedAccessView(0, u0);
        dc.ComputeShader.SetUnorderedAccessView(1, u1);
        dc.ComputeShader.SetUnorderedAccessView(2, u2);
        void Dispatch(ComputeShader kernel, int n, int block = 0, int dim = 0)
        {
            dc.UpdateSubresource(new[] { n, size, reverse ? int.MinValue : int.MaxValue, floats ? 1 : 0,
                block, dim, reverse ? 1 : 0, 0 }, args);
            dc.ComputeShader.Set(kernel);
            dc.Dispatch(size / 256, 1, 1);
        }
        Dispatch(init, size);
        Dispatch(pad, count);
        for (int dim = 2; dim <= size; dim *= 2)
            for (int block = dim / 2; block > 0; block /= 2)
                Dispatch(compare, size, block, dim);
        dc.ClearState();
        using var staging = new Buffer(device, size * 4, ResourceUsage.Staging, BindFlags.None,
            CpuAccessFlags.Read, ResourceOptionFlags.None, 0);
        dc.CopyResource(indices, staging);
        var map = dc.MapSubresource(staging, 0, MapMode.Read, MapFlags.None);
        var result = new int[count];
        try { Marshal.Copy(map.DataPointer, result, 0, count); }
        finally { dc.UnmapSubresource(staging, 0); }
        Assert.That(result, Is.EqualTo(expected));
    }
}
