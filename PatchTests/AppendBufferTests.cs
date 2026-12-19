using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Xml.Linq;
using NUnit.Framework;
using SharpDX.Direct3D;
using SharpDX.Direct3D11;
using SharpDX.D3DCompiler;
using Buffer = SharpDX.Direct3D11.Buffer;

namespace PatchTests;

[TestFixture]
public class AppendBufferTests
{
    private static string Root => Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../..");

    // Exercise the same two predicates as the VL graph against a real hidden UAV counter.
    private static ComputeShader Kernel(Device device, bool append, int capacity)
    {
        var source = File.ReadAllText(Path.Combine(Root, "vl/shaders/FuseAppendBuffer.sdsl"));
        var code = source[(source.IndexOf('{') + 1)..source.LastIndexOf('}')] + $$"""
            ByteAddressBuffer counts : register(t0);
            {{(append ? "Append" : "Consume")}}StructuredBuffer<int> entries : register(u0);
            RWStructuredBuffer<int> values : register(u1);
            [numthreads(1,1,1)]
            void main(uint3 id : SV_DispatchThreadID)
            {
                if ({{(append ? "canAppend1D" : "canConsume1D")}}((int)counts.Load(4), {{capacity}}, (int)id.x))
                {
                    {{(append ? "entries.Append((int)id.x + 1);" : "values[id.x] = entries.Consume();")}}
                }
            }
            """;
        using var compiled = ShaderBytecode.Compile(code, "main", "cs_5_0", ShaderFlags.WarningsAreErrors);
        return new ComputeShader(device, compiled.Bytecode);
    }

    [TestCase(0, 0, 1, 0, 0)]
    [TestCase(0, 1, 1, 1, 0)]
    [TestCase(0, 20, 2, 16, 14)]
    [TestCase(1, 0, 4, 1, 0)]
    [TestCase(1, 2, 0, 3, 3)]
    [TestCase(15, 4, 0, 16, 16)]
    [TestCase(15, 4, 17, 16, 0)]
    [TestCase(16, 1, 0, 16, 16)]
    [TestCase(16, 1, 1, 16, 15)]
    [TestCase(16, 0, 16, 16, 0)]
    [TestCase(0, 0, 0, 0, 0, 0)]
    [TestCase(0, 1, 1, 0, 0, 0)]
    [TestCase(0, 2, 2, 1, 0, 1)]
    [TestCase(2, 9, 2, 3, 1, 3)]
    public void OneDimensionalPassesRespectCapacityAndRefreshTheCounter(
        int initial, int append, int consume, int afterAppend, int remaining, int capacity = 16)
    {
        using var device = new Device(DriverType.Warp);
        var context = device.ImmediateContext;
        using var push = Kernel(device, true, capacity);
        using var pop = Kernel(device, false, capacity);
        // AppendBuffer allocates at least one backing element even for logical capacity zero.
        int allocated = System.Math.Max(1, capacity);
        using var data = Buffer.Create(device, BindFlags.UnorderedAccess, Enumerable.Range(1, allocated).ToArray(),
            0, ResourceUsage.Default, CpuAccessFlags.None, ResourceOptionFlags.BufferStructured, sizeof(int));
        using var entries = new UnorderedAccessView(device, data, new UnorderedAccessViewDescription
        {
            Dimension = UnorderedAccessViewDimension.Buffer,
            Buffer = new UnorderedAccessViewDescription.BufferResource
            {
                ElementCount = allocated, Flags = UnorderedAccessViewBufferFlags.Append
            }
        });
        using var count = new Buffer(device, 16, ResourceUsage.Default, BindFlags.ShaderResource | BindFlags.UnorderedAccess,
            CpuAccessFlags.None, ResourceOptionFlags.BufferAllowRawViews | ResourceOptionFlags.DrawIndirectArguments, 0);
        using var counts = new ShaderResourceView(device, count, new ShaderResourceViewDescription
        {
            Format = SharpDX.DXGI.Format.R32_Typeless,
            Dimension = ShaderResourceViewDimension.ExtendedBuffer,
            BufferEx = new ShaderResourceViewDescription.ExtendedBufferResource { ElementCount = 4, Flags = ShaderResourceViewExtendedBufferFlags.Raw }
        });
        using var values = Buffer.Create(device, BindFlags.UnorderedAccess, new int[32], 0,
            ResourceUsage.Default, CpuAccessFlags.None, ResourceOptionFlags.BufferStructured, sizeof(int));
        using var result = new UnorderedAccessView(device, values);

        context.ComputeShader.SetUnorderedAccessView(0, entries, initial);
        context.ComputeShader.SetUnorderedAccessView(0, null);
        context.CopyStructureCount(count, 4, entries);
        void Dispatch(ComputeShader kernel, int requests)
        {
            if (requests > 0)
            {
                context.ComputeShader.Set(kernel);
                context.ComputeShader.SetShaderResource(0, counts);
                context.ComputeShader.SetUnorderedAccessView(0, entries, -1);
                context.ComputeShader.SetUnorderedAccessView(1, result);
                context.Dispatch(requests, 1, 1);
                context.ComputeShader.SetUnorderedAccessView(1, null);
                context.ComputeShader.SetUnorderedAccessView(0, null);
                context.ComputeShader.SetShaderResource(0, null);
            }
            context.CopyStructureCount(count, 4, entries);
        }

        // Do not feed a CPU readback into the second dispatch.
        Dispatch(push, append);
        using var intermediate = new Buffer(device, count.Description);
        context.CopyResource(count, intermediate);
        Dispatch(pop, consume);
        Assert.That(Read(device, intermediate)[1], Is.EqualTo(afterAppend));
        Assert.That(Read(device, count)[1], Is.EqualTo(remaining));
        var output = Read(device, values);
        int accepted = afterAppend - remaining;
        Assert.That(output.Take(accepted), Is.All.InRange(1, allocated));
        Assert.That(output.Skip(accepted), Is.All.Zero);
    }

    [TestCase("HowTo Use Append Buffer.vl", false)]
    [TestCase("HowTo Use Append Buffer To Emit.vl", true)]
    public void ExampleRefreshesCounterBeforeEachGuardedDispatch(string file, bool emitter)
    {
        var doc = XDocument.Load(Path.Combine(Root, "help/Compute/Buffer", file));
        var nodes = doc.Descendants("Node").ToArray();
        var links = doc.Descendants("Link").ToArray();
        static string Name(XElement node) => (string)node.Element(XName.Get("NodeReference", "property"))
            ?.Elements("Choice").LastOrDefault()?.Attribute("Name");
        static string Id(XElement item) => (string)item.Attribute("Id");
        static XElement Pin(XElement node, string name) =>
            node.Elements("Pin").Single(p => (string)p.Attribute("Name") == name);
        XElement Source(XElement target)
        {
            var path = links.Select(l => ((string)l.Attribute("Ids")).Split(',')).Single(ids => ids.Last() == Id(target));
            return doc.Descendants().Single(e => Id(e) == path.First());
        }

        var buffer = nodes.Single(n => Name(n) == "AppendBuffer");
        var refresh = nodes.Single(n => Name(n) == "UpdateCount");
        Assert.That(Source(Pin(refresh, "Input")), Is.SameAs(Pin(buffer, "Output")));
        var group = nodes.Single(n => Name(n) == "Group" && n.Elements("Pin").Any(p => (string)p.Attribute("Name") == "Input 5"));
        XElement Pass(int index) => Source(Pin(group, index == 1 ? "Input" : $"Input {index}")).Parent;

        void CheckGuard(string action, int index)
        {
            var operation = nodes.Single(n => Name(n) == $"{action}Item (Buffer)");
            var guard = operation.Ancestors("Node").First();
            Assert.That(Name(guard), Is.EqualTo("If (Fuse)"));
            Assert.That(Source(Pin(guard, "Condition")), Is.SameAs(Pin(buffer, $"Can {action} 1D")));
            var dispatch = Pass(index);
            Assert.That(Name(dispatch), Is.EqualTo("ComputeGraph1D"));
            var output = Source(Pin(dispatch, "ShaderNode"));
            Assert.That(output.Parent, Is.SameAs(guard));
            Assert.That(links.Any(l => (bool?)l.Attribute("IsFeedback") == true &&
                ((string)l.Attribute("Ids")).Split(',').Last() == Id(output)), Is.True);
            Assert.That(Pass(index - 1), Is.SameAs(refresh));
        }

        if (emitter)
            Assert.That(Source(Pin(Pass(1), "Enabled")), Is.SameAs(Pin(buffer, "Reset")));
        else
            CheckGuard("Append", 2);
        CheckGuard("Consume", emitter ? 3 : 4);
        Assert.That(Pass(5), Is.SameAs(refresh));
    }

    private static int[] Read(Device device, Buffer source)
    {
        var context = device.ImmediateContext;
        int bytes = source.Description.SizeInBytes;
        using var staging = new Buffer(device, bytes, ResourceUsage.Staging, BindFlags.None,
            CpuAccessFlags.Read, ResourceOptionFlags.None, 0);
        context.CopyResource(source, staging);
        var mapped = context.MapSubresource(staging, 0, MapMode.Read, MapFlags.None);
        var values = new int[bytes / sizeof(int)];
        try { Marshal.Copy(mapped.DataPointer, values, 0, values.Length); }
        finally { context.UnmapSubresource(staging, 0); }
        return values;
    }
}
