using Fuse.compute;
using System.Text;
using Stride.Core.Mathematics;
using Stride.Graphics;
using Stride.Rendering;
using VL.Core;
using VL.Core.Import;
using VL.Model;
using Buffer = Stride.Graphics.Buffer;

[assembly: ImportType(typeof(StructuredBufferMesh), Category = "Fuse.Compute.Experimental")]

namespace Fuse.compute;

/// <summary>Draw one point per record. Connect Instance to the vertex shader's attribute
/// nodes or connect Vertex Setup to Sprite (Effect) to populate ordinary attribute
/// streams before the vertex and geometry graphs. No record copy is needed.</summary>
[ProcessNode(FragmentSelection = FragmentSelection.Explicit)]
public sealed class StructuredBufferMesh
{
    private readonly NodeContext _context;
    private BufferInput<GpuStruct> _read;
    private ShaderNode<GpuStruct> _instance;
    private ShaderNode<GpuVoid> _setup;
    private Mesh _mesh;

    [Fragment(Order = 0)]
    public StructuredBufferMesh([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext) =>
        _context = nodeContext;

    public void Update(IGraphicsRendererBase renderer, out Mesh mesh, out ShaderNode<GpuStruct> instance,
        out int elementCount, out int stride, out bool ready) =>
        Update(renderer, null, out mesh, out instance, out _, out elementCount, out stride, out ready);

    [Fragment(Order = 1)]
    public void Update(IGraphicsRendererBase renderer,
        [Pin(Visibility = PinVisibility.Optional)] StructuredBufferStorage resource,
        out Mesh mesh, out ShaderNode<GpuStruct> instance,
        [Pin(Visibility = PinVisibility.Optional)] out ShaderNode<GpuVoid> vertexSetup,
        out int elementCount, out int stride, out bool ready)
    {
        mesh = null;
        instance = null;
        vertexSetup = null;
        elementCount = stride = 0;
        ready = false;
        var runtime = renderer as ComputeRuntime;
        var bindings = runtime?.PreparedBindings;
        if (bindings is StageSequence sequence) bindings = sequence.At(0);
        var storage = resource ?? (bindings as StructuredBufferBindings)?.Resource;
        if (storage == null || runtime == null || !runtime.HasPrepared(storage))
        {
            Clear();
            return;
        }

        stride = storage.Stride;
        if (!storage.TryGetDirectBuffer(runtime, out var input, out elementCount))
        {
            Clear();
            return;
        }

        var buffer = input.BufferValue;
        if (!ReferenceEquals(_read?.BufferValue, buffer))
        {
            Clear();
            // Direct3D 11 cannot bind a structured buffer to the input assembler.
            // Fetch in the vertex shader instead, without copying the records.
            var contexts = new NodeSubContextFactory(_context);
            _read = new BufferInput<GpuStruct>(contexts.NextSubContext(),
                new BufferTypeTracker<GpuStruct>(input.Type, BufferType.Normal), input.Type)
                { Value = buffer, BufferType = BufferType.Normal };
            var vertex = new Semantic<uint>(contexts.NextSubContext(), "RecordIndex", true, "SV_VertexID");
            var index = new IntrinsicFunction<int>(contexts.NextSubContext(), "int", null, [vertex]);
            _instance = new BufferGet<GpuStruct>(contexts.NextSubContext(), _read, index, input.Type);
            _setup = new VertexStreams(contexts.NextSubContext(), _instance, input.Type);
            // VL.Stride's D3D11 MeshRenderer requires a nonempty input layout even
            // for SV_VertexID. One unused float is shared and disposed by the device.
            var slot = buffer.GraphicsDevice.GetOrCreateSharedData(typeof(StructuredBufferMesh),
                static device => Buffer.New(device, sizeof(float), BufferFlags.VertexBuffer));
            var declaration = new VertexDeclaration(new VertexElement("TEXCOORD", PixelFormat.R32_Float));
            _mesh = new Mesh
            {
                Draw = new MeshDraw
                {
                    PrimitiveType = PrimitiveType.PointList,
                    DrawCount = elementCount,
                    VertexBuffers = [new VertexBufferBinding(slot, declaration, 1, sizeof(float))]
                },
                BoundingBox = new BoundingBox(-Vector3.One, Vector3.One)
            };
        }

        mesh = _mesh;
        instance = _instance;
        vertexSetup = _setup;
        ready = true;
    }

    internal void Clear()
    {
        _read = null;
        _instance = null;
        _setup = null;
        _mesh = null;
    }
}

// Use the same stream declarations as StructuredBufferAttribute<T>. Stride links
// the streams read by GSMain to VSMain, so SV_VertexID stays in the vertex stage.
internal sealed class VertexStreams : ShaderNode<GpuVoid>
{
    private readonly ShaderNode<GpuStruct> _record;
    private readonly ShaderNode<GpuStruct> _layout;

    internal VertexStreams(NodeContext context, ShaderNode<GpuStruct> record, ShaderNode<GpuStruct> layout)
        : base(context, "vertexStreams")
    {
        _record = record;
        _layout = layout;
        SetInputs([record]);
        foreach (var field in layout.Ins)
            AddProperty(Streams, $"    stage stream {field.TypeName()} {field.Name} : {field.Name.ToUpperInvariant()};");
    }

    protected override string SourceTemplate()
    {
        var source = new StringBuilder();
        foreach (var field in _layout.Ins)
            source.AppendLine($"streams.{field.Name} = {_record.ID}.{field.Name};");
        return source.ToString();
    }
}
