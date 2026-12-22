# Fill and outline a rectangle

[Guide](../README.md) · [Node examples](../nodes/SDF.md) · [All tasks](../HelpPath.md)

**Open in gamma 8** — F1 → Learn → `Stroke` → [HowTo Draw a Rectangle with Fill and Stroke (2D SDF)](../../help/Signed%20Distance%20Fields/HowTo%20Draw%20a%20Rectangle%20with%20Fill%20and%20Stroke%20%282D%20SDF%29.vl).

A signed distance field (SDF) assigns a number to each position. In this example the distance is negative inside the rectangle, zero at the boundary and positive outside. Three nodes interpret that one field differently.

| Mask | Outline | Texture |
| --- | --- | --- |
| ![White interior and black exterior](images/rectangle-mask.png) | ![Thin cyan border with an empty center](images/rectangle-stroke.png) | ![Magenta fill in the texture output](images/rectangle-texture.png) |
| `ShapeSDF (2D)` | `StrokeSDF (2D)` | `RenderTexture (Fuse)` |

These are three captured outputs of the saved graph. Open the outline at full size to see its horizontal edges.

## Follow the graph

```mermaid
flowchart TD
    UV["UVSpace"] --> R["RectangleSDF"]
    R --> M["ShapeSDF (2D)"]
    R --> F["FillSDF (2D)"]
    R --> S["StrokeSDF (2D)"]
    W["Width"] --> S
    F --> T["RenderTexture (Fuse)"]
```

1. Connect `UVSpace.Output` to `RectangleSDF.~Domain`. The shape now has coordinates to evaluate.
2. Feed `RectangleSDF.Output` to the distance input of each branch. The mask classifies positions. Fill colors the interior. Stroke selects a band along the edge.
3. Follow `FillSDF (2D).Output` to `RenderTexture (Fuse).Input`. The texture has a size of `256 × 256`. The shared distance stays available to the other two branches.

## Try one change

Set **Width** from `0.06` to `0.12`. The cyan band widens. The mask and texture stay the same because neither receives Width. Restore `0.06`.

## If the result surprises you

To export the outline, connect the stroke output to the texture input on a copy. Inspect all four edges at native size. The black background in this example has alpha 1. If your composition needs transparency, supply an alpha mask and check the alpha channel separately.

## Continue

- [Explanation What is a Signed Distance Field](../../help/Introduction/Explanation%20What%20is%20a%20Signed%20Distance%20Field.vl) — inspect the distance at the center, boundary and exterior.
- [Reference Combining SDFs](../../help/Signed%20Distance%20Fields/Operations/Reference%20Combining%20SDFs.vl) — compare union and intersection, then swap the operands of a difference.
- [Reference Domain RepeatCombine](../../help/Signed%20Distance%20Fields/Domain/Reference%20Domain%20RepeatCombine.vl) — repeat a shape and compare neighboring cells.

[Texture sampling](Sampling.md) · [Raymarching](Raymarching.md)
