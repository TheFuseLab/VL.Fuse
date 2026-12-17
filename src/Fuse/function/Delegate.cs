using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Fuse.Function;
using Fuse.regions;
using Stride.Rendering.Materials;
using VL.Core;

namespace Fuse.function;

public class Delegate<T> : ShaderNode<T>, IDelegate
{
    private AbstractShaderNode _delegate;

    public Delegate(NodeContext nodeContext, AbstractShaderNode theDelegate, List<IFunctionParameter> theParameters,
        string theId = "Function", ShaderNode<T> theDefault = null) : base(nodeContext, theId, theDefault)
    {
        Parameters = theParameters ?? [];

        if (theDelegate != null) BuildFunction(theDelegate);
    }

    public List<IFunctionParameter> Parameters { get; protected init; }

    internal IReadOnlyList<IndexNode> CapturedIndices { get; private protected set; } = [];

    public sealed override IDictionary<string, string> Functions { get; protected set; }

    public virtual string FunctionName => ID;

    public static List<IFunctionParameter> GetUniqueParameters(List<IFunctionParameter> parameters)
    {
        var uniqueParams = new List<IFunctionParameter>();

        foreach (var parameter in parameters.Where(parameter => uniqueParams.All(p => p.ID != parameter.ID)))
            uniqueParams.Add(parameter);

        return uniqueParams.OrderBy(p => p.ID).ToList();
    }

    protected void BuildFunction(AbstractShaderNode theDelegate)
    {
        _delegate = theDelegate;

        // A function is declared outside the caller's loop. Pass free indices explicitly
        // while leaving indices declared by loops in the function body local.
        var arguments = BuildArguments(Parameters);
        var indices = theDelegate.ChildrenOfType<IndexNode>();
        if (indices.Count > 0)
        {
            var locals = theDelegate.ChildrenOfType<ForRegion>().Select(loop => loop.IndexName).ToHashSet();
            CapturedIndices = indices.Where(index => index.ID != "0" && !locals.Contains(index.ID))
                .DistinctBy(index => index.ID).OrderBy(index => index.ID, StringComparer.Ordinal).ToArray();
            foreach (var index in CapturedIndices)
                arguments += (arguments.Length > 0 ? ", " : "") + "in int " + index.ID;
        }

        _arguments = arguments;
        theDelegate.PropertiesForTree().ForEach(kv => AddProperties(kv.Key, kv.Value));

        // Standalone delegates are usable immediately. A surrounding shader may
        // later assign different names to this function and its captured fields.
        new CheckIdsVisitor().Visit(this, 0);
    }

    private string _arguments;

    internal override void PrepareFunctions(CheckIdsVisitor names)
    {
        if (_delegate == null) return;
        _delegate.PreOrderVisit(names);
        Functions = new Dictionary<string, string>();

        var functionValueMap = new Dictionary<string, string>
        {
            { "resultType", TypeHelpers.GetGpuType<T>() },
            { "functionName", FunctionName },
            { "arguments", _arguments },
            { "functionImplementation", _delegate.BuildSourceCode() },
            { "result", _delegate.ID }
        };
        string functionCode;
        if (TypeHelpers.IsVoidNode(_delegate))
            functionCode = @"${resultType} ${functionName}(${arguments}){
                ${functionImplementation}
            }";
        else
            functionCode = @"${resultType} ${functionName}(${arguments}){
                ${functionImplementation}
                return ${result};
            }";
        Functions.Add(FunctionName, ShaderNodesUtil.Evaluate(functionCode, functionValueMap) + Environment.NewLine);
        _delegate.FunctionMap().ForEach(kv => Functions.Add(kv));
    }

    private static string BuildArguments(List<IFunctionParameter> inputs)
    {
        inputs.Sort((a, b) => string.Compare(a.ID, b.ID, StringComparison.Ordinal));
        var usedIDs = new HashSet<string>();

        var stringBuilder = new StringBuilder();
        inputs.ForEach(input =>
        {
            if (!usedIDs.Add(input.ID)) return;
            stringBuilder.Append(input.ModifierString());
            stringBuilder.Append(' ');
            stringBuilder.Append(input.TypeName());
            stringBuilder.Append(' ');
            stringBuilder.Append(ShaderNodesUtil.FixName(input.ID));
            stringBuilder.Append(", ");
        });
        if (stringBuilder.Length > 2) stringBuilder.Remove(stringBuilder.Length - 2, 2);
        return stringBuilder.ToString();
    }

    public override void OnPassContext(ShaderGeneratorContext nodeContext)
    {
        _delegate?.CheckContext(nodeContext);
    }

    protected override string SourceTemplate()
    {
        return "";
    }
}

public class Delegate1In1Out<TIn, TOut> : Delegate<TOut>
{
    public Delegate1In1Out(NodeContext nodeContext, ShaderNode<TOut> theDelegate, FunctionParameter<TIn> theParam0,
        string theId = "Function", ShaderNode<TOut> theDefault = null) : base(nodeContext, theDelegate,
        new List<IFunctionParameter> { theParam0 }, theId, theDefault)
    {
    }
}

public class Delegate0In1Out<TOut> : Delegate<TOut>
{
    public Delegate0In1Out(NodeContext nodeContext, ShaderNode<TOut> theDelegate, string theId = "Function",
        ShaderNode<TOut> theDefault = null) : base(nodeContext, theDelegate, new List<IFunctionParameter>(), theId,
        theDefault)
    {
    }
}

public class Delegate2In1Out<TIn0, TIn1, TOut> : Delegate<TOut>
{
    public Delegate2In1Out(NodeContext nodeContext, ShaderNode<TOut> theDelegate, FunctionParameter<TIn0> theParam0,
        FunctionParameter<TIn1> theParam1, string theId = "Function", ShaderNode<TOut> theDefault = null) : base(
        nodeContext, theDelegate, new List<IFunctionParameter> { theParam0, theParam1 }, theId, theDefault)
    {
    }
}

public class Delegate3In1Out<TIn0, TIn1, TIn2, TOut> : Delegate<TOut>
{
    public Delegate3In1Out(NodeContext nodeContext, ShaderNode<TOut> theDelegate, FunctionParameter<TIn0> theParam0,
        FunctionParameter<TIn1> theParam1, FunctionParameter<TIn2> theParam2, string theId = "Function",
        ShaderNode<TOut> theDefault = null) : base(nodeContext, theDelegate,
        new List<IFunctionParameter> { theParam0, theParam1, theParam2 }, theId, theDefault)
    {
    }
}

public class Delegate4In1Out<TIn0, TIn1, TIn2, TIn3, TOut> : Delegate<TOut>
{
    public Delegate4In1Out(
        NodeContext nodeContext,
        ShaderNode<TOut> theDelegate,
        FunctionParameter<TIn0> theParam0,
        FunctionParameter<TIn1> theParam1,
        FunctionParameter<TIn2> theParam2,
        FunctionParameter<TIn3> theParam3,
        string theId = "Function", ShaderNode<TOut> theDefault = null
    ) : base(nodeContext, theDelegate, new List<IFunctionParameter> { theParam0, theParam1, theParam2, theParam3 },
        theId, theDefault)
    {
    }
}

public class Delegate5In1Out<TIn0, TIn1, TIn2, TIn3, TIn4, TOut> : Delegate<TOut>
{
    public Delegate5In1Out(
        NodeContext nodeContext,
        ShaderNode<TOut> theDelegate,
        FunctionParameter<TIn0> theParam0,
        FunctionParameter<TIn1> theParam1,
        FunctionParameter<TIn2> theParam2,
        FunctionParameter<TIn3> theParam3,
        FunctionParameter<TIn4> theParam4,
        string theId = "Function",
        ShaderNode<TOut> theDefault = null
    ) : base(nodeContext, theDelegate,
        new List<IFunctionParameter> { theParam0, theParam1, theParam2, theParam3, theParam4 }, theId, theDefault)
    {
    }
}