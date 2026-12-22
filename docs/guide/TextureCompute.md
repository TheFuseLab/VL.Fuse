# Write a plane and a volume

[Guide](../README.md) · [Node examples](../nodes/Compute.md) · [All tasks](../HelpPath.md)

**Open in gamma 8** — F1 → Learn → `HowTo Write To Texture` → [HowTo Write To Texture](../../help/Compute%20System/Texture/HowTo%20Write%20To%20Texture.vl).

A texture can be storage for a computation. In this patch one stage writes a plane and another writes a volume. Both use a three-component thread position. The dimensions of the resource determine which cells exist.

## Follow the graph

| Step | Plane | Volume |
| --- | --- | --- |
| Allocate with `TextureResource` | `64 × 64 × 1`, double buffer | `64 × 64 × 64`, single buffer |
| Write with `Set` | `NoiseData` | `NoiseData3D` |
| Read with `GetTexture` and `SampleLevel` | `TexCoord` | `TexCoord` joined with Z |
| Display with `RenderTexture (Fuse)` | Entire plane | One slice |

Follow `DispatchThreadId` into the noise calculation. Each `Set.Void` feeds a `ComputeStage (Texture)`. Each `Group (ComputeStage)` pairs the stage with its resource. The two groups enter separate stage inputs on the same `ComputeSystem`.

## Try one change

Turn **Run** off. Move **Z** from `0.5` to `0.2`. The picture on the right changes even though writes have stopped. You are moving the read position through a frozen volume. The left plane stays unchanged. Restore Z to `0.5` and turn Run back on.

## If the result surprises you

The clocks keep running while the writes are paused, so noise can jump on resume. Check which control drives `ComputeSystem.Enabled` and which feeds the sampling coordinates. If a simulation reads neighboring cells from the previous step, check how the read and write resources alternate before changing the iteration count.

## Continue

- [HowTo Reaction Diffusion](../../help/Compute%20System/Texture/HowTo%20Reaction%20Diffusion.vl) — compare reaction and diffusion over multiple steps.
- [Reference ColorHistogram](../../help/Compute/Texture/Reference%20ColorHistogram.vl) — inspect the color distribution of an image.
- [HowTo Sample a Texture](../../help/Introduction/Concepts/HowTo%20Sample%20a%20Texture.vl) — isolate sampling coordinates and mip levels.

[Compute and buffers](Compute.md) · [Texture sampling](Sampling.md) · [Fluids](Fluids.md)
