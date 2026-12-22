# Read a texture at a coordinate

[Guide](../README.md) · [Node examples](../nodes/Texture.md) · [All tasks](../HelpPath.md)

**Open in gamma 8** — F1 → Learn → `Sample a Texture` → [HowTo Sample a Texture](../../help/Introduction/Concepts/HowTo%20Sample%20a%20Texture.vl).

A texture supplies the data. A coordinate chooses where to read it. A mip level chooses how much detail to read. Test these independently before adding distortion.

## Follow the graph

| Input | Meaning in this example |
| --- | --- |
| `TextureIn (Fuse).Output` → `SampleLevel.Texture` | The source image. Compare the same image on the `Sample` branch. |
| `TexCoord.Output` → `SampleLevel.Texture Coords` | Normalized coordinates across the image. U increases to the right, V increases downwards. |
| `Level` → `SampleLevel.Level` | An explicit mip level. Level zero reads the finest stored image. |

Use the marker to read orientation. At `(0.25, 0.5)` it sits a quarter of the way from the left and halfway down. The mapped coordinate display uses a different convention, with the origin at the center and Y increasing upwards.

## Try one change

Leave the marker in place. Change **Level** from `5` to `0`. Look for fine features in the `SampleLevel` preview while the ordinary `Sample` branch stays unchanged. Restore `5`.

## If the result surprises you

If the image appears inverted, move the marker to `(0.75, 0.25)` and check its quadrant before changing the sampler. Restore `(0.25, 0.5)`. If different levels look identical on your own texture, check whether the source actually has mipmaps.

## Continue

- [Reference Flip UV](../../help/General/Texture/Reference%20Flip%20UV.vl) — compare UV orientation.
- [HowTo Sample Buffer](../../help/General/Buffer/HowTo%20Sample%20Buffer.vl) — use the horizontal coordinate to choose from five buffer entries.
- [HowTo Write To Texture](../../help/Compute%20System/Texture/HowTo%20Write%20To%20Texture.vl) — sample a resource written by a compute stage.

[Noise and fields](Noise.md) · [Texture compute](TextureCompute.md)
