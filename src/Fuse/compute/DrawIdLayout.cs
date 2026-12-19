namespace Fuse.Compute;

/// <summary>Size the DrawID buffer and decode its group coordinates with the same width.</summary>
public static class DrawIdLayout
{
    // One Int3 plus the attribute map's alignment padding. Buffer sizes are signed byte counts.
    private const int Stride = 4 * sizeof(int);

    public static void ResolveDrawIdLayout(int size, int groups, int groupSize, out int elementCount, out int width)
    {
        // A single group or an omitted width selects the original flat Size input.
        long count = groups > 1 && groupSize > 0 ? (long)groups * groupSize : size;
        elementCount = count is >= 0 and <= int.MaxValue / Stride ? (int)count : 0;
        // Fuse's integer operators map a zero width to group 0, lane 0.
        width = System.Math.Max(0, groupSize);
    }
}
