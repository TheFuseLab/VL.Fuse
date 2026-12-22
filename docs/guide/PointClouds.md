# Render a PLY point cloud

[Guide](../README.md) · [Node examples](../nodes/IO.md) · [All tasks](../HelpPath.md)

**Open in gamma 8** — F1 → Learn → `Render a PLY Pointcloud` → [HowTo Render a PLY Pointcloud](../../help/IO/PLY/HowTo%20Render%20a%20PLY%20Pointcloud.vl).

The tree's coordinates and its colors travel in separate attributes. A change to color normalization should leave the tree and its bounding box in exactly the same place.

![A point cloud of a tree framed by its white bounding box](images/tree.png)

## Follow the graph

1. `PlyReader (Interleaved)` reads [Tree.ply](../../resources/models/Tree.ply). The saved **Data Mode** is `CpuAndGpu`. Follow the reader to `GetBoundingBox` for the reference frame.
2. `PLYToCompute` receives the reader output and the attribute descriptions, including `PLYPosition3` and `PLYColor3`. Its output feeds both `ComputeSystem.Compute Stage` and `BufferToRenderEntity.Resource`.
3. Connect the position attribute to `Point (Effect).Position`. Follow the color attribute through division and the four-component join to `Point (Effect).Color`. The effect feeds `BufferToRenderEntity.Draw Shader`.

## Try one change

Change **Color divisor** from `255` to `510`. The RGB values entering the effect are halved. The tree gets darker and the bounding box stays fixed. Restore `255` to map this file's byte colors into the range from zero to one.

## If the result surprises you

For a missing tree, check the file path and verify that the checkout contains the binary PLY asset. A Git LFS pointer contains only a short text description. For another file, inspect its property types before reusing the divisor. Colors already stored in the unit range would become almost black if divided by 255.

## Continue

- [HowTo Transform a PLY Pointcloud](../../help/IO/PLY/HowTo%20Transform%20a%20PLY%20Pointcloud.vl) — vary the twist and inspect the trunk and outer branches.
- [HowTo Render a PLY Pointcloud Multiple Times](../../help/IO/PLY/HowTo%20Render%20a%20PLY%20Pointcloud%20Multiple%20Times.vl) — draw the same point cloud more than once.
- [Reference Gaussian Splatting](../../help/IO/Gaussian%20Splatting/Reference%20Gaussian%20Splatting.vl) — inspect the difference between splats and sprites.

[Compute and buffers](Compute.md) · [Mesh rendering](Rendering.md)
