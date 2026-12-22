# Write attributes and draw a buffer

[Guide](../README.md) · [Node examples](../nodes/Compute.md) · [All tasks](../HelpPath.md)

**Open in gamma 8** — F1 → Learn → `What is ComputeSystem` → [Explanation What is ComputeSystem](../../help/Introduction/Explanation%20What%20is%20ComputeSystem.vl).

Start with a cloud of sprites. Each item in a structured buffer carries a position and a color. A compute stage writes the attributes. A separate draw path reads them to display the cloud.

![Colored sprites rendered from the item positions and colors of a structured buffer](images/compute-sprites.png)

## Follow the graph

| Role | What to follow in the patch |
| --- | --- |
| Storage | `StructuredBufferResource.Output` → `ComputeStage (StructuredBuffer).Resource`. The resource determines how many records exist. |
| Write | `ItemPosition` and `ItemColor` feed the target pins of two `Set` nodes. Their sources supply positions and colors. |
| Sequence | Both `Set.Void` wires enter `Group (GpuVoid)`. Its output feeds the stage's `ShaderNode` input. |
| Schedule | The stage output enters `ComputeSystem.Compute Stage`. The order of stages determines which values later stages can read. |
| Draw | Follow `Sprite (Effect).Output` to `BufferToRenderEntity.Draw Shader` and the matching resource to the same renderer. |

`Group (GpuVoid)` sequences shader operations within a stage. `Group (ComputeStage)` groups stages and can supply their resource. Check the type of the wire when searching for Group.

## Try one change

In step 2, turn **Enabled** off on `BufferToRenderEntity`. The sprites disappear while the compute stage stays connected. Turn it back on. To pause computation instead, inspect **Enabled** on `ComputeSystem`.

## If the result surprises you

For a blank view, verify the resource used by the renderer and the two attribute names. With **External Scheduler** enabled, the caller must draw the output. A steady graph can execute every frame with **Has Changed** false. See [ComputeSystem scheduling](../ComputeSystem.md) for the rebuild rules and frame timing.

## Continue

- [Explanation Compute Introduction](../../help/Introduction/Explanation%20Compute%20Introduction.vl) — compare dispatch indices and group sizes.
- [HowTo Use Compute Buffer](../../help/Compute/Buffer/HowTo%20Use%20Compute%20Buffer.vl) — trace an indexed read, modification and write.
- [HowTo Select Elements with AppendBuffer](../../help/Compute%20System/Selection/HowTo%20Select%20Elements%20with%20AppendBuffer.vl) — distinguish allocated capacity from the number of selected items.

[Texture compute](TextureCompute.md) · [Particles](Particles.md) · [Point clouds](PointClouds.md)
