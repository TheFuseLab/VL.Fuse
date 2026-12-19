using Fuse.compute;
using Stride.Graphics;
using Stride.Rendering;
using VL.Core;
using VL.Core.Import;
using VL.Model;

[assembly: ImportType(typeof(StructuredBufferRenderView), Category = "Fuse.Compute.Experimental")]

namespace Fuse.compute;

/// <summary>Select the explicit mesh, direct draw graph or copied vertex view for BufferToRenderEntity.
/// A direct graph needs both Resource and Compute System. Invoke it only when Invoke Graph is true.</summary>
[ProcessNode(FragmentSelection = FragmentSelection.Explicit)]
public sealed class StructuredBufferRenderView : System.IDisposable
{
    private StructuredBufferStorage _resource;
    private readonly StructuredBufferMesh _direct;

    [Fragment(Order = 0)]
    public StructuredBufferRenderView([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext) =>
        _direct = new StructuredBufferMesh(nodeContext);

    // Keep old generated callers independent of a current VL app host.
    public StructuredBufferRenderView() : this(null) { }

    private void Select(StructuredBufferStorage resource)
    {
        if (ReferenceEquals(_resource, resource)) return;
        _resource?.DetachView();
        _resource = resource;
        _resource?.AttachView();
    }

    public void Update(StructuredBufferStorage resource, Mesh mesh,
        [Pin(Visibility = PinVisibility.Optional)] IGraphicsRendererBase computeSystem,
        out Buffer buffer, out VertexDeclaration vertexDeclaration, out bool buildMesh,
        out bool draw, bool enabled = true) =>
        Update(resource, mesh, computeSystem, false, out buffer, out vertexDeclaration, out buildMesh,
            out draw, out _, out _, out _, enabled);

    [Fragment(Order = 1)]
    public void Update(StructuredBufferStorage resource, Mesh mesh,
        [Pin(Visibility = PinVisibility.Optional)] IGraphicsRendererBase computeSystem, bool hasDrawGraph,
        out Buffer buffer, out VertexDeclaration vertexDeclaration, out bool buildMesh,
        out bool draw, out Mesh selectedMesh, out ShaderNode<GpuVoid> vertexSetup,
        out bool invokeGraph, bool enabled = true)
    {
        buffer = null;
        vertexDeclaration = null;
        selectedMesh = mesh;
        vertexSetup = null;
        invokeGraph = false;
        buildMesh = false;
        draw = enabled && mesh != null;
        var runtime = computeSystem as ComputeRuntime;
        // A draw graph needs the committed record layout before VL builds its effect.
        // Never substitute a copied view while the selected allocation is unavailable.
        if (hasDrawGraph && mesh == null)
        {
            Select(null);
            if (!enabled || resource == null || runtime == null)
            {
                _direct.Clear();
                return;
            }
            _direct.Update(runtime, resource, out selectedMesh, out _, out vertexSetup, out _, out _, out draw);
            invokeGraph = draw;
            return;
        }
        _direct.Clear();
        if (!enabled || mesh != null || resource == null ||
            (computeSystem != null && (runtime == null || !runtime.HasPrepared(resource))))
        {
            Select(null);
            return;
        }
        Select(resource);
        if (!resource.TryGetRenderBuffer(runtime, out buffer)) return;
        vertexDeclaration = resource.GetVertexDeclaration();
        buildMesh = draw = true;
    }

    public void Dispose()
    {
        _direct.Clear();
        Select(null);
    }
}
