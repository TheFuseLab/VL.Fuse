using System;
using System.Collections.Generic;
using Fuse.ComputeSystem;
using Fuse.function;
using Fuse.regions;
using Stride.Core.Mathematics;

namespace Fuse.compute;

/// <summary>Internal shader expression whose control flow always rejoins the enclosing kernel.</summary>
internal interface ITextureExpression { }

internal struct TextureWriteCoverage
{
    private HashSet<ForGroup> _loopBodies;

    // Only exact built-in types with local control flow. StageAnalysis visits
    // their inputs too. Unknown nodes, arbitrary code and kernel exits fail closed.
    private static readonly HashSet<Type> LocalNodes =
    [
        typeof(Group), typeof(IfGroup), typeof(IfRegion), typeof(EmptyVoid),
        typeof(IndexNode),
        typeof(AssignValue<>), typeof(SetAbstract), typeof(DeclareValue<>),
        typeof(Output<>), typeof(AddToGraph<>), typeof(TextureAttribute<>),
        // The base ShaderNode<T> is also the empty default of an unbound index.
        typeof(ShaderNode<>), typeof(DynamicIndex), typeof(ConstantValue<>), typeof(ValueInput<>),
        typeof(TextureInput), typeof(SamplerInput), typeof(TextureFunction<>), typeof(ComputeTextureGet<,>),
        typeof(Compare<>), typeof(Negate<>), typeof(Operator<>), typeof(GetMember<,>),
        typeof(FloatJoinAdaptive<,,>), typeof(IntrinsicFunction<>), typeof(MixinFunction<>),
        typeof(Invoke1In1Out<,>), typeof(Delegate1In1Out<,>)
    ];

    internal static bool IsLocalTarget(AbstractShaderNode target)
    {
        if (target is ITextureAttribute { IsOverridden: false }) return true;
        // IfRegion assigns a declared local for its output on each branch.
        var type = target?.GetType();
        return type is { IsGenericType: true } && type.GetGenericTypeDefinition() == typeof(DeclareValue<>);
    }

    internal bool FallsThrough(AbstractShaderNode node)
    {
        if (node is ITextureExpression) return true;
        var type = node.GetType();
        if (type == typeof(Semantic<Int3>)) return node.Name == "DispatchThreadId";
        if (type == typeof(TemporaryAttribute<Vector3>))
            return node is TemporaryAttribute<Vector3> { Name: "ResourceScale", IsOverridden: false };

        // The pre-order walk sees the loop bounds on ForRegion and the body on
        // ForGroup. A detached ForGroup would hide its bounds from the visitor.
        if (type == typeof(ForRegion))
        {
            if (node.Ins.Count == 0 || node.Ins[^1] is not ForGroup body) return false;
            (_loopBodies ??= new(ReferenceEqualityComparer.Instance)).Add(body);
            return true;
        }
        if (type == typeof(ForGroup)) return _loopBodies?.Contains((ForGroup)node) == true;

        // Average reads a constant table of offsets. Leave mutable and groupshared
        // arrays outside the inference, even if they have the same element type.
        if (type == typeof(Fuse.Array<Vector2>) || type == typeof(Fuse.Array<Int2>) || type == typeof(Fuse.Array<Int3>))
            return node.Property.ContainsKey("ConstantArrays");
        if (type == typeof(GetItem<GpuArray<Vector2>, Vector2>) ||
            type == typeof(GetItem<GpuArray<Int2>, Int2>) || type == typeof(GetItem<GpuArray<Int3>, Int3>))
            return true;
        return LocalNodes.Contains(type.IsGenericType ? type.GetGenericTypeDefinition() : type);
    }

    // A final veto at bind time for generated inline code. The only permitted
    // return in Compute is TextureFields.Texel's guard for padded threads.
    // Helper functions above the entry point may return normally.
    internal static bool HasNoEarlyExit(string shader)
    {
        const string entry = "override void Compute()";
        const string guard = "if (any(streams.DispatchThreadId >= uint3(";
        if (string.IsNullOrEmpty(shader) || shader.Contains('#')) return false;
        int start = shader.IndexOf(entry, StringComparison.Ordinal);
        if (start < 0) return false;
        var body = shader.AsSpan(start + entry.Length).TrimStart();
        if (!body.StartsWith("{")) return false;
        body = body[1..].TrimStart();
        if (!body.StartsWith(guard)) return false;
        int first = body.IndexOf(';');
        if (first < 0 || !body[..first].EndsWith("))) return")) return false;
        body = body[(first + 1)..];
        return !body.Contains("return", StringComparison.Ordinal) &&
               !body.Contains("discard", StringComparison.Ordinal);
    }
}
