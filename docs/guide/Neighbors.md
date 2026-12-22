# Connect nearby particles

[Guide](../README.md) · [Node examples](../nodes/Compute.md) · [All tasks](../HelpPath.md)

**Open in gamma 8** — F1 → Learn → `VoronoiTracking` → [Reference VoronoiTracking](../../help/Compute%20System/Neighborhood/Reference%20VoronoiTracking.vl).

The white points are the input to a search. The colored lines are its result. Keeping them in separate draw paths makes it possible to tell a change in connectivity from a change in particle count.

![White samples connected by clusters of cyan, green and magenta edges](images/neighbors.png)

## Follow the graph

1. The structured buffer stage writes positions and IDs. `DispatchThreadIdX` supplies the ID in this example.
2. `VoronoiTracking` tests previous neighbors, their neighbors and random candidates. It sorts candidates by distance. The resulting neighborhood is approximate. **RandomSamples** is `40` here.
3. `Neighbor Ids` feeds `BufferIn`. The edge path uses the IDs to find line endpoints. The separate sprite path draws the points.

With 2,500 points and at most eight neighbors per point, `IDBuffer` reserves up to **20,000 directed edge slots**. A pair can occur in both directions. Empty slots are skipped. The capacity alone cannot tell you the number of unique visible segments.

## Try one change

Lower **Max Distance** from `1` to `0.03`. Most edges should vanish while the white points remain. Restore `1`. Toggle **Show edges** to isolate the points.

## If the result surprises you

Keep the distance positive because the example also uses it to scale color. When a close pair is missing, check the distance limit, the number of slots and the candidate search separately. Raising the radius cannot guarantee that an approximate search tested a particular pair.

## Continue

- [Example Network Signals](../../help/Compute%20System/Neighborhood/Example%20Network%20Signals.vl) — propagate signals through a network.
- [HowTo Search Paths](../../help/Compute%20System/Neighborhood/HowTo%20Search%20Paths.vl) — use the connectivity to search for paths.
- [Reference Network Trails](../../help/Compute%20System/Neighborhood/Reference%20Network%20Trails.vl) — inspect trails along the network.

[Compute and buffers](Compute.md) · [Particles](Particles.md)
