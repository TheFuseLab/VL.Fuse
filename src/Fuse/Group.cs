using System.Collections.Generic;
using System.Text;
using Fuse.compute;
using VL.Core;
using VL.Stride.Shaders.ShaderFX;

namespace Fuse;

public class Group : ShaderNode<GpuVoid>, IComputeVoid
{
    public Group(NodeContext nodeContext, IEnumerable<AbstractShaderNode> theInputs, string name = "Group2") : base(
        nodeContext, name)
    {
        NullInputMode = HandleNullInputMode.Remove;
        SetInputs(theInputs);
    }

    internal void BuildScopedBody(StringBuilder source, HashSet<AbstractShaderNode> enclosing, string prepend)
    {
        // Outer declarations are visible here. Declarations inside this block
        // must not suppress code generation in sibling or enclosing blocks.
        var body = new StringBuilder();
        BuildChildrenSource(body, new HashSet<AbstractShaderNode>(enclosing), prepend);
        source.Append(ShaderNodesUtil.IndentCode(body.ToString()));
    }

    protected override string SourceTemplate()
    {
        return "";
    }
}

public class Do2<T> : ShaderNode<T>, IShaderAlias
{
    private readonly ShaderNode<T> _input;
    AbstractShaderNode IShaderAlias.Source => _input;

    public Do2(NodeContext nodeContext, ShaderNode<T> theOne, IEnumerable<AbstractShaderNode> theInputs,
        string name = "Do2") : base(nodeContext, name)
    {
        NullInputMode = HandleNullInputMode.Remove;
        _input = theOne;
        var ins = new List<AbstractShaderNode>();
        foreach (var input in theInputs) ins.Add(input);
        ins.Add(theOne);
        SetInputs(ins);
    }

    public override string ID => _input.ID;

    protected override string SourceTemplate()
    {
        return "";
    }
}
