using System.Collections.Generic;
using System.Text;
using VL.Core;

namespace Fuse;

public class Operator<T> : ResultNode<T> where T : struct
{
    private readonly string _operator;

    public Operator(NodeContext nodeContext, IEnumerable<AbstractShaderNode> theInputs, ShaderNode<T> theDefault,
        string theOperator) : base(nodeContext, "result", theDefault)
    {
        _operator = theOperator;
        var myCheckedInputs = new List<AbstractShaderNode>();
        foreach (var myInput in theInputs) myCheckedInputs.Add(myInput ?? Default);
        SetInputs(myCheckedInputs);
    }

    private string IntegerOperation()
    {
        var result = Ins[0].GetReference();
        var unsigned = typeof(T) == typeof(uint) || typeof(T) == typeof(ushort);
        var zero = unsigned ? "0u" : "0";
        var one = unsigned ? "1u" : "1";
        for (var i = 1; i < Ins.Count; i++)
        {
            var divisor = Ins[i].GetReference();
            if (Ins[i] is ConstantValue<int> { Value: not 0 } or ConstantValue<uint> { Value: not 0 })
            {
                result = $"({result} {_operator} {divisor})";
                continue;
            }

            // HLSL may evaluate both sides of a selection. Use a nonzero divisor even
            // on inactive lanes. For a zero extent both quotient and index must be zero.
            var safe = $"({divisor} == {zero} ? {one} : {divisor})";
            result = _operator == "%"
                ? $"({result} % {safe})"
                : $"(({divisor} == {zero} ? {zero} : {result}) / {safe})";
        }
        return result;
    }

    protected override string ImplementationTemplate()
    {
        if (_operator is "/" or "%" && Ins.Count >= 2 && TypeHelpers.IsIntType<T>())
            return IntegerOperation();

        var call = new StringBuilder();
        Ins.ForEach(input =>
        {
            // Use GetReference() for inlining support
            call.Append(input.GetReference());
            call.Append(" " + _operator + " ");
        });

        if (call.Length > 3) call.Remove(call.Length - 3, 3);
        return ShaderNodesUtil.Evaluate("(${Call})", new Dictionary<string, string>
        {
            { "Call", call.ToString() }
        });
    }
}

public class AssignOperator<T> : ShaderNode<T>, IShaderWrite where T : struct
{
    private readonly AbstractShaderNode _inputA;
    AbstractShaderNode IShaderWrite.Target => _inputA;
    private readonly AbstractShaderNode _inputB;

    private readonly string _operator;

    public AssignOperator(NodeContext nodeContext, AbstractShaderNode theInputA, AbstractShaderNode theInputB,
        ShaderNode<T> theDefault, string theOperator) : base(nodeContext, "result", theDefault)
    {
        _operator = theOperator;
        _inputA = theInputA;
        _inputB = theInputB;
        SetInputs(new List<AbstractShaderNode> { theInputA, theInputB });
    }

    protected override string SourceTemplate()
    {
        return ShaderNodesUtil.Evaluate("${inputA} ${operator}= ${inputB};", new Dictionary<string, string>
        {
            { "inputA", _inputA.ID },
            { "operator", _operator },
            { "inputB", _inputB.ID }
        });
    }
}
