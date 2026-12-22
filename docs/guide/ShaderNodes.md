# How a VL value becomes a shader expression

[Guide](../README.md) · [Node examples](../nodes/Math.md) · [All tasks](../HelpPath.md)

**Open in gamma 8** — F1 → Learn → `ShaderNode` → [Explanation What is ShaderNode](../../help/Introduction/Concepts/Explanation%20What%20is%20ShaderNode.vl).

The two additions look almost identical on the canvas. The type of the wire leaving `+` tells you what you have. A VL `Vector3` holds three numbers. A Fuse `ShaderNode<Vector3>` describes how a shader obtains three numbers when it runs. The preview interprets them as red, green and blue.

## Follow the graph

| Where | Follow | What to check |
| --- | --- | --- |
| VL side | A and B into the ordinary `+` | Read the numeric sum in VL. |
| Fuse side | The same values into `Fuse.Math.+` | VL converts the inputs to shader expressions. The output preview evaluates the expression. |
| Inspection | `+.Output` into `SourceCode.ShaderNode` | Find both inputs in `Tree`. This branch describes the expression. It does not read a pixel back from the GPU. |

The constant inputs give every invocation the same color. Replace one input with a position-dependent expression to get a different result across a surface. The meaning of “position” then depends on where the expression runs.

## Try one change

Start with A = `(1, 0, 0)` and B = `(0, 0, 1)`. The sum is magenta. Set A.X to `0.5` on both sides. Expect `(0.5, 0, 1)` on the left and less red on the right. Restore both X values to `1`.

## If the result surprises you

If the sum changes on one side only, check which A you edited. These are separate inputs. To drive several branches from one control, share the input before the branches split. When looking for a numerical answer, first decide whether you need a VL value, a shader preview or a GPU readback.

## Continue

- [Explanation Feeding values](../../help/Introduction/Concepts/Explanation%20Feeding%20values.vl) — change a shared input and follow X and Y together.
- [Reference DebugValue](../../help/General/Value/Reference%20DebugValue.vl) — format a number for inspection.
- [Explanation Compute Introduction](../../help/Introduction/Explanation%20Compute%20Introduction.vl) — inspect a value written by a compute thread using readback.

[2D distance fields](DistanceFields.md) · [Mesh rendering](Rendering.md) · [Compute and buffers](Compute.md)
