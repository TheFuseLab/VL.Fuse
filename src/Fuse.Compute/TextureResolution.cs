using Stride.Core.Mathematics;
using VL.Core;
using VL.Core.Import;
using VL.Model;

[assembly: ImportType(typeof(Fuse.compute.TextureResolution), Category = "Fuse.Compute.Experimental")]

namespace Fuse.compute;

/// <summary>Internal adapter for Resolution (Attribute). Keep the attribute reachable even
/// when its size is the only thing the shader reads.</summary>
[ProcessNode(FragmentSelection = FragmentSelection.Explicit)]
public sealed class TextureResolution
{
    private readonly NodeContext _context;
    private AbstractShaderNode _attribute;
    private ShaderNode<Int3> _fallback;
    private ShaderNode<Int3> _output;

    [Fragment(Order = 0)]
    public TextureResolution([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext) => _context = nodeContext;

    [Fragment(Order = 1)]
    public void Update(ShaderNode<Int3> fallback, AbstractShaderNode attribute, out ShaderNode<Int3> output)
    {
        if (_output == null || !ReferenceEquals(_attribute, attribute) || !ReferenceEquals(_fallback, fallback))
        {
            var c = new NodeSubContextFactory(_context);
            // VL updates the fallback for externally supplied textures and non-texture attributes.
            // A native texture stage replaces only this marker during its own compilation.
            var value = attribute is ITextureAttribute field
                ? new Size(c.NextSubContext(), fallback, field)
                : fallback;
            _output = new AddToGraph<Int3>(c.NextSubContext(), value, [attribute]);
            _attribute = attribute;
            _fallback = fallback;
        }
        output = _output;
    }

    internal sealed class Size(NodeContext context, ShaderNode<Int3> fallback, ITextureAttribute field)
        : PassThroughNode<Int3>(context, fallback, "TextureResolution"), ITextureExpression
    {
        internal ITextureAttribute Field { get; } = field;
    }
}
