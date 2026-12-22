using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using VL.Core;

namespace Fuse.compute;

public class DynamicStruct<T> : ShaderNode<T>
{
    private readonly string[] _memberNames;
    private readonly bool _isValueTuple;
    private readonly string _structName;

    private static string SanitizeStructName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name == "struct")
            return "GpuStruct";
        return name;
    }

    private static int AppendField(StringBuilder members, string name, AbstractShaderNode input)
    {
        var count = 1;
        members.Append("        ").Append(TypeHelpers.GetGpuType(input)).Append(' ').Append(name);
        if (TypeHelpers.IsGpuArray(input))
        {
            count = input switch
            {
                IStructureBufferAttribute attribute => attribute.ArrayCount,
                IGpuArrayNode array => array.Size,
                _ => 0
            };
            if (count <= 0)
                throw new ArgumentException($"Struct field '{name}' requires a positive, fixed array length.", nameof(input));
            members.Append('[').Append(count).Append(']');
        }
        members.AppendLine(";");
        return checked(TypeHelpers.GetSizeInBytes(input) * count);
    }

    public DynamicStruct(NodeContext nodeContext, IEnumerable<AbstractShaderNode> theInputs, string theName, T instance, bool addStructDefinition = true)
        : base(nodeContext, "GPUAttributeStruct")
    {
        _structName = SanitizeStructName(theName);

        const string shaderCode =
            @"    struct ${structName}{
${structMembers}
    };";
        
        var myStride = 0;
        var call = new StringBuilder();
        // Use one snapshot for the declaration and byte offsets, including one-shot iterators.
        var fields = theInputs.ToArray();
        _memberNames = fields.Select(input => input.Name).ToArray();
        foreach (var input in fields)
            myStride = checked(myStride + AppendField(call, input.Name, input));
        var structString = ShaderNodesUtil.Evaluate(shaderCode, new Dictionary<string, string>
        {
            { "structName", _structName },
            { "structMembers", call.ToString() }
        });

        if(addStructDefinition)SetProperty(Structs, structString);
        
        Stride = myStride;

        TypeOverride = _structName;

        SetInputs(fields);
    }

    public DynamicStruct(NodeContext nodeContext, Dictionary<string, AbstractShaderNode> theInputs, T instance,
        bool AddTypesToName = false, bool addStructDefinition = true) : base(nodeContext, "GPUAttributeStruct")
    {
        var _name = SanitizeStructName(TypeHelpers.GetGpuType<T>());
        Name = ShaderNodesUtil.FirstLetterToLower(_name);

        if (AddTypesToName)
            _name = theInputs.Aggregate(_name, (current, input) => current + TypeHelpers.GetGpuType(input.Value));

        _structName = _name;

        const string shaderCode =
            """
                struct ${structName}{
            ${structMembers}
                };
            """;

        var myStride = 0;
        var call = new StringBuilder();
        foreach (var kv in theInputs)
            myStride = checked(myStride + AppendField(call, kv.Key, kv.Value));

        var structString = ShaderNodesUtil.Evaluate(shaderCode, new Dictionary<string, string>
        {
            { "structName", _structName },
            { "structMembers", call.ToString() }
        });

        _isValueTuple = true;
        _memberNames = theInputs.Keys.ToArray();

        if(addStructDefinition)SetProperty(Structs, structString);
        Stride = myStride;

        TypeOverride = _structName;

        SetInputs(theInputs.Values);
    }

    public List<string> Description
    {
        get
        {
            var result = new List<string>();
            Ins.ForEach(input => result.Add(_structName + "." + TypeHelpers.GetDescription(input)));
            return result;
        }
    }

    public int Stride { get; private set; }

    // Only tightly packed, fixed-width fields can be transferred with SM5 Load/Store[1-4].
    internal bool SupportsRawAccess => Stride > 0 && Ins.All(member =>
    {
        if (TypeHelpers.IsGpuArray(member)) return false;
        var type = TypeHelpers.GetGpuType(member);
        var size = TypeHelpers.GetSizeInBytes(member);
        if (type == "float4x4") return size == 64;
        return ByteAddressAccess.Supports(type) && size == 4 * ByteAddressAccess.Dimension(type);
    });

    internal string RawTransfer(string buffer, string index, string record, bool write)
    {
        var source = new StringBuilder();
        var offset = 0;
        for (var i = 0; i < Ins.Count; i++)
        {
            var field = Ins[i];
            var type = TypeHelpers.GetGpuType(field);
            var member = $"{record}.{_memberNames[i]}";
            if (type == "float4x4")
            {
                // FBX records pack a transform immediately after one or more 32-bit fields.
                // Keep the same four rows on read and write, without inserting padding.
                for (int row = 0; row < 4; row++, offset += 16)
                {
                    var rowAddress = $"(({index}) * {Stride} + {offset})";
                    var rowMember = $"{member}[{row}]";
                    source.AppendLine(write
                        ? ByteAddressAccess.StoreAt(buffer, rowAddress, "float4", rowMember)
                        : $"{rowMember} = {ByteAddressAccess.LoadAt(buffer, rowAddress, "float4")};");
                }
                continue;
            }
            var address = $"(({index}) * {Stride} + {offset})";
            source.AppendLine(write
                ? ByteAddressAccess.StoreAt(buffer, address, type, member)
                : $"{member} = {ByteAddressAccess.LoadAt(buffer, address, type)};");
            offset += TypeHelpers.GetSizeInBytes(field);
        }
        return source.ToString();
    }

    public override void BuildChildrenSource(StringBuilder source, HashSet<AbstractShaderNode> visited, string prepend)
    {
        // A buffer layout describes types. Its fields can be bound to reads from that very buffer.
        // Emitting them here would read the element before BufferGet declares it. Value tuples
        // still need their input expressions before the member assignments below.
        if (_isValueTuple) base.BuildChildrenSource(source, visited, prepend);
    }

    protected override string SourceTemplate()
    {
        if (!_isValueTuple) return "";
        // A tuple may be constructed before a stage binds its attributes to buffer reads.
        // Resolve IDs here so that each compilation sees its own field and global bindings.
        var source = new StringBuilder().Append(_structName).AppendLine(" ${resultName};");
        for (var i = 0; i < _memberNames.Length; i++)
            source.Append("        ${resultName}.").Append(_memberNames[i]).Append(" = ").Append(Ins[i].ID).AppendLine(";");
        return source.ToString();
    }
}
