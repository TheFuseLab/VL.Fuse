using System.Collections.Generic;
using Fuse;
using Fuse.compute;
using Fuse.function;
using Fuse.regions;
using Fuse.Particles;
using VL.App.ConsoleHost;
using NUnit.Framework;
using Stride.Core.Mathematics;
using VL.Core;

namespace PatchTests;

[TestFixture]
public class ShaderGraphRegressionTests
{
    private ConsoleAppHost host;
    private System.IDisposable scope;

    private static void CompileShader(string body, string result, string functions = "")
    {
        var source = $"{functions}\nfloat4 main() : SV_Target {{\n{body}\nreturn (float)({result});\n}}";
        using var compiled = SharpDX.D3DCompiler.ShaderBytecode.Compile(source, "main", "ps_5_0");
        Assert.That(compiled.HasErrors, Is.False, compiled.Message);
    }

    [SetUp]
    public void SetUp()
    {
        host = new ConsoleAppHost(_ => new object(), state => state);
        scope = host.MakeCurrent();
    }

    [TearDown]
    public void TearDown()
    {
        scope?.Dispose();
        host?.Dispose();
    }

    [Test]
    public void IntegerDivisionHandlesUnsignedAndLiteralZeroDivisors()
    {
        var context = NodeContext.CurrentRoot;
        var factory = new NodeSubContextFactory(context);
        var x = new FunctionParameter<uint>(context, null);
        var y = new FunctionParameter<uint>(context, null, theId: 1);
        var zero = new ConstantValue<int>(0);
        var n = new FunctionParameter<int>(context, null, theId: 2);
        var div = new Operator<uint>(factory.NextSubContext(), [x, y], null, "/");
        var mod = new Operator<uint>(factory.NextSubContext(), [x, y], null, "%");
        var divZero = new Operator<int>(factory.NextSubContext(), [n, zero], null, "/");
        var modZero = new Operator<int>(factory.NextSubContext(), [n, zero], null, "%");
        var shader = $$"""
            StructuredBuffer<float4> cases : register(t0);
            RWStructuredBuffer<float4> results : register(u0);
            [numthreads(1,1,1)]
            void main(uint3 id : SV_DispatchThreadID)
            {
                uint {{x.ID}} = 0xffffffffu;
                uint {{y.ID}} = (uint)cases[id.x].x;
                int {{n.ID}} = (int)cases[id.x].y;
                {{div.BuildSourceCode()}}
                {{mod.BuildSourceCode()}}
                // Allow only the signed integer performance warning.
                #pragma warning(disable: 3556)
                {{divZero.BuildSourceCode()}}
                {{modZero.BuildSourceCode()}}
                results[id.x] = float4({{div.ID}}, {{mod.ID}}, {{divZero.ID}}, {{modZero.ID}});
            }
            """;
        float[] input = [0, 7, 0, 0, 65536, -7, 0, 0];
        float[] expected = [0, 0, 0, 0, 65535, 65535, 0, 0];
        Assert.That(ShaderTestRunner.RunFloat4(shader, 2, input, groups: 2), Is.EqualTo(expected));
    }

    [Test]
    public void IntegerDivisionAndRemainderHandleZeroPerComponent()
    {
        var context = NodeContext.CurrentRoot;
        var x = new FunctionParameter<int>(context, null);
        var y = new FunctionParameter<int>(context, null, theId: 1);
        var a = new FunctionParameter<Int2>(context, null, theId: 2);
        var b = new FunctionParameter<Int2>(context, null, theId: 3);
        var factory = new NodeSubContextFactory(context);
        var div = new Operator<int>(factory.NextSubContext(), [x, y], null, "/");
        var mod = new Operator<int>(factory.NextSubContext(), [x, y], null, "%");
        var chained = new Operator<int>(factory.NextSubContext(), [x, y, new ConstantValue<int>(2)], null, "/");
        var pairDiv = new Operator<Int2>(factory.NextSubContext(), [a, b], null, "/");
        var pairMod = new Operator<Int2>(factory.NextSubContext(), [a, b], null, "%");

        // X3556 reports the cost of signed division. Keep all other diagnostics fatal.
        var shader = $$"""
            #pragma warning(disable: 3556)
            StructuredBuffer<float4> cases : register(t0);
            RWStructuredBuffer<float4> results : register(u0);
            [numthreads(1,1,1)]
            void main(uint3 id : SV_DispatchThreadID)
            {
                int4 values = (int4)cases[id.x];
                int {{x.ID}} = values.x;
                int {{y.ID}} = values.y;
                int2 {{a.ID}} = values.xz;
                int2 {{b.ID}} = values.yw;
                {{div.BuildSourceCode()}}
                {{mod.BuildSourceCode()}}
                {{chained.BuildSourceCode()}}
                {{pairDiv.BuildSourceCode()}}
                {{pairMod.BuildSourceCode()}}
                results[2 * id.x] = float4({{div.ID}}, {{mod.ID}}, {{chained.ID}}, 0);
                results[2 * id.x + 1] = float4({{pairDiv.ID}}, {{pairMod.ID}});
            }
            """;
        float[] input = [17, 0, 17, 3, 17, -3, -17, 0, -17, 3, 17, 1, 0, 0, 0, 0];
        float[] expected = [
            0, 0, 0, 0,    0, 5, 0, 2,
            -5, 2, -2, 0, -5, 0, 2, 0,
            -5, -2, -2, 0, -5, 17, -2, 0,
            0, 0, 0, 0,    0, 0, 0, 0
        ];
        Assert.That(ShaderTestRunner.RunFloat4(shader, 8, input, groups: 4), Is.EqualTo(expected));
    }

    [Test]
    public void IntegerDivisionLeavesFloatAndKnownNonzeroDivisorsAlone()
    {
        var context = NodeContext.CurrentRoot;
        var x = new FunctionParameter<int>(context, null);
        var y = new FunctionParameter<float>(context, null, theId: 1);
        var half = new Operator<int>(context, [x, new ConstantValue<int>(2)], null, "/");
        var ratio = new Operator<float>(context, [y, y], null, "/");
        Assert.That(half.BuildSourceCode(), Does.Contain($"({x.ID} / 2)"));
        Assert.That(ratio.BuildSourceCode(), Does.Contain($"({y.ID} / {y.ID})"));
    }

    [Test]
    public void BooleanBufferLayout()
    {
        Assert.That(TypeHelpers.GetSizeInBytes<bool>(), Is.EqualTo(4));
        var context = NodeContext.CurrentRoot;
        var flag = new ShaderNode<bool>(context, "flag");
        var amount = new ShaderNode<float>(context, "amount");
        Assert.That(TypeHelpers.GetSizeInBytes(flag), Is.EqualTo(4));
        Assert.That(TypeHelpers.GetSizeInBytes((AbstractShaderNode)flag), Is.EqualTo(4));
        Assert.That(flag.Dimension(), Is.EqualTo(1));
        var layout = new DynamicStruct<GpuStruct>(context, [flag, amount], "Record", null);
        Assert.That(layout.Stride, Is.EqualTo(8));
        var fields = new Dictionary<string, AbstractShaderNode> { ["flag"] = flag, ["amount"] = amount };
        Assert.That(new DynamicStruct<GpuStruct>(context, fields, null).Stride, Is.EqualTo(8));
    }

    [Test]
    public void BooleanArrayIncludesAllElements()
    {
        var context = NodeContext.CurrentRoot;
        var flags = new StructuredBufferAttribute<GpuArray<bool>>(context, "flags", theArrayCount: 3);
        var amount = new ShaderNode<float>(context, "amount");
        Assert.That(TypeHelpers.GetSizeInBytes(flags), Is.EqualTo(4));
        Assert.That(TypeHelpers.GetSizeInBytes((AbstractShaderNode)flags), Is.EqualTo(4));
        var layout = new DynamicStruct<GpuStruct>(context, [flags, amount], "Record", null);
        Assert.That(layout.Stride, Is.EqualTo(16));
    }

    [Test]
    public void NamedFieldsPreserveArrayLengthAndAlias()
    {
        var context = NodeContext.CurrentRoot;
        var flags = new StructuredBufferAttribute<GpuArray<bool>>(context, "inputFlags", theArrayCount: 3);
        var fields = new Dictionary<string, AbstractShaderNode>
        {
            ["flags"] = flags,
            ["amount"] = new ShaderNode<float>(context, "amount")
        };
        var layout = new DynamicStruct<GpuStruct>(context, fields, null);
        Assert.That(layout.Stride, Is.EqualTo(16));
        var declaration = layout.StructList()[0];
        Assert.That(declaration, Does.Contain("bool flags[3];"));
        CompileShader($"{layout.TypeOverride} record; record.flags[2] = true; record.amount = 2.5;",
            "record.flags[2] ? record.amount : 0.0", declaration);
    }

    [Test]
    public void FixedArrayNodesExposeTheirDeclaredLength()
    {
        var context = NodeContext.CurrentRoot;
        var values = new Fuse.Array<float>(context, 4);
        var elements = new Fuse.Array<float>(context, new List<ShaderNode<float>>
        {
            new ConstantValue<float>(1f), new ConstantValue<float>(2f)
        });
        Assert.That(TypeHelpers.IsGpuArray<GpuArray<float>>(), Is.True);
        Assert.That(TypeHelpers.IsGpuArray<float>(), Is.False);
        Assert.That(TypeHelpers.IsGpuArray((AbstractShaderNode)values), Is.True);
        var fields = new Dictionary<string, AbstractShaderNode> { ["samples"] = values, ["weights"] = elements };
        var layout = new DynamicStruct<GpuStruct>(context, fields, null);
        Assert.That(layout.Stride, Is.EqualTo(24));
        var declaration = layout.StructList()[0];
        Assert.That(declaration, Does.Contain("float samples[4];"));
        Assert.That(declaration, Does.Contain("float weights[2];"));
    }

    [Test]
    public void StructArrayRequiresAFixedPositiveLength()
    {
        var context = NodeContext.CurrentRoot;
        var flags = new StructuredBufferAttribute<GpuArray<bool>>(context, "flags");
        var error = Assert.Throws<System.ArgumentException>(() =>
            new DynamicStruct<GpuStruct>(context, [flags], "Record", null));
        Assert.That(error.Message, Does.Contain("flags"));
        var fields = new Dictionary<string, AbstractShaderNode>
        {
            ["samples"] = new ShaderNode<GpuArray<float>>(context, "input")
        };
        Assert.Throws<System.ArgumentException>(() => new DynamicStruct<GpuStruct>(context, fields, null));
    }

    [TestCase("x,y,z,nx,ny,nz", 3, 4, 5)]
    [TestCase("nz,x,ny,y,nx,z", 4, 2, 0)]
    public void PlyNormalUsesComponentOffsets(string names, int nx, int ny, int nz)
    {
        var context = NodeContext.CurrentRoot;
        var value = new ConstantValue<float>(0);
        var input = new BufferInput<float>(context, new BufferTypeTracker<float>(value), value);
        Fuse.io.ply.PlyAttributes.ReadNormal(context, input, new ConstantValue<int>(12),
            names.Split(','), out var normal);

        var offsets = normal.Ins.ConvertAll(read => ((ConstantValue<int>)read.Ins[1].Ins[1]).Value);
        Assert.That(offsets, Is.EqualTo(new[] { nx, ny, nz }));
        CompileShader(normal.BuildSourceCode(), normal.ID + ".x", $"StructuredBuffer<float> {input.ID};");
    }

    [TestCase("x,y,z,f_dc_0,f_dc_1,f_dc_2")]
    [TestCase("x,y,z,nx,ny,opacity")]
    [TestCase("x,y,z,nxx,ny,nz")]
    public void MissingPlyNormalDoesNotReadTheBuffer(string names)
    {
        var context = NodeContext.CurrentRoot;
        var value = new ConstantValue<float>(0);
        var input = new BufferInput<float>(context, new BufferTypeTracker<float>(value), value);
        Fuse.io.ply.PlyAttributes.ReadNormal(context, input, new ConstantValue<int>(0),
            names.Split(','), out var normal);

        Assert.That(normal, Is.TypeOf<ConstantValue<Vector3>>());
        Assert.That(((ConstantValue<Vector3>)normal).Value, Is.EqualTo(Vector3.Zero));
        Assert.That(normal.Ins, Is.Empty);
    }

    [TestCase("If")]
    [TestCase("For")]
    [TestCase("While")]
    [TestCase("Grid3D")]
    public void SiblingRegionsEachDeclareTheirSharedExpression(string region)
    {
        var context = NodeContext.CurrentRoot;
        var check = new ConstantValue<bool>(false);
        var shared = new Fuse.Not(context, check);
        var globals = "";

        Group Block(AbstractShaderNode expression)
        {
            switch (region)
            {
                case "If":
                    return new IfGroup(context, check, [expression]);
                case "While":
                    return new WhileGroup(context, check, [expression]);
                case "For":
                    var start = new ConstantValue<int>(0);
                    var end = new ConstantValue<int>(2);
                    var loop = new ForRegion(context, start, end, false, false, 0, [], [], [], []);
                    return new ForGroup(context, loop, start, end, false, false, 0, [expression]);
                case "Grid3D":
                    var cell = new ConstantValue<Int3>(new Int3(0));
                    var size = new ConstantValue<Int3>(new Int3(2));
                    var pair = new ConstantValue<Int2>(new Int2(0));
                    var buffer = new BufferInput<Int2>(context, new BufferTypeTracker<Int2>(pair), pair);
                    var grid = new Grid3DRegion(context, cell, size, buffer, buffer, [], [], [], []);
                    globals = $"StructuredBuffer<int2> {buffer.ID}; struct Streams {{ uint3 DispatchThreadId; }}; Streams streams;";
                    return new Grid3DGroup(context, grid, cell, size, buffer, buffer, [expression]);
                default:
                    throw new System.ArgumentOutOfRangeException(nameof(region));
            }
        }

        var left = Block(shared);
        var right = Block(new DeclareValue<bool>(context, shared));
        var code = new Group(context, [left, right]).BuildSourceCode();
        var declaration = $"bool {shared.ID} ";
        Assert.That(code.Split(declaration).Length - 1, Is.EqualTo(2), code);
        CompileShader(code, "1", globals);

        // A declaration in the enclosing scope is visible in both branches.
        code = new Group(context, [shared, left, right]).BuildSourceCode();
        Assert.That(code.Split(declaration).Length - 1, Is.EqualTo(1), code);
        CompileShader(code, "1", globals);
    }

    [Test]
    public void DelegateRegionDeclaresSharedExpressionInItsOwnFunction()
    {
        var context = NodeContext.CurrentRoot;
        var parameter = new FunctionParameter<bool>(context, null);
        var shared = new Fuse.Not(context, new ConstantValue<bool>(true));
        var region = new DelegateRegion(context, [parameter], [], [shared], [], []);
        var function = region.Functions[region.FunctionName];
        Assert.That(function, Does.Contain($"bool {shared.ID} "));
        Assert.That(function, Does.Contain($"in bool {parameter.ID}"));
        CompileShader($"{shared.BuildSourceCode()}\n{region.FunctionName}(true);", shared.ID, function);
    }

    [Test]
    public void CollisionCacheKeepsAlternatingGraphsAndEvictsLeastRecentlyUsed()
    {
        var cache = SdfCollisionCache.NewCache();
        var first = new ConstantValue<bool>(true);
        var second = new ConstantValue<bool>(true);
        var normalA = new ConstantValue<Vector3>(Vector3.UnitX);
        var normalB = new ConstantValue<Vector3>(Vector3.UnitY);
        var collidingA = new ConstantValue<bool>(true);
        var collidingB = new ConstantValue<bool>(false);

        Assert.That(SdfCollisionCache.NeedsBuild(cache, null), Is.True);
        SdfCollisionCache.Resolve(cache, null, normalA, collidingA, out _, out _);
        SdfCollisionCache.Resolve(cache, first, normalB, collidingB, out _, out _);
        for (var i = 0; i < 10; i++)
        {
            Assert.That(SdfCollisionCache.NeedsBuild(cache, null), Is.False);
            SdfCollisionCache.Resolve(cache, null, null, null, out var a, out var hitA);
            Assert.That(a, Is.SameAs(normalA));
            Assert.That(hitA, Is.SameAs(collidingA));
            SdfCollisionCache.Resolve(cache, first, null, null, out var b, out var hitB);
            Assert.That(b, Is.SameAs(normalB));
            Assert.That(hitB, Is.SameAs(collidingB));
        }

        Assert.That(SdfCollisionCache.NeedsBuild(cache, second), Is.True);
        SdfCollisionCache.Resolve(cache, second, normalA, collidingB, out _, out _);
        Assert.That(SdfCollisionCache.NeedsBuild(cache, null), Is.True);
        Assert.That(SdfCollisionCache.NeedsBuild(cache, first), Is.False);
        Assert.That(SdfCollisionCache.NeedsBuild(cache, second), Is.False);
    }

    [Test]
    public void CollisionCacheIsLocalAndRetriesIncompleteGraphs()
    {
        var cache = SdfCollisionCache.NewCache();
        var normal = new ConstantValue<Vector3>(Vector3.UnitZ);
        SdfCollisionCache.Resolve(cache, null, normal, null, out _, out _);
        Assert.That(SdfCollisionCache.NeedsBuild(cache, null), Is.True);
        SdfCollisionCache.Resolve(cache, null, normal, new ConstantValue<bool>(true), out _, out _);
        Assert.That(SdfCollisionCache.NeedsBuild(cache, null), Is.False);
        Assert.That(SdfCollisionCache.NeedsBuild(SdfCollisionCache.NewCache(), null), Is.True);
    }

    [TestCase(0f, false)]
    [TestCase(1f, true)]
    public void RegionCanCreateBooleanConstant(float value, bool expected)
    {
        var literal = AbstractCreation.AbstractConstant(typeof(ShaderNode<bool>), value);
        Assert.That(literal, Is.TypeOf<ConstantValue<bool>>());
        Assert.That(((ConstantValue<bool>)literal).Value, Is.EqualTo(expected));
    }

    [Test]
    public void FunctionInsideForCapturesLocalIndexOnceAfterExplicitArguments()
    {
        var context = NodeContext.CurrentRoot;
        using var scope = IndexNode.MakeCurrent(context);
        var index = new IndexNode(context);
        var argument = new FunctionParameter<int>(context, null);
        var expression = new SwitchNumeric<int>(context, argument, [index, new IndexNode(context)], index);
        var function = new Delegate1In1Out<int, int>(context, expression, argument);
        var call = new Invoke1In1Out<int, int>(context, function, new ConstantValue<int>(1));
        var carried = new DeclareValue<int>(context, new ConstantValue<int>(0));
        var loop = new ForRegion(context, new ConstantValue<int>(0), new ConstantValue<int>(3),
            false, false, 0, [carried], [call], [], []);
        Assert.That(index.ID, Is.EqualTo(loop.IndexName));
        Assert.That(function.Functions[function.FunctionName],
            Does.Contain($"(in int {argument.ID}, in int {index.ID})"));
        Assert.That(loop.BuildSourceCode(), Does.Contain($"{function.FunctionName}(1, {index.ID})"));
        CompileShader(loop.BuildSourceCode(), carried.ID, function.Functions[function.FunctionName]);
        var outer = new Delegate0In1Out<int>(context, (ShaderNode<int>)loop.OptionalOutputs[0], "Outer");
        Assert.That(outer.Functions[outer.FunctionName], Does.Contain($"{outer.FunctionName}()"));
    }

    [Test]
    public void NestedInvocationsForwardLoopIndex()
    {
        var context = NodeContext.CurrentRoot;
        using var scope = IndexNode.MakeCurrent(context);
        var index = new IndexNode(context);
        var inner = new Delegate0In1Out<int>(context, index, "Inner");
        var outer = new Delegate0In1Out<int>(context, new Invoke0In1Out<int>(context, inner), "Outer");
        Assert.That(inner.Functions[inner.FunctionName], Does.Contain($"(in int {index.ID})"));
        Assert.That(outer.Functions[outer.FunctionName], Does.Contain($"(in int {index.ID})"));
        Assert.That(outer.Functions[outer.FunctionName], Does.Contain($"{inner.FunctionName}({index.ID})"));
        CompileShader("", $"{outer.FunctionName}(2)",
            inner.Functions[inner.FunctionName] + outer.Functions[outer.FunctionName]);
    }

    [Test]
    public void ForRegionDeclaresWritableDefaultForMissingBooleanInput()
    {
        var context = NodeContext.CurrentRoot;
        var loop = new ForRegion(context, new ConstantValue<int>(0), new ConstantValue<int>(3),
            false, false, 0, [null], [new ConstantValue<bool>(true)], [],
            [new VL.Core.PublicAPI.BorderControlPointDescription("flag", typeof(ShaderNode<bool>), 0, false)]);
        var code = loop.BuildSourceCode();
        Assert.That(code, Does.Match(@"(?s)bool (\w+) = false;.*for\(int .*?\1 = true;"));
        CompileShader(code, loop.OptionalOutputs[0].ID);
    }

    [Test]
    public void ForRegionCarriesAndUpdatesBoolean()
    {
        var context = NodeContext.CurrentRoot;
        var seed = (ShaderNode<bool>)AbstractCreation.AbstractConstant(typeof(ShaderNode<bool>), 0);
        var carried = new DeclareValue<bool>(context, seed);
        var toggle = new Fuse.Not(context, carried);
        var loop = new ForRegion(context, new ConstantValue<int>(0), new ConstantValue<int>(3),
            false, false, 0, [carried], [toggle], [], []);
        var code = loop.BuildSourceCode();
        Assert.That(code, Does.Contain($"bool {carried.ID} = false;"));
        Assert.That(code, Does.Contain("for(int " + loop.IndexName));
        Assert.That(code, Does.Contain($"{carried.ID} = {toggle.ID};"));
        CompileShader(code, carried.ID);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void PreviewCannotChangeLiveBufferCounters(bool custom)
    {
        var context = NodeContext.CurrentRoot;
        var value = new ConstantValue<int>(3);
        var buffer = new BufferInput<int>(context, new BufferTypeTracker<int>(value), value);
        var typed = new ShaderNode<Stride.Graphics.Buffer<int>>(context, "buffer");
        var consume = new BufferConsume<int>(context, buffer, null);
        AbstractShaderNode[] unsafeNodes = [
            new DeclareValue<int>(context, consume),
            new Invoke0In1Out<int>(context, new Delegate0In1Out<int>(context, consume)),
            new TypedBufferConsume<int>(context, typed, null),
            new BufferAppend<int>(context, buffer, value),
            new TypedBufferAppend<int>(context, typed, value)
        ];
        foreach (var node in unsafeNodes)
        {
            node.SelectPreview(custom, out var viewer, out var fallback);
            Assert.That(viewer || fallback, Is.False, node.GetType().Name);
        }
        Assert.That(consume.SourceCode, Does.Contain(".Consume()"));
        value.SelectPreview(custom, out var useViewer, out var useFallback);
        Assert.That(useViewer, Is.EqualTo(custom));
        Assert.That(useFallback, Is.EqualTo(!custom));
    }

    [Test]
    public void TypedMetadataAfterCounterFlagRemainsVisible()
    {
        var node = new ShaderNode<int>(NodeContext.CurrentRoot, "node");
        node.SetProperty("flag", true);
        node.SetViewerID("view");
        Assert.That(node.PropertiesForTree<ViewerID>()["ViewerID"][0].ID, Is.EqualTo("view"));
    }

    [Test]
    public void TooltipLooksUpEachViewerOnceInGraphOrder()
    {
        var root = new ShaderNode<float>(NodeContext.CurrentRoot, "root");
        root.SetViewerID("Value");
        for (int i = 0; i < 64; i++)
        {
            var input = new ShaderNode<float>(NodeContext.CurrentRoot, $"input{i}");
            input.SetViewerID(i % 2 == 0 ? "Texture" : "Value");
            root.Ins.Add(input);
        }

        var ids = root.PropertiesForTreeList<ViewerID>();
        Assert.That(ids.Count, Is.EqualTo(65));
        var viewers = ViewerID.UniqueForPreview(ids);
        Assert.That(viewers.ConvertAll(v => v.ID), Is.EqualTo(new[] { "Value", "Texture" }));
        Assert.That(viewers[0], Is.SameAs(ids[0]));
    }

    [Test]
    public void RepeatedViewerIdReusesMetadataUntilChanged()
    {
        var node = new ShaderNode<float>(NodeContext.CurrentRoot, "node");
        node.SetViewerID("a");
        var original = node.Property["ViewerID"];
        node.SetViewerID("a");
        Assert.That(node.Property["ViewerID"], Is.SameAs(original));
        node.SetViewerID("b");
        Assert.That(node.Property["ViewerID"].Count, Is.EqualTo(1));
        Assert.That(((ViewerID)node.Property["ViewerID"][0]).ID, Is.EqualTo("b"));
    }

    private sealed class VolumeInput(int coordinates) : ShaderNode<float>(NodeContext.CurrentRoot, "volume"),
        ITextureInput, ITextureInputProvider
    {
        public ITextureInput GetTextureInput() => this;
        public string TextureID() => ID;
        public int TextureCoordinateCount() => coordinates;
        public Int3 TextureSize() => new(1, 1, 1);
    }

    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    [TestCase(3, true)]
    public void VolumeSampleOnlyReadsTexturesWithThreeCoordinates(int coordinates, bool untyped = false)
    {
        var context = NodeContext.CurrentRoot;
        var texture = new VolumeInput(coordinates);
        var sampler = new SamplerInput(context);
        var uvw = new FunctionParameter<Vector3>(context, null);
        var result = new TextureFunction<float>(context, "SampleLevel", texture,
            [sampler, uvw, new ConstantValue<int>(0)], null);
        Assert.That(result.SourceCode.Contains(".SampleLevel("), Is.EqualTo(coordinates == 3));
        Assert.That(result.Ins, Does.Contain(uvw));

        var source = $@"
            Texture{coordinates}D{(untyped ? "" : "<float>")} {texture.ID};
            SamplerState {sampler.ID};
            float4 main(float3 {uvw.ID} : TEXCOORD0) : SV_Target {{
                {result.SourceCode}
                {result.ID} = 1 - saturate({result.ID});
                return {result.ID};
            }}";
        using var compiled = SharpDX.D3DCompiler.ShaderBytecode.Compile(source, "main", "ps_5_0",
            SharpDX.D3DCompiler.ShaderFlags.WarningsAreErrors);
        Assert.That(compiled.HasErrors, Is.False, compiled.Message);
    }

    [Test]
    public void VolumeFallbackDoesNotAffectPlanarSampling()
    {
        var context = NodeContext.CurrentRoot;
        var texture = new VolumeInput(2);
        var sampler = new SamplerInput(context);
        var uv = new FunctionParameter<Vector2>(context, null);
        var result = new TextureFunction<Vector4>(context, "SampleLevel", texture,
            [sampler, uv, new ConstantValue<int>(0)], null);
        Assert.That(result.SourceCode, Does.Contain($"{texture.ID}.SampleLevel({sampler.ID}, {uv.ID}, 0)"));
    }

    [TestCase(2, "Texture2D")]
    [TestCase(3, "TextureCube")]
    public void CubeSampleKeepsTheDirectionUntilTheCubeIsReady(int coordinates, string declaration)
    {
        var context = NodeContext.CurrentRoot;
        var texture = new VolumeInput(coordinates);
        var sampler = new SamplerInput(context);
        var normal = new FunctionParameter<Vector3>(context, null);
        var result = new TextureFunction<Vector4>(context, "Sample", texture, [sampler, normal], null);
        var source = $@"
            {declaration} {texture.ID};
            SamplerState {sampler.ID};
            float4 main(float3 {normal.ID} : NORMAL) : SV_Target {{
                {result.SourceCode}
                return {result.ID};
            }}";
        using var compiled = SharpDX.D3DCompiler.ShaderBytecode.Compile(source, "main", "ps_5_0",
            SharpDX.D3DCompiler.ShaderFlags.WarningsAreErrors);
        Assert.That(compiled.HasErrors, Is.False, compiled.Message);
        Assert.That(result.Ins, Does.Contain(normal));
        if (coordinates == 3)
            Assert.That(result.SourceCode, Does.Contain($"{texture.ID}.Sample({sampler.ID}, {normal.ID});"));
        else
            Assert.That(result.SourceCode, Does.Contain($"{result.ID} = (float4)0;"));
    }

    [Test]
    public void PlanarSampleStillUsesBothTextureCoordinates()
    {
        var context = NodeContext.CurrentRoot;
        var texture = new VolumeInput(2);
        var sampler = new SamplerInput(context);
        var uv = new FunctionParameter<Vector2>(context, null);
        var result = new TextureFunction<Vector4>(context, "Sample", texture, [sampler, uv], null);
        Assert.That(result.SourceCode, Does.Contain($"{texture.ID}.Sample({sampler.ID}, {uv.ID});"));
    }

    [Test]
    public void VectorVolumeSamplesKeepAllChannels()
    {
        var context = NodeContext.CurrentRoot;
        var texture = new VolumeInput(3);
        var sampler = new SamplerInput(context);
        var uvw = new FunctionParameter<Vector3>(context, null);
        var result = new TextureFunction<Vector4>(context, "SampleLevel", texture,
            [sampler, uvw, new ConstantValue<int>(0)], null);
        Assert.That(result.SourceCode, Does.Contain($"{texture.ID}.SampleLevel({sampler.ID}, {uvw.ID}, 0);"));
    }

    [TestCase("Texture2D", "Sample")]
    [TestCase("Texture2D<float4>", "SampleLevel")]
    [TestCase("Texture2D<float>", "SampleLevel")]
    public void TextureReadsSelectLeadingChannelsAndAllowScalarBroadcast(string declaration, string function)
    {
        var context = NodeContext.CurrentRoot;
        var texture = new VolumeInput(2);
        var sampler = new SamplerInput(context);
        var uv = new FunctionParameter<Vector2>(context, null);
        var args = new List<AbstractShaderNode> { sampler, uv };
        if (function == "SampleLevel") args.Add(new ConstantValue<int>(0));
        var index = new FunctionParameter<Int2>(context, null, theId: 1);
        var factory = new NodeSubContextFactory(context);
        var red = new TextureFunction<float>(factory.NextSubContext(), function, texture, args, null);
        var rg = new TextureFunction<Vector2>(factory.NextSubContext(), function, texture, args, null);
        var rgb = new ComputeTextureGet<Int2, Vector3>(context, texture, index);
        var source = $@"
            {declaration} {texture.ID};
            SamplerState {sampler.ID};
            float4 main(float2 {uv.ID} : TEXCOORD0) : SV_Target {{
                int2 {index.ID} = int2(0, 0);
                {red.SourceCode}
                {rg.SourceCode}
                {rgb.SourceCode}
                return float4({red.ID}, {rg.ID}, {rgb.ID}.z);
            }}";
        using var compiled = SharpDX.D3DCompiler.ShaderBytecode.Compile(source, "main", "ps_5_0",
            SharpDX.D3DCompiler.ShaderFlags.WarningsAreErrors);
        Assert.That(compiled.HasErrors, Is.False, compiled.Message);
    }

    private sealed class TestTextureTracker(string element) : TextureTypeTracker(true)
    {
        protected override string DefineComputeGpuType(Stride.Graphics.Texture value) => $"RWTexture2D<{element}>";
    }

    [TestCase("float", ".x")]
    [TestCase("float2", ".xy")]
    [TestCase("half2", ".xy")]
    [TestCase("float4", "")]
    public void TextureWritesMatchTheDeclaredElementWidth(string element, string channels)
    {
        var context = NodeContext.CurrentRoot;
        var tracker = new TestTextureTracker(element);
        tracker.CheckDeclaration(null);
        var texture = new TextureInput(context, tracker);
        var index = new FunctionParameter<Int2>(context, null, theId: 1);
        var value = new FunctionParameter<Vector4>(context, null);
        var typed = new ComputeTextureSet<Int2, Vector4>(context, texture, index, value);
        var untyped = new ComputeTextureAbstractSet(context, texture, index, value);
        var assignment = $"{texture.ID}[{index.ID}] = {value.ID}{channels};";
        Assert.That(typed.SourceCode, Does.Contain(assignment));
        Assert.That(untyped.SourceCode, Does.Contain(assignment));
        var source = $@"
            {tracker.ComputeGpuType} {texture.ID};
            [numthreads(1,1,1)]
            void main() {{
                int2 {index.ID} = int2(0, 0);
                float4 {value.ID} = float4(1, 2, 3, 4);
                {typed.SourceCode}
            }}";
        using var compiled = SharpDX.D3DCompiler.ShaderBytecode.Compile(source, "main", "cs_5_0",
            SharpDX.D3DCompiler.ShaderFlags.WarningsAreErrors);
        Assert.That(compiled.HasErrors, Is.False, compiled.Message);
    }

    [Test]
    public void SumComponentIncludesEachChannelOnce()
    {
        var path = System.IO.Path.Combine(TestContext.CurrentContext.TestDirectory,
            "../../../../vl/shaders/math/FuseCoreMath.sdsl");
        var source = System.IO.File.ReadAllText(path);
        var start = source.IndexOf("float sumComponent(", System.StringComparison.Ordinal);
        var end = source.IndexOf("float minComponent(", start, System.StringComparison.Ordinal);
        var shader = source[start..end] + @"
            StructuredBuffer<float4> inputValues : register(t0);
            RWStructuredBuffer<float4> results : register(u0);
            [numthreads(1,1,1)]
            void main()
            {
                float4 v = inputValues[0];
                results[0] = float4(sumComponent(v.x), sumComponent(v.xy),
                                    sumComponent(v.xyz), sumComponent(v));
            }";
        var actual = ShaderTestRunner.RunFloat4(shader, 1, [1, -2, 4, 8]);
        Assert.That(actual, Is.EqualTo(new float[] { 1, -1, 3, 11 }));
    }

    [Test]
    public void SwitchWithoutFallbackAssignsResultForRuntimeIndex()
    {
        var context = NodeContext.CurrentRoot;
        var index = new FunctionParameter<int>(context, null);
        var node = new SwitchNumeric<int>(context, index,
            [new ConstantValue<int>(10), new ConstantValue<int>(20), new ConstantValue<int>(30)], null);
        var source = $@"
            int {index.ID};
            float4 main() : SV_Target {{
                {node.SourceCode}
                return (float){node.ID};
            }}";
        using var compiled = SharpDX.D3DCompiler.ShaderBytecode.Compile(source, "main", "ps_5_0",
            SharpDX.D3DCompiler.ShaderFlags.WarningsAreErrors);
        Assert.That(compiled.HasErrors, Is.False, compiled.Message);
        Assert.That(node.SourceCode, Does.Match($@"default:\s+{node.ID} = 0;"));
    }

    [Test]
    public void EmptySwitchUsesVectorDefault()
    {
        var node = new SwitchNumeric<Vector3>(NodeContext.CurrentRoot, new ConstantValue<int>(-1), [], null);
        Assert.That(node.SourceCode, Does.Contain($"{node.ID} = float3(0.0, 0.0, 0.0);"));
        CompileShader(node.BuildSourceCode(), $"{node.ID}.x");
    }

    [Test]
    public void SwitchUsesTypedZeroForStructWithoutRegisteredDefault()
    {
        var node = new SwitchNumeric<GpuStruct>(NodeContext.CurrentRoot, new ConstantValue<int>(1), [null], null)
            { TypeOverride = "Record" };
        CompileShader(node.BuildSourceCode(), $"{node.ID}.amount", "struct Record { float amount; };");
    }

    [Test]
    public void SwitchWithoutFallbackRetainsTypeDefaultForEmptyCase()
    {
        var node = new SwitchNumeric<int>(NodeContext.CurrentRoot, new ConstantValue<int>(1),
            [null, new ConstantValue<int>(7)], null);
        Assert.That(node.SourceCode, Does.Match(@"case 0:\s+\w+ = 0;"));
        Assert.That(node.SourceCode, Does.Match(@"case 1:\s+\w+ = 7;"));
    }

    [Test]
    public void SwitchPreservesMissingSlot()
    {
        var context = NodeContext.CurrentRoot;
        var fallback = new ConstantValue<int>(99);
        var node = new SwitchNumeric<int>(context, new ConstantValue<int>(1),
            [new ConstantValue<int>(10), null, new ConstantValue<int>(30)], fallback);
        var code = node.SourceCode;
        Assert.That(code, Does.Match(@"case 0:\s+\w+ = 10;"));
        Assert.That(code, Does.Match(@"case 1:\s+\w+ = 99;"));
        Assert.That(code, Does.Match(@"case 2:\s+\w+ = 30;"));
        Assert.That(code, Does.Match(@"default:\s+\w+ = 99;"));
        CompileShader(node.BuildSourceCode(), node.ID);
    }
}
