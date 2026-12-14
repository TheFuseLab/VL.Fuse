using System.Collections.Generic;
using System.Linq;
using Fuse.compute;
using Stride.Core.Mathematics;
using VL.Core;

namespace Fuse;

public interface ITextureInput
{
    public string TextureID();

    public Int3 TextureSize();

    /// <summary>
    /// The number of coordinates that index the texture as it is declared in the shader.
    /// </summary>
    public int TextureCoordinateCount();
}

public interface ITextureInputProvider
{
    public ITextureInput GetTextureInput();
}

public class TextureGetDimensions : ShaderNode<GpuVoid>
{
    private readonly List<AbstractShaderNode> _arguments;
    private readonly ITextureInput _texture;

    public TextureGetDimensions(NodeContext nodeContext, int dimension, ITextureInputProvider theTextureProvider,
        ShaderNode<int> mipLevel) : base(nodeContext, "textureGetDimension")
    {
        OptionalOutputs = [];

        _texture = theTextureProvider?.GetTextureInput();

        OptionalOutputs.Clear();

        _arguments = [mipLevel];
        var myInputs = new List<AbstractShaderNode> { _texture as AbstractShaderNode, mipLevel };
        var factory = new NodeSubContextFactory(NodeContext);
        for (var i = 0; i < dimension + 1; i++)
        {
            var myDeclareValue = new DeclareValue<float>(factory.NextSubContext());
            myInputs.Add(myDeclareValue);
            _arguments.Add(myDeclareValue);
            OptionalOutputs.Add(myDeclareValue);
        }

        SetInputs(myInputs);
    }

    protected override string SourceTemplate()
    {
        var result = new Dictionary<string, string>
            { { "arguments", ShaderNodesUtil.BuildArguments(_arguments) } };
        if (_texture != null) result["texture"] = _texture.TextureID();

        return ShaderNodesUtil.Evaluate("${texture}.GetDimensions(${arguments});", result);
    }
}

public class TextureFunction<T> : ShaderNode<T>
{
    private readonly List<AbstractShaderNode> _arguments;
    private readonly string _functionName;
    private readonly ITextureInput _texture;

    public TextureFunction(
        NodeContext nodeContext,
        string theFunction,
        ITextureInputProvider theTextureProvider,
        IEnumerable<AbstractShaderNode> theArguments,
        ShaderNode<T> theDefault) : base(nodeContext, "textureNode", theDefault)
    {
        _functionName = theFunction;
        _texture = theTextureProvider?.GetTextureInput();
        _arguments = theArguments.ToList();

        var ins = new List<AbstractShaderNode> { _texture as AbstractShaderNode };
        ins.AddRange(_arguments);
        SetInputs(ins);
    }

    protected override string SourceTemplate()
    {
        if (ShaderNodesUtil.HasNullValue(_arguments) || _texture == null) return GenerateDefaultSource();

        // Keep the coordinate graph and a writable result while a volume still exposes a
        // lower-dimensional placeholder. Once ready, sample all three coordinates.
        var volumeSample = _functionName == "SampleLevel" && _arguments.Count >= 3 &&
                           _arguments[1] is ShaderNode<Vector3>;
        if (volumeSample && _texture.TextureCoordinateCount() < 3)
            return "${resultType} ${resultName} = (${resultType})0;";

        // Stride declares untyped textures in pixel shaders, so a scalar density uses the red channel.
        var channel = volumeSample && typeof(T) == typeof(float) ? ".x" : "";
        return ShaderNodesUtil.Evaluate("${resultType} ${resultName} = ${texture}.${function}(${arguments})" + channel + ";",
            new Dictionary<string, string>
            {
                { "texture", _texture.TextureID() }
            });
    }

    protected override Dictionary<string, string> CreateTemplateMap()
    {
        var result = new Dictionary<string, string>
        {
            { "function", _functionName },
            { "resultName", ID },
            { "resultType", TypeName() },
            { "arguments", ShaderNodesUtil.BuildArguments(_arguments) },
            { "default", Default == null ? "" : Default.ID }
        };
        if (_texture != null) result["texture"] = _texture.TextureID();

        return result;
    }
}