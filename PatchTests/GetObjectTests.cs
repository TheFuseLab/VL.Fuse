using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Xml.Linq;
using Fuse;
using Fuse.compute;
using NUnit.Framework;
using SharpDX.D3DCompiler;
using SharpDX.Direct3D;
using SharpDX.Direct3D11;
using VL.App.ConsoleHost;
using VL.Core;
using VL.Lib.Basics.Resources;
using Buffer = SharpDX.Direct3D11.Buffer;

namespace PatchTests;

[TestFixture]
public class GetObjectTests
{
    [Test]
    public void ReadOnlyInsideLogicalCountAndBoundView()
    {
        using var host = new ConsoleAppHost(_ => new object(), state => state);
        using var scope = host.MakeCurrent();
        host.Services.RegisterService(ResourceProvider.Return<Stride.Engine.Game>(null));
        var context = NodeContext.CurrentRoot;
        var index = new ShaderNode<int>(context, "index");
        var count = new ShaderNode<int>(context, "count");
        var layout = new DynamicStruct<GpuStruct>(context, [new ShaderNode<int>(context, "value")], "Record", null);
        var buffer = new BufferInput<GpuStruct>(context, new BufferTypeTracker<GpuStruct>(layout), layout);
        Assert.That(AbstractCreation.ReadBufferObject(context, null, index, count), Is.Null);
        var read = AbstractCreation.ReadBufferObject(context, buffer, index, count);
        Assert.That(read.Ins, Does.Contain(count));

        // Compile the actual node output. Checking zeros alone cannot detect speculative
        // reads because D3D11 also returns zero for a structured load outside the view.
        var code = $$"""
            struct Record { int value; };
            RWStructuredBuffer<Record> {{buffer.ID}} : register(u0);
            RWStructuredBuffer<int> result : register(u1);
            [numthreads(1,1,1)]
            void main(uint3 id : SV_DispatchThreadID)
            {
                int {{index.ID}} = (int)id.x - 1;
                int {{count.ID}} = (int)id.y - 1;
                {{read.SourceCode}}
                result[id.y * 6 + id.x] = {{read.ID}}.value;
            }
            """;
        using var compiled = ShaderBytecode.Compile(code, "main", "cs_5_0", ShaderFlags.WarningsAreErrors);
        var asm = compiled.Bytecode.Disassemble();
        Assert.That(asm, Does.Match(@"(?s)if_nz\s.*ld_structured.*endif"));
        using var device = new Device(DriverType.Warp);
        using var shader = new ComputeShader(device, compiled.Bytecode);
        var gpu = device.ImmediateContext;
        gpu.ComputeShader.Set(shader);
        using var source = Buffer.Create(device, BindFlags.UnorderedAccess, new[] { 21, 22, 23, 24 },
            0, ResourceUsage.Default, CpuAccessFlags.None, ResourceOptionFlags.BufferStructured, sizeof(int));
        using var output = Buffer.Create(device, BindFlags.UnorderedAccess, new int[36],
            0, ResourceUsage.Default, CpuAccessFlags.None, ResourceOptionFlags.BufferStructured, sizeof(int));
        using var result = new UnorderedAccessView(device, output);
        using var staging = new Buffer(device, 36 * sizeof(int), ResourceUsage.Staging, BindFlags.None,
            CpuAccessFlags.Read, ResourceOptionFlags.None, 0);

        // Shrink and regrow the view without replacing the shader or the source allocation.
        foreach (int length in new[] { 4, 1, 2, 4 })
        {
            using var view = new UnorderedAccessView(device, source, new UnorderedAccessViewDescription
            {
                Dimension = UnorderedAccessViewDimension.Buffer,
                Buffer = new UnorderedAccessViewDescription.BufferResource { ElementCount = length }
            });
            gpu.ComputeShader.SetUnorderedAccessView(0, view);
            gpu.ComputeShader.SetUnorderedAccessView(1, result);
            gpu.Dispatch(6, 6, 1);
            gpu.ComputeShader.SetUnorderedAccessView(0, null);
            gpu.ComputeShader.SetUnorderedAccessView(1, null);
            gpu.CopyResource(output, staging);
            var data = gpu.MapSubresource(staging, 0, SharpDX.Direct3D11.MapMode.Read, MapFlags.None);
            var values = new int[36];
            try { Marshal.Copy(data.DataPointer, values, 0, values.Length); }
            finally { gpu.UnmapSubresource(staging, 0); }
            for (int i = -1; i <= 4; i++)
            for (int n = -1; n <= 4; n++)
                Assert.That(values[(n + 1) * 6 + i + 1], Is.EqualTo(i >= 0 && i < n && i < length ? 21 + i : 0),
                    $"Index {i}, logical count {n}, view length {length}");
        }
    }

    private static XElement Load(string file, string definition) =>
        XDocument.Load(Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../..", file))
            .Descendants("Node").Single(n => (string)n.Attribute("Name") == definition).Element("Patch");

    private static string Name(XElement node) => (string)node.Element(XName.Get("NodeReference", "property"))
        ?.Elements("Choice").Last().Attribute("Name");

    [Test]
    public void GetObjectChecksTheSameResourceItReads()
    {
        var patch = Load("vl/Fuse.Compute.vl", "GetObject");
        var read = patch.Descendants("Node").Single(n => Name(n) == "ReadBufferObject");
        var inputs = patch.Elements("Link").Where(link => (bool?)link.Attribute("IsFeedback") != true).Select(q => q.Attribute("Ids").Value.Split(','))
            .ToDictionary(e => e.Last(), e => e.First());
        XElement Source(XElement node, string pin)
        {
            var id = node.Elements("Pin").Single(p => (string)p.Attribute("Name") == pin).Attribute("Id").Value;
            while (inputs.TryGetValue(id, out var from)) id = from;
            return patch.Descendants("Pin").Single(p => (string)p.Attribute("Id") == id);
        }

        var buffer = Source(read, "Buffer").Parent;
        var count = Source(read, "Count").Parent;
        Assert.That(Name(buffer), Is.EqualTo("GetBufferInput"));
        Assert.That(Name(count), Is.EqualTo("GetElementCount"));
        Assert.That(Source(count, "Input").Parent, Is.SameAs(buffer));
        Assert.That(Name(Source(read, "Index").Parent), Is.EqualTo("CheckDefault (ShaderNode)"));
    }

    [Test]
    public void EmitterUsesTheSameCountAsTheSource()
    {
        var patch = Load("help/Particles/Emission/HowTo Use 2 Particle Systems.vl", "Application");
        var elements = patch.Descendants().Where(n => n.Attribute("Id") != null).ToDictionary(n => (string)n.Attribute("Id"));
        var inputs = patch.Elements("Link").Where(link => (bool?)link.Attribute("IsFeedback") != true).Select(q => q.Attribute("Ids").Value.Split(','))
            .ToDictionary(e => e.Last(), e => elements[e.First()]);
        XElement Input(XElement node, string pin) => node.Elements("Pin").Single(p => (string)p.Attribute("Name") == pin);
        XElement Source(XElement node, string pin) => inputs[Input(node, pin).Attribute("Id").Value];
        XElement Node(string name) => patch.Descendants("Node").Single(n => Name(n) == name);
        var source = Source(Node("GetObject"), "Resource").Parent;
        var limit = Source(Node("AmountEmitter"), "Amount").Parent;
        Assert.That(Name(limit), Is.EqualTo("Max"));
        Assert.That((string)Input(limit, "Input 2").Attribute("DefaultValue"), Is.EqualTo("0"));
        Assert.That(inputs.ContainsKey(Input(limit, "Input 2").Attribute("Id").Value), Is.False);
        var min = Source(limit, "Input").Parent;
        Assert.That(Name(min), Is.EqualTo("Min"));
        Assert.That(Source(min, "Input"), Is.SameAs(Source(source, "Element Count")));
        Assert.That((string)Source(min, "Input 2").Attribute("Comment"), Is.EqualTo("Amount"));
    }
}
