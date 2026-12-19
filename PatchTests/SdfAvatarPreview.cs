using System.Drawing;

namespace PatchTests;

// For the default camera in Example SDF Avatar. Stride can present its pulsing
// compilation material for several frames after the distance volume is valid.
internal sealed class SdfAvatarPreview
{
    private const int Columns = 48, Rows = 40;
    private bool[] previous;

    public bool Observe(Bitmap image)
    {
        // Sample above the floor, where the head and arms are visible.
        var mask = new bool[Columns * Rows];
        int bright = 0, changed = 0;
        for (int y = 0; y < Rows; y++)
        for (int x = 0; x < Columns; x++)
        {
            var pixel = image.GetPixel(
                (int)(image.Width * (0.35 + 0.30 * x / Columns)),
                (int)(image.Height * (0.20 + 0.30 * y / Rows)));
            int i = y * Columns + x;
            mask[i] = pixel.R > 192 && pixel.G > 192 && pixel.B > 192;
            if (mask[i]) bright++;
            if (previous != null && previous[i] != mask[i]) changed++;
        }

        // Reject blank frames and solid fills. Require a moving silhouette,
        // not just a brightness change in the compilation material.
        if (bright < mask.Length / 20 || bright > mask.Length / 2)
        {
            previous = null;
            return false;
        }

        previous = mask;
        return changed >= mask.Length / 100;
    }
}
