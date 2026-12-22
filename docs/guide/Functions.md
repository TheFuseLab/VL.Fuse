# Read a custom function with several outputs

[Guide](../README.md) · [Node examples](../nodes/Core.md) · [All tasks](../HelpPath.md)

**Open in gamma 8** — F1 → Learn → `Custom functions` → [HowTo Use Custom Functions](../../help/General/Function/HowTo%20Use%20Custom%20Functions.vl).

Use a delegate when the caller should supply a piece of the graph, such as a distance function. Use `CustomFunction` to call shader code with a defined signature. The left side of this patch combines both techniques. The right side isolates argument direction.

## Follow the graph

Start on the right with `MinusPlus`. Read the three rows of **Result** in order. Each row has a different source even though all three are floats.

| Row | Source | At Start = 2 | At Start = 4 |
| --- | --- | ---: | ---: |
| X | Function return, twice the input | 4 | 8 |
| Y | `inout val0`, half the input | 1 | 2 |
| Z | `out val1`, negative input | −2 | −4 |

On the left, find `${DIST_FUNC}` in the template. Follow the delegate through `Cons` to see which function fills that slot. Changing the implementation there changes the distance calculation while preserving the calling graph.

## Try one change

Set **Start** from `2` to `4` on the right. Check all three rows against the table. The distance preview on the left should stay the same. Restore `2`.

## If the result surprises you

When the return value is correct but the other rows are swapped, trace the extra outputs separately. Inspect the declared argument order, `out` versus `inout`, and the type supplied by `TypeFloat`. An `inout` argument needs an initial value and carries an updated value back to the caller.

## Continue

- [HowTo Access out and InOut Parameters](../../help/General/Function/HowTo%20Access%20out%20and%20InOut%20Parameters.vl) — trace the extra outputs of SplitValue.
- [HowTo Pass Functions](../../help/General/Function/HowTo%20Pass%20Functions.vl) — switch between two functions before invoking them.
- [Explanation Dynamic Delegate](../../help/Introduction/Regions/Explanation%20Dynamic%20Delegate.vl) — compare a supplied argument with a captured value.

[Shader expressions](ShaderNodes.md) · [Raymarching](Raymarching.md)
