using Stride.Core.Mathematics;

namespace Fuse.Particles;

/// <summary>
/// Keeps the graph built for a direct CheckCollision call and the one used by
/// Collision. The surrounding VL Cache owns one instance per SDF, radius and
/// inside setting. Only the enabled expression can vary between queries.
/// </summary>
public sealed class SdfCollisionCache
{
    private sealed record Entry(ShaderNode<bool> Enabled, ShaderNode<Vector3> Normal, ShaderNode<bool> Colliding);

    private Entry _recent;
    private Entry _previous;

    public static SdfCollisionCache NewCache() => new();

    private Entry Find(ShaderNode<bool> enabled)
    {
        // An unwired enable pin is a valid key. Distinct nodes with the same
        // current value can refer to different uniforms.
        if (_recent != null && ReferenceEquals(_recent.Enabled, enabled)) return _recent;
        if (_previous != null && ReferenceEquals(_previous.Enabled, enabled)) return _previous;
        return null;
    }

    public static bool NeedsBuild(SdfCollisionCache cache, ShaderNode<bool> enabled)
        => cache.Find(enabled) == null;

    public static void Resolve(SdfCollisionCache cache, ShaderNode<bool> enabled,
        ShaderNode<Vector3> newNormal, ShaderNode<bool> newColliding,
        out ShaderNode<Vector3> normal, out ShaderNode<bool> colliding)
    {
        var entry = cache.Find(enabled);
        if (entry == null)
        {
            normal = newNormal;
            colliding = newColliding;
            if (normal == null || colliding == null) return;
            entry = new Entry(enabled, normal, colliding);
        }

        if (!ReferenceEquals(cache._recent, entry))
        {
            cache._previous = cache._recent;
            cache._recent = entry;
        }

        normal = entry.Normal;
        colliding = entry.Colliding;
    }
}
