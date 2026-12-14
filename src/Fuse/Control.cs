using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Fuse.compute;
using TypeRegistry = Fuse.Types.TypeRegistry;
using VL.Core;
using VL.Stride.Shaders.ShaderFX;

namespace Fuse;

public class SwitchBoolean<T> : ResultNode<T>
{
    private readonly ShaderNode<bool> _inCheck;
    private readonly ShaderNode<T> _inFalse;
    private readonly ShaderNode<T> _inTrue;

    public SwitchBoolean(NodeContext nodeContext, ShaderNode<bool> inCheck, ShaderNode<T> inFalse, ShaderNode<T> inTrue,
        ShaderNode<T> theDefault = null) : base(nodeContext, "expression", theDefault)
    {
        var ins = new List<AbstractShaderNode> { inCheck };
        _inCheck = inCheck;
        _inFalse = inFalse;
        _inTrue = inTrue;

        if (_inFalse != null)
        {
            TypeOverride = _inFalse.TypeName();
            ins.Add(_inFalse);
        }

        if (_inTrue != null)
        {
            TypeOverride = _inTrue.TypeName();
            ins.Add(_inTrue);
        }

        if (_inFalse == null && _inTrue == null) ins.Add(null);

        SetInputs(ins);
    }

    protected override string ImplementationTemplate()
    {
        return ShaderNodesUtil.Evaluate("${check} ? ${inTrue} : ${inFalse}",
            new Dictionary<string, string>
            {
                // Use GetReference() for inlining support
                { "check", _inCheck.GetReference() },
                { "inFalse", _inFalse.GetReference() },
                { "inTrue", _inTrue.GetReference() }
            });
    }
}

public class SwitchNumeric<T> : ShaderNode<T>
{
    private new const string ShaderCode = @"
    ${resultType} ${resultName}; 
    switch(${check}){
${cases}
    }
        ";

    private readonly List<ShaderNode<T>> _cases;
    private readonly ShaderNode<int> _check;

    private readonly ShaderNode<T> _default;

    public SwitchNumeric(NodeContext nodeContext, ShaderNode<int> theCheck, IEnumerable<ShaderNode<T>> inputs,
        ShaderNode<T> theDefault) : base(nodeContext, "numericSwitch")
    {
        _check = theCheck;
        _cases = inputs.ToList();
        _default = theDefault;
        var myIns = new List<AbstractShaderNode> { _check };
        // Preserve empty case slots for indexing, but only traverse connected nodes.
        // A null graph input would disable code generation for the entire switch.
        myIns.AddRange(_cases.Where(input => input != null));
        if (theDefault != null) myIns.Add(theDefault);

        SetInputs(myIns);
    }

    private static string BuildCases(IEnumerable<AbstractShaderNode> inputs, ShaderNode<T> theDefault)
    {
        // Missing slots and out-of-range indices must use the same fallback.
        var fallback = theDefault?.ID ?? (TypeRegistry.TryGet<T>(out var type) && !string.IsNullOrEmpty(type.DefaultValue)
            ? type.DefaultValue
            : "(${resultType})0");
        var stringBuilder = new StringBuilder();
        var c = 0;
        inputs.ForEach(input =>
        {
            var switchVal = input?.ID ?? fallback;
            stringBuilder.Append("    case " + c + ":" + Environment.NewLine);
            stringBuilder.Append("        ${resultName} = " + switchVal + ";" + Environment.NewLine);
            stringBuilder.Append("        break;" + Environment.NewLine);
            c++;
        });

        stringBuilder.Append("    default:" + Environment.NewLine);
        stringBuilder.Append("        ${resultName} = " + fallback + ";" + Environment.NewLine);
        stringBuilder.Append("        break;");
        return stringBuilder.ToString();
    }

    protected override Dictionary<string, string> CreateTemplateMap()
    {
        var result = base.CreateTemplateMap();
        result["check"] = _check.ID;
        return result;
    }

    protected override string SourceTemplate()
    {
        return ShaderNodesUtil.Evaluate(ShaderCode,
            new Dictionary<string, string> { { "cases", BuildCases(_cases, _default) } });
    }
}

public class Compare<T> : ShaderNode<bool>
{
    private readonly ShaderNode<T> _a;
    private readonly ShaderNode<T> _b;
    private readonly bool _combine;

    private readonly string _operator;

    public Compare(NodeContext nodeContext, string theOperator, ShaderNode<T> theA, ShaderNode<T> theB,
        bool theAll = true) : base(nodeContext, "Assign")
    {
        _operator = theOperator;
        _a = theA;
        _b = theB;
        _combine = theAll;
        SetInputs(new List<AbstractShaderNode> { _a, _b });
    }

    protected override string GenerateDefaultSource()
    {
        return "";
    }

    protected override string SourceTemplate()
    {
        if (TypeHelpers.GetDimension<T>() == 1)
            return ShaderNodesUtil.Evaluate("${resultType} ${resultName} = ${a}${operator}${b};",
                new Dictionary<string, string>
                {
                    { "a", _a.ID },
                    { "operator", _operator },
                    { "b", _b.ID }
                });

        return ShaderNodesUtil.Evaluate("${resultType} ${resultName} = ${combine}(${a}${operator}${b});",
            new Dictionary<string, string>
            {
                { "a", _a.ID },
                { "operator", _operator },
                { "b", _b.ID },
                { "combine", _combine ? "all" : "any" }
            });
    }
}

public class Not : ResultNode<bool>
{
    private readonly ShaderNode<bool> _in;

    public Not(NodeContext nodeContext, ShaderNode<bool> theIn) : base(nodeContext, "not")
    {
        _in = theIn ?? Default;

        SetInputs(new List<AbstractShaderNode> { _in });
    }

    protected override string ImplementationTemplate()
    {
        return ShaderNodesUtil.Evaluate("!${in}",
            new Dictionary<string, string>
            {
                { "in", _in.ID }
            });
    }
}

public class SimpleKeyword : ShaderNode<GpuVoid>, IComputeVoid
{
    private readonly string _keyword;

    protected SimpleKeyword(NodeContext nodeContext, string theKeyword) : base(nodeContext, "void")
    {
        _keyword = theKeyword;
        SetInputs(new List<AbstractShaderNode> { null });
        HasFixedName = true;
    }

    protected override Dictionary<string, string> CreateTemplateMap()
    {
        return new Dictionary<string, string>();
    }

    protected override string GenerateDefaultSource()
    {
        return _keyword;
    }

    protected override string SourceTemplate()
    {
        return _keyword;
    }
}

public class EmptyVoid(NodeContext nodeContext) : SimpleKeyword(nodeContext, "");

public class ReturnVoid(NodeContext nodeContext) : SimpleKeyword(nodeContext, "return;");

public class BreakVoid(NodeContext nodeContext) : SimpleKeyword(nodeContext, "break;");

public class ContinueVoid(NodeContext nodeContext) : SimpleKeyword(nodeContext, "continue;");

public class DiscardVoid(NodeContext nodeContext) : SimpleKeyword(nodeContext, "discard;");

public class GroupMemoryBarrierWithGroupSync(NodeContext nodeContext)
    : SimpleKeyword(nodeContext, "GroupMemoryBarrierWithGroupSync();");