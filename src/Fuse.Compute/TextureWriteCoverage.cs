using System;
using System.Collections.Generic;
using Fuse.function;
using Fuse.regions;

namespace Fuse.compute;

/// <summary>Internal shader expression whose control flow always rejoins the enclosing kernel.</summary>
internal interface ITextureExpression { }

internal static class TextureWriteCoverage
{
    // Only exact built-in types with local control flow. StageAnalysis visits
    // their inputs too. Unknown nodes, arbitrary code and kernel exits fail closed.
    private static readonly HashSet<Type> LocalNodes =
    [
        typeof(Group), typeof(IfGroup), typeof(IfRegion), typeof(EmptyVoid),
        typeof(AssignValue<>), typeof(SetAbstract), typeof(DeclareValue<>),
        typeof(Output<>), typeof(AddToGraph<>), typeof(TextureAttribute<>),
        // The base ShaderNode<T> is also the empty default of an unbound index.
        typeof(ShaderNode<>), typeof(DynamicIndex), typeof(ConstantValue<>), typeof(ValueInput<>),
        typeof(TextureInput), typeof(SamplerInput), typeof(TextureFunction<>),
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

    internal static bool FallsThrough(AbstractShaderNode node)
    {
        if (node is ITextureExpression) return true;
        var type = node.GetType();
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
