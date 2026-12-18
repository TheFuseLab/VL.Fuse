using System.Collections.Generic;
using Stride.Core.Mathematics;
using VL.Core;

namespace Fuse.compute;

public interface IIndexProvider
{
    public void Index(NodeContext nodeContext, out ShaderNode<Int3> theReadIndex, out ShaderNode<Int3> theWriteIndex);
}

public class DefaultIndexProvider : IIndexProvider
{
    public void Index(NodeContext nodeContext, out ShaderNode<Int3> theReadIndex, out ShaderNode<Int3> theWriteIndex)
    {
        theReadIndex = theWriteIndex = new ConstantValue<Int3>(new Int3(0, 0, 0));
    }
}

public class DispatchIdIndexProvider : IIndexProvider
{
    public void Index(NodeContext nodeContext, out ShaderNode<Int3> theReadIndex, out ShaderNode<Int3> theWriteIndex)
    {
        theReadIndex = theWriteIndex = new Semantic<Int3>(nodeContext, "DispatchThreadId");
    }
}

public class VertexIdIndexProvider : IIndexProvider
{
    public void Index(NodeContext nodeContext, out ShaderNode<Int3> theReadIndex, out ShaderNode<Int3> theWriteIndex)
    {
        var vertexId = new Semantic<int>(NodeContext.CurrentRoot, "VertexId");
        var join = new Int3Join(nodeContext, vertexId, new ConstantValue<int>(0), new ConstantValue<int>(0));
        theReadIndex = theWriteIndex = join;
    }
}

public class DynamicIndex : PassThroughNode<Int3>
{
    public bool UseReadIndex { get; }
    private IIndexProvider _indexProvider;

    public DynamicIndex(NodeContext nodeContext, IIndexProvider theIndexProvider, bool useReadIndex = false) : base(
        nodeContext, "Index")
    {
        UseReadIndex = useReadIndex;
        AddProperty("DynamicIndex", this);
        IndexProvider = theIndexProvider;
    }

    public IIndexProvider IndexProvider
    {
        get => _indexProvider;

        set
        {
            _indexProvider = value ?? new DefaultIndexProvider();
            _indexProvider.Index(NodeContext, out var readIndex, out var writeIndex);

            Input = UseReadIndex ? readIndex : writeIndex;
            SetInputs(new List<AbstractShaderNode> { Input });
        }
    }
}