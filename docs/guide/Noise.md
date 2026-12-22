# Choose a noise domain and output

[Guide](../README.md) · [Node examples](../nodes/Noise.md) · [All tasks](../HelpPath.md)

**Open in gamma 8** — F1 → Learn → `Noise domain` → [Explanation What are noise domain and co-domain](../../help/Introduction/Explanation%20What%20are%20noise%20domain%20and%20co-domain.vl).

Choose the number of input coordinates from the space you want to sample. Choose the number of output components from the quantity you want to drive. A height over a plane needs two coordinates and one output. A flow over the same plane can use two coordinates and two outputs.

| Scalar example | Vector example |
| --- | --- |
| ![Grayscale field sampled in two dimensions](images/noise-scalar.png) | ![Three output components shown in color on a sphere and a plane](images/noise-vector.png) |
| `Noise (2D Scalar)` produces one value. | `Noise (3D Vector)` produces three components. |

These captures show two different combinations. For a comparison that keeps the domain fixed, use the two previews in the **same row** of the patch.

## Follow the graph

Read down the grid to change the domain and across it to change the output. The top row starts with X and Y. The lower row adds Z and samples a slice at `Z = 0`. In the generic `Noise` example, follow `UVSpace` and the type choices. `TypeVector2` specifies the domain and `TypeVector3` specifies the co-domain. The latter is the type of the result.

## Try one change

On the top left, change **Frequency** from `(3, 3)` to `(6, 3)`. The pattern varies faster along X. Check the right preview for an unchanged reference. Restore `(3, 3)`.

## If the result surprises you

If the pattern slides over a moving object, check the coordinates feeding the noise before adjusting frequency. Use object space for a pattern attached to the mesh and world space for an object moving through a stationary field. If you want more detail at several scales, compare octaves in the FBM patch.

## Continue

- [HowTo Patch a Material](../../help/Material/HowTo%20Patch%20a%20Material.vl) — move the same torus through object and world space.
- [HowTo Use FBM](../../help/Noise/HowTo%20Use%20FBM.vl) — compare eight octaves with one.
- [HowTo Use noise for domain distortion](../../help/Noise/HowTo%20Use%20noise%20for%20domain%20distortion.vl) — move the sample positions with another noise field.

[Mesh rendering](Rendering.md) · [Particles](Particles.md)
