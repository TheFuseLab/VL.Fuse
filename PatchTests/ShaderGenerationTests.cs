using System.Collections.Generic;
using Fuse;
using Fuse.compute;
using Fuse.function;
using System.Linq;
using Fuse.ShaderFX;
using NUnit.Framework;
using SharpDX.D3DCompiler;
using D = SharpDX.Direct3D11;
using VL.App.ConsoleHost;
using VL.Core;
using VL.Lib.Basics.Resources;
using Buffer = Stride.Graphics.Buffer;
using BufferFlags = Stride.Graphics.BufferFlags;

namespace PatchTests;

[TestFixture]
public class ShaderGenerationTests
{
    private ConsoleAppHost host;
    private System.IDisposable scope;

    [SetUp]
    public void SetUp()
    {
        host = new ConsoleAppHost(_ => new object(), state => state);
        scope = host.MakeCurrent();
        // Exercise source generation without registering shaders in a running Stride game.
        host.Services.RegisterService(ResourceProvider.Return<Stride.Engine.Game>(null));
    }

    [TearDown]
    public void TearDown()
    {
        scope?.Dispose();
        host?.Dispose();
    }

    [TestCase(1)]
    [TestCase(2)]
    [TestCase(9)]
    public void RawMatrixRoundTripChecksIndicesAndPreservesRowOrder(int prefixWords)
    {
        using var graphics = Stride.Graphics.GraphicsDevice.New();
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        var fields = Enumerable.Range(0, prefixWords)
            .Select(i => (AbstractShaderNode)new StructuredBufferAttribute<int>(c.NextSubContext(), "Id" + i))
            .Append(new StructuredBufferAttribute<Stride.Core.Mathematics.Matrix>(c.NextSubContext(), "Transform"));
        var layout = new DynamicStruct<GpuStruct>(c.NextSubContext(), fields, "Record", new GpuStruct());
        int words = prefixWords + 16;
        // Two complete records and one incomplete record. Its first word must not be writable.
        var data = Enumerable.Range(1, 2 * words + 1).Select(i => (float)i).ToArray();
        using var raw = Buffer.Raw.New(graphics, data.Length * 4,
            BufferFlags.VertexBuffer | BufferFlags.UnorderedAccess | BufferFlags.ShaderResource);
        var tracker = new BufferTypeTracker<GpuStruct>(layout, BufferType.RW);
        var input = new BufferInput<GpuStruct>(c.NextSubContext(), tracker, layout) { Value = raw };
        var slot = new Semantic<int>(c.NextSubContext(), "slot");
        var read = new BufferGet<GpuStruct>(c.NextSubContext(), input, slot, layout);
        var write = new BufferSet<GpuStruct>(c.NextSubContext(), input, slot, read);
        var header = "struct Record { " + string.Join(" ", Enumerable.Range(0, prefixWords).Select(i => $"int Id{i};"))
            + " float4x4 Transform; };\nstruct IndexStream { int slot; };\n";
        string body = $$"""
            IndexStream streams;
            streams.slot = idx;
            {{read.SourceCode}}
            """;
        var draw = header + $"{tracker.GpuType} {input.ID} : register(t0);\n";
        using var vs = ShaderBytecode.Compile(draw + $$"""
            float4 main(uint idx : SV_VertexID) : SV_Position {
                {{body}}
                return {{read.ID}}.Transform[1];
            }
            """, "main", "vs_5_0");
        using var gs = ShaderBytecode.Compile(draw + $$"""
            struct V { float4 pos : SV_Position; };
            [maxvertexcount(1)]
            void main(point V vertices[1], uint idx : SV_PrimitiveID, inout PointStream<V> outputStream) {
                {{body}}
                V v;
                v.pos = {{read.ID}}.Transform[2];
                outputStream.Append(v);
            }
            """, "main", "gs_5_0");

        using var cs = ShaderBytecode.Compile(header + $$"""
            {{tracker.ComputeGpuType}} {{input.ID}} : register(u0);
            [numthreads(1,1,1)]
            void main() {
                // Both large indices alias byte zero if multiplied by the stride before checking.
                int indices[5] = { 1, -1, 2, 1073741824, asint(0x80000000u) };
                [unroll] for (int i = 0; i < 5; ++i) {
                    int idx = indices[i];
                    {{body}}
                    if (i > 0 && {{read.ID}}.Id0 != 0) {{input.ID}}.Store(0, 0);
                    {{read.ID}}.Id0 = 0;
                    {{read.ID}}.Transform[2][1] += 1000;
                    {{write.SourceCode}}
                }
            }
            """, "main", "cs_5_0");
        var device = (D.Device)Stride.Graphics.SharpDXInterop.GetNativeDevice(graphics);
        var native = (D.Buffer)Stride.Graphics.SharpDXInterop.GetNativeResource(raw);
        using var view = new D.UnorderedAccessView(device, native, new D.UnorderedAccessViewDescription
        {
            Dimension = D.UnorderedAccessViewDimension.Buffer, Format = SharpDX.DXGI.Format.R32_Typeless,
            Buffer = new() { ElementCount = data.Length, Flags = D.UnorderedAccessViewBufferFlags.Raw }
        });
        using var kernel = new D.ComputeShader(device, cs);
        var dc = device.ImmediateContext;
        dc.UpdateSubresource(data, native);
        dc.ComputeShader.Set(kernel);
        dc.ComputeShader.SetUnorderedAccessView(0, view);
        dc.Dispatch(1, 1, 1);
        dc.ComputeShader.SetUnorderedAccessView(0, null);
        using var staging = new D.Buffer(device, data.Length * 4, D.ResourceUsage.Staging, D.BindFlags.None,
            D.CpuAccessFlags.Read, D.ResourceOptionFlags.None, 0);
        dc.CopyResource(native, staging);
        var map = dc.MapSubresource(staging, 0, D.MapMode.Read, D.MapFlags.None);
        var result = new float[data.Length];
        try { System.Runtime.InteropServices.Marshal.Copy(map.DataPointer, result, 0, result.Length); }
        finally { dc.UnmapSubresource(staging, 0); }
        data[words] = 0;
        data[words + prefixWords + 9] += 1000;
        Assert.That(result, Is.EqualTo(data));
    }


    [TestCase(64)]
    [TestCase(124)]
    public void RawVertexRecordsUseByteOffsetsAndStructuredRecordsKeepIndexing(int stride)
    {
        using var device = Stride.Graphics.GraphicsDevice.New();
        using var raw = Buffer.Raw.New(device, 2 * stride,
            BufferFlags.VertexBuffer | BufferFlags.UnorderedAccess | BufferFlags.ShaderResource);
        using var structured = Buffer.New(device, 2 * stride, stride,
            BufferFlags.StructuredBuffer | BufferFlags.UnorderedAccess | BufferFlags.ShaderResource);
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        AbstractShaderNode Field<T>(string name) => new StructuredBufferAttribute<T>(c.NextSubContext(), name);
        var fields = new List<AbstractShaderNode>
        {
            Field<float>("Age"), Field<int>("IsActive"), Field<float>("LifeTime"), Field<int>("Id"),
            Field<Stride.Core.Mathematics.Vector3>("PPosition"), Field<Stride.Core.Mathematics.Vector3>("Velocity"),
            Field<float>("Size"), Field<float>("Mass"), Field<Stride.Core.Mathematics.Vector4>("PColor")
        };
        if (stride == 124)
            foreach (var name in new[] { "X", "Y", "Z", "Target", "Size3" })
                fields.Add(Field<Stride.Core.Mathematics.Vector3>(name));
        var layout = new DynamicStruct<GpuStruct>(c.NextSubContext(), fields, "Particle", new GpuStruct());
        var tracker = new BufferTypeTracker<GpuStruct>(layout, BufferType.RW);
        var input = new BufferInput<GpuStruct>(c.NextSubContext(), tracker, layout) { Value = raw };
        var slot = new ConstantValue<int>(1);
        var read = new BufferGet<GpuStruct>(c.NextSubContext(), input, slot, layout);
        var write = new BufferSet<GpuStruct>(c.NextSubContext(), input, slot, read);
        Assert.That(layout.Stride, Is.EqualTo(stride));
        Assert.That(tracker.ComputeGpuType, Is.EqualTo("RWByteAddressBuffer"));
        foreach (var shader in new[] { read.SourceCode, write.SourceCode })
        {
            Assert.That(shader, Does.Contain(".GetDimensions(").And.Contain($"(uint)({slot.ID}) < ")
                .And.Contain($" / {stride})"));
            Assert.That(shader.IndexOf(".GetDimensions("), Is.LessThan(shader.IndexOf($"* {stride} +")));
        }
        Assert.That(read.SourceCode, Does.Contain(".Id = asint(").And.Contain($"* {stride} + 12"));
        Assert.That(read.SourceCode, Does.Contain(".Velocity = asfloat(").And.Contain(".Load3("));
        Assert.That(write.SourceCode, Does.Contain(stride == 64 ? ".Store4(" : ".Store3(")
            .And.Contain(stride == 64 ? "* 64 + 48" : "* 124 + 112"));
        Assert.That(new BufferGetDimensions<GpuStruct>(c.NextSubContext(), input).SourceCode,
            Does.Contain($" / {stride};"));
        input.Value = structured;
        Assert.That(tracker.CheckDeclaration(structured), Is.True);
        Assert.That(tracker.ComputeGpuType, Is.EqualTo("RWStructuredBuffer<Particle>"));
        Assert.That(write.SourceCode, Does.Contain($"[{slot.ID}]").And.Not.Contain(".Store"));
    }

    [Test]
    public void NetworkVertexRecordReadsUseSrvWhileComputeRetainsUav()
    {
        using var device = Stride.Graphics.GraphicsDevice.New();
        using var raw = Buffer.Raw.New(device, 40,
            BufferFlags.VertexBuffer | BufferFlags.UnorderedAccess | BufferFlags.ShaderResource);
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        var layout = new DynamicStruct<GpuStruct>(c.NextSubContext(), new AbstractShaderNode[]
        {
            new StructuredBufferAttribute<int>(c.NextSubContext(), "Id"),
            new StructuredBufferAttribute<Stride.Core.Mathematics.Vector3>(c.NextSubContext(), "PPosition"),
            new StructuredBufferAttribute<int>(c.NextSubContext(), "NeighborCount")
        }, "NetworkPoint", new GpuStruct());
        var tracker = new BufferTypeTracker<GpuStruct>(layout, BufferType.RW);
        var input = new BufferInput<GpuStruct>(c.NextSubContext(), tracker, layout) { Value = raw };
        tracker.CheckDeclaration(raw);
        var read = new BufferGet<GpuStruct>(c.NextSubContext(), input, new ConstantValue<int>(1), layout);
        Assert.That(read.SourceCode, Does.Contain("* 20 + 16"));
        Assert.That(tracker.ComputeGpuType, Is.EqualTo("RWByteAddressBuffer"));
        Assert.That(tracker.GpuType, Is.EqualTo("ByteAddressBuffer"));
    }

    [TestCase(1, 68)]
    [TestCase(2, 72)]
    [TestCase(9, 100)]
    public void FbxRawRecordsTransferAllFourMatrixVectors(int prefixWords, int stride)
    {
        using var device = Stride.Graphics.GraphicsDevice.New();
        using var raw = Buffer.Raw.New(device, 2 * stride,
            BufferFlags.VertexBuffer | BufferFlags.UnorderedAccess | BufferFlags.ShaderResource);
        var c = new NodeSubContextFactory(NodeContext.CurrentRoot);
        var fields = new System.Collections.Generic.List<AbstractShaderNode>();
        for (int i = 0; i < prefixWords; i++)
            fields.Add(new StructuredBufferAttribute<int>(c.NextSubContext(), "Id" + i));
        fields.Add(new StructuredBufferAttribute<Stride.Core.Mathematics.Matrix>(c.NextSubContext(), "Transform"));
        var layout = new DynamicStruct<GpuStruct>(c.NextSubContext(), fields, "FbxRecord", new GpuStruct());
        var tracker = new BufferTypeTracker<GpuStruct>(layout, BufferType.RW);
        var input = new BufferInput<GpuStruct>(c.NextSubContext(), tracker, layout) { Value = raw };
        var slot = new ConstantValue<int>(1);
        var read = new BufferGet<GpuStruct>(c.NextSubContext(), input, slot, layout);
        var write = new BufferSet<GpuStruct>(c.NextSubContext(), input, slot, read);
        Assert.That(layout.Stride, Is.EqualTo(stride));
        Assert.That(tracker.ComputeGpuType, Is.EqualTo("RWByteAddressBuffer"));
        for (int row = 0; row < 4; row++)
        {
            string offset = $"* {stride} + {prefixWords * 4 + row * 16})";
            Assert.That(read.SourceCode, Does.Contain($".Transform[{row}] = asfloat(").And.Contain(offset));
            Assert.That(write.SourceCode, Does.Contain($".Transform[{row}]").And.Contain(offset));
        }
    }

    private sealed class ComputeBody : SimpleKeyword
    {
        public ComputeBody(string field) : base(NodeContext.CurrentRoot, "float result = readValue();")
        {
            AddProperty(Declarations, new FieldDeclaration($"stage float {field};"));
            Functions = new Dictionary<string, string>
            {
                ["readValue"] = $"float readValue() {{ return {field}; }}"
            };
        }

        public override IDictionary<string, string> Functions { get; protected set; }
    }

    [Test]
    public void RecompilingEditedGraphMatchesFreshShader()
    {
        var group = new Group(NodeContext.CurrentRoot, [new ComputeBody("firstInput")]);
        var shader = new ToComputeFx<GpuVoid>(group);
        shader.GenerateShaderSource(null, default);
        var original = shader.ShaderCode;
        Assert.That(original, Does.Contain("return firstInput;"));

        group.SetInputs([new ComputeBody("secondInput")]);
        shader.GenerateShaderSource(null, default);
        var fresh = new ToComputeFx<GpuVoid>(group);
        fresh.GenerateShaderSource(null, default);
        Assert.That(shader.ShaderCode, Is.EqualTo(fresh.ShaderCode));
        Assert.That(shader.ShaderCode, Does.Contain("return secondInput;").And.Not.Contain("firstInput"));

        group.SetInputs([new ComputeBody("firstInput")]);
        shader.GenerateShaderSource(null, default);
        Assert.That(shader.ShaderCode, Is.EqualTo(original));
    }

    private sealed class NamedInput(NodeContext context, string name) : ValueInput<float>(context, name)
    {
        public string Binding => ParameterKey.Name;
    }

    [Test]
    public void ForEachDelegatesKeepTheirOwnCapturesAcrossRebuilds()
    {
        // Four CPU iterations execute the same VL nodes. Each node therefore has
        // the same path in every iteration, but a different pair of GPU inputs.
        var factory = new NodeSubContextFactory(NodeContext.CurrentRoot);
        var fromSite = factory.NextSubContext();
        var toSite = factory.NextSubContext();
        var functionSite = factory.NextSubContext();
        var callSite = factory.NextSubContext();
        var starts = new List<NamedInput>();
        var ends = new List<NamedInput>();
        var calls = new List<Invoke1In1Out<float, float>>();
        var functions = new List<Delegate1In1Out<float, float>>();
        var offset = new NamedInput(factory.NextSubContext(), "offset");
        for (var i = 0; i < 4; i++)
        {
            var start = new NamedInput(fromSite, "start") { Value = i };
            var end = new NamedInput(toSite, "end") { Value = i + 1 };
            var arg = new FunctionParameter<float>(functionSite, null);
            var position = new Operator<float>(functionSite, [arg, offset, start, end], null, "+");
            var fn = new Delegate1In1Out<float, float>(functionSite, position, arg);
            starts.Add(start);
            ends.Add(end);
            functions.Add(fn);
            calls.Add(new Invoke1In1Out<float, float>(callSite, fn, new ConstantValue<float>(0)));
        }

        var group = new Group(factory.NextSubContext(), calls);
        var shader = new ToComputeFx<GpuVoid>(group);
        shader.GenerateShaderSource(null, default);
        var original = shader.ShaderCode;
        void CheckBindings()
        {
            Assert.That(functions.Select(f => f.FunctionName).Distinct().Count(), Is.EqualTo(4));
            var inputs = starts.Concat(ends).Append(offset).ToArray();
            Assert.That(inputs.Select(n => n.ID).Distinct().Count(), Is.EqualTo(9));
            foreach (var input in inputs)
            {
                Assert.That(input.Binding, Is.EqualTo(input.ID));
                Assert.That(shader.ShaderCode, Does.Contain($"stage float {input.ID};"));
            }
            for (var i = 0; i < calls.Count; i++)
            {
                var function = functions[i];
                var body = function.Functions[function.FunctionName];
                Assert.That(body, Does.Contain(starts[i].ID).And.Contain(ends[i].ID).And.Contain(offset.ID));
                Assert.That(calls[i].SourceCode, Does.Contain(function.FunctionName + "("));
                Assert.That(shader.ShaderCode, Does.Contain(function.FunctionName + "("));
            }
        }
        CheckBindings();
        group.SetInputs(calls.AsEnumerable().Reverse().ToArray());
        shader.GenerateShaderSource(null, default);
        CheckBindings();
        group.SetInputs(calls);
        shader.GenerateShaderSource(null, default);
        CheckBindings();
        Assert.That(shader.ShaderCode, Is.EqualTo(original));
    }

    [Test]
    public void CustomFunctionsKeepTheDelegateOfTheirOwnIteration()
    {
        var site = NodeContext.CurrentRoot;
        CustomFunction<float> Wrap(Delegate0In1Out<float> function) =>
            new(site, "wrap", "float ${signature}() { return ${sample}(); }", null, [],
                new Dictionary<string, Fuse.Function.IDelegate>
                {
                    ["sample"] = new PassThroughDelegate<float>(site, "sample", function)
                });

        var a = new Delegate0In1Out<float>(site, new NamedInput(site, "value"));
        var b = new Delegate0In1Out<float>(site, new NamedInput(site, "value"));
        var first = Wrap(a);
        var second = Wrap(b);
        var group = new Group(site, [first, second]);
        group.CheckHashCodes();
        var map = group.FunctionMap();
        Assert.That(map.Count, Is.EqualTo(4));
        Assert.That(map[first.FunctionName], Does.Contain(a.FunctionName + "()"));
        Assert.That(map[second.FunctionName], Does.Contain(b.FunctionName + "()"));
        Assert.That(map[a.FunctionName], Is.Not.EqualTo(map[b.FunctionName]));
        Assert.That(second.SourceCode, Does.Contain(second.FunctionName + "()"));
    }

    [Test]
    public void NestedForEachCallsEmitSeparateFunctionsButReuseTheSameDelegate()
    {
        var site = NodeContext.CurrentRoot;
        var a = new Delegate0In1Out<float>(site, new ConstantValue<float>(2));
        var b = new Delegate0In1Out<float>(site, new ConstantValue<float>(7));
        var sum = new Operator<float>(site, [new Invoke0In1Out<float>(site, a),
            new Invoke0In1Out<float>(site, b), new Invoke0In1Out<float>(site, a)], null, "+");
        var outer = new Delegate0In1Out<float>(site, sum);
        Assert.That(outer.Functions.Count, Is.EqualTo(3));
        Assert.That(outer.Functions[a.FunctionName], Does.Contain("return 2"));
        Assert.That(outer.Functions[b.FunctionName], Does.Contain("return 7"));
        var body = outer.Functions[outer.FunctionName];
        Assert.That(body.Split(a.FunctionName + "()"), Has.Length.EqualTo(3));
        Assert.That(body, Does.Contain(b.FunctionName + "()"));
        var source = outer.Functions[a.FunctionName] + outer.Functions[b.FunctionName] + body
            + $"float4 main() : SV_Target {{ return {outer.FunctionName}(); }}";
        using var compiled = SharpDX.D3DCompiler.ShaderBytecode.Compile(source, "main", "ps_5_0");
        Assert.That(compiled.HasErrors, Is.False, compiled.Message);
    }

    [Test]
    public void SemanticInputsKeepDistinctBindingsAcrossRebuilds()
    {
        var context = NodeContext.CurrentRoot;
        var a = new NamedInput(context, "box Size");
        var b = new NamedInput(context, "boxSize");
        var group = new Group(context, [a, b]);
        var shader = new ToComputeFx<GpuVoid>(group);
        shader.GenerateShaderSource(null, default);
        var original = shader.ShaderCode;
        var first = a.ID;
        var second = b.ID;
        Assert.That(second, Is.Not.EqualTo(first));
        Assert.That(a.Binding, Is.EqualTo(first));
        Assert.That(b.Binding, Is.EqualTo(second));
        Assert.That(original, Does.Contain($"stage float {first};").And.Contain($"stage float {second};"));

        // Compile in another order, then return to the original graph.
        group.SetInputs([b, a]);
        shader.GenerateShaderSource(null, default);
        Assert.That(b.ID, Is.EqualTo(first));
        Assert.That(a.ID, Is.EqualTo(second));
        Assert.That(a.Binding, Is.EqualTo(second));
        Assert.That(b.Binding, Is.EqualTo(first));
        group.SetInputs([a, b]);
        shader.GenerateShaderSource(null, default);
        Assert.That(shader.ShaderCode, Is.EqualTo(original));
        Assert.That(b.SemanticName, Is.EqualTo("boxSize"));
    }

    [Test]
    public void ExplicitSuffixCannotClashWithGeneratedInstanceName()
    {
        var context = NodeContext.CurrentRoot;
        var a = new ValueInput<float>(context, "input_2");
        var b = new ValueInput<float>(context);
        var group = new Group(new NodeSubContextFactory(context).NextSubContext(), [a, b]);
        group.CheckHashCodes();
        Assert.That(b.ID, Is.Not.EqualTo(a.ID));
        var name = b.ID;
        group.CheckHashCodes();
        Assert.That(b.ID, Is.EqualTo(name));
    }

    private sealed class LiteralShader(string value) : AbstractToShaderFX<float>([], new(), false,
        "shader ${shaderID} : ComputeFloat { override float Compute() { return " + value + "; } };");

    [Test]
    public void DifferentShaderBodiesDoNotShareTheLegacyHashName()
    {
        // Both literals produce the same legacy hash, but return 12 and 267.
        var first = new LiteralShader("0x00C");
        var second = new LiteralShader("0x10b");
        first.GenerateShaderSource(null, default);
        second.GenerateShaderSource(null, default);

        Assert.That(second.ShaderName, Is.Not.EqualTo(first.ShaderName));
        Assert.That(first.ShaderCode, Does.Contain("shader " + first.ShaderName + " :"));
        Assert.That(second.ShaderCode, Does.Contain("shader " + second.ShaderName + " :"));
        var rebuilt = new LiteralShader("0x00C");
        rebuilt.GenerateShaderSource(null, default);
        Assert.That(rebuilt.ShaderName, Is.EqualTo(first.ShaderName));
    }

    [Test]
    public void ReadOnlyRawInputDoesNotRequestAnUnorderedAccessView()
    {
        using var device = Stride.Graphics.GraphicsDevice.New();
        using var raw = Buffer.Raw.New(device, 32, BufferFlags.ShaderResource | BufferFlags.UnorderedAccess);
        var tracker = new BufferTypeTracker<int>(null, BufferType.Normal);
        tracker.CheckDeclaration(raw);
        Assert.That(tracker.GpuType, Is.EqualTo("ByteAddressBuffer"));
        Assert.That(tracker.ComputeGpuType, Is.EqualTo("ByteAddressBuffer"));
        tracker.BufferType = BufferType.RW;
        tracker.CheckDeclaration(raw);
        Assert.That(tracker.GpuType, Is.EqualTo("RWByteAddressBuffer"));
        Assert.That(tracker.ComputeGpuType, Is.EqualTo("RWByteAddressBuffer"));
    }

    [Test]
    public void RawDrawInputReadsWithoutLosingComputeWriteAccess()
    {
        using var device = Stride.Graphics.GraphicsDevice.New();
        using var raw = Buffer.Raw.New(device, 32, BufferFlags.ShaderResource | BufferFlags.UnorderedAccess);
        var tracker = new BufferTypeTracker<int>(null);
        using var writeOnly = Buffer.Raw.New(device, 32, BufferFlags.UnorderedAccess);
        tracker.CheckDeclaration(writeOnly);
        Assert.That(tracker.GpuType, Is.EqualTo("RWByteAddressBuffer"));
        Assert.That(tracker.CheckDeclaration(raw), Is.True);
        Assert.That(tracker.GpuType, Is.EqualTo("ByteAddressBuffer"));
        Assert.That(tracker.ComputeGpuType, Is.EqualTo("RWByteAddressBuffer"));

        var context = NodeContext.CurrentRoot;
        var buffer = new BufferInput<int>(context, tracker, null) { Value = raw };
        var index = new ConstantValue<int>(1);
        Assert.That(new BufferGet<int>(context, buffer, index, null).SourceCode, Does.Contain(".Load("));
        Assert.That(new BufferSet<int>(context, buffer, index, index).SourceCode, Does.Contain(".Store("));
        Assert.That(tracker.ComputeGpuType, Is.EqualTo("RWByteAddressBuffer"));
    }

    private sealed class TestBuffer(NodeContext context, BufferTypeTracker<int> tracker)
        : BufferInput<int>(context, tracker, null)
    {
        public override void OnPassContext(Stride.Rendering.Materials.ShaderGeneratorContext context)
        {
            // This test binds directly to a parameter collection without a game.
            if (context != null) base.OnPassContext(context);
        }

        public Buffer Bound(Stride.Rendering.ParameterCollection parameters) => parameters.Get(ParameterKey);
    }

    [Test]
    public void SharedBufferBindingsSeparateAgainAfterResize()
    {
        using var device = Stride.Graphics.GraphicsDevice.New();
        using var shared = Buffer.Structured.New<int>(device, new[] { 1, 2, 3 });
        using var resized = Buffer.Structured.New<int>(device, new[] { 4, 5, 6, 7 });
        var contexts = new NodeSubContextFactory(NodeContext.CurrentRoot);
        TestBuffer Input()
        {
            var tracker = new BufferTypeTracker<int>(null, BufferType.Normal);
            tracker.CheckDeclaration(shared);
            return new TestBuffer(contexts.NextSubContext(), tracker) { Value = shared };
        }

        var a = Input();
        var b = Input();
        var index = new ConstantValue<int>(0);
        var readA = new BufferGet<int>(contexts.NextSubContext(), a, index, null);
        var readB = new BufferGet<int>(contexts.NextSubContext(), b, index, null);
        // The delegate stores its source before buffer sharing is known.
        var function = new Fuse.function.Delegate0In1Out<int>(contexts.NextSubContext(), readB);
        var call = new Fuse.function.Invoke0In1Out<int>(contexts.NextSubContext(), function);
        var shader = new ToComputeFx<GpuVoid>(new Group(contexts.NextSubContext(), [readA, readB, call]));
        var idA = a.ID;
        var idB = b.ID;
        Assert.That(idB, Is.Not.EqualTo(idA));

        shader.GenerateShaderSource(null, default);
        var merged = shader.ShaderCode;
        Assert.That(merged, Does.Contain("StructuredBuffer<int> " + idA).And.Not.Contain(idB));

        Assert.That(b.ID, Is.EqualTo(idB));
        Assert.That(merged, Does.Contain($"{idA}[0]"));

        b.Value = resized;
        shader.GenerateShaderSource(null, default);
        Assert.That(shader.ShaderCode, Does.Contain("StructuredBuffer<int> " + idA)
            .And.Contain("StructuredBuffer<int> " + idB));
        var parameters = new Stride.Rendering.ParameterCollection();
        a.SetParameterValue(parameters);
        b.SetParameterValue(parameters);
        Assert.That(a.Bound(parameters), Is.SameAs(shared));
        Assert.That(b.Bound(parameters), Is.SameAs(resized));
        var commands = new Stride.Graphics.GraphicsContext(device).CommandList;
        Assert.That(a.Bound(parameters).GetData<int>(commands), Is.EqualTo(new[] { 1, 2, 3 }));
        Assert.That(b.Bound(parameters).GetData<int>(commands), Is.EqualTo(new[] { 4, 5, 6, 7 }));

        b.Value = shared;
        shader.GenerateShaderSource(null, default);
        Assert.That(shader.ShaderCode, Is.EqualTo(merged));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void PreviewDoesNotExecuteResourceWrites(bool custom)
    {
        var context = NodeContext.CurrentRoot;
        var index = new ConstantValue<int>(0);
        var value = new ConstantValue<int>(7);
        var buffer = new BufferInput<int>(context, new BufferTypeTracker<int>(value), value);
        var typed = new ShaderNode<Stride.Graphics.Buffer<int>>(context, "buffer");
        var texture = new TextureInput(context, new TextureTypeTracker(true));
        var read = new BufferGet<int>(context, buffer, index, null);
        AbstractShaderNode[] writes =
        [
            new BufferSet<int>(context, buffer, index, value),
            new TypedBufferSet<int>(context, typed, index, value),
            new InterlockedBuffer<int>(context, "InterlockedAdd", buffer, index, value),
            new ComputeTextureSet<int, int>(context, texture, index, value),
            new ComputeTextureAbstractSet(context, texture, index, value),
            new InterlockedTexture<int, int>(context, "InterlockedAdd", texture, index, value)
        ];

        foreach (var write in writes)
        {
            var graph = new Do2<int>(context, read, [write]);
            var call = new Fuse.function.Invoke0In1Out<int>(context,
                new Fuse.function.Delegate0In1Out<int>(context, graph));
            foreach (var node in new AbstractShaderNode[] { write, graph, call })
            {
                node.SelectPreview(custom, out var viewer, out var fallback);
                Assert.That(viewer || fallback, Is.False, $"{write.GetType().Name} via {node.GetType().Name}");
            }
            Assert.That(write.SourceCode, Is.Not.Empty);
        }

        // Reading the same resource in a separate branch remains safe.
        read.SelectPreview(custom, out var useViewer, out var useFallback);
        Assert.That(useViewer, Is.EqualTo(custom));
        Assert.That(useFallback, Is.EqualTo(!custom));
    }
}
