# Find a surface along a ray

[Guide](../README.md) · [Node examples](../nodes/Raymarching.md) · [All tasks](../HelpPath.md)

**Open in gamma 8** — F1 → Learn → `What is Raymarching` → [Explanation What is Raymarching](../../help/Introduction/Explanation%20What%20is%20Raymarching.vl).

A ray starts at an origin and advances along a direction. For a true signed distance field outside a surface, the distance at the current position gives a safe step toward the surface. The circle in the teaching patch shows that distance as a radius.

![The Sphere option, the ray controls and successive distance circles approaching the orange sphere](images/ray-steps.png)

## Follow the graph

1. In the interactive example, choose **Sphere**. Locate the start of the ray and the circles near the hit. As the ray approaches the surface, the steps get smaller.
2. Open [HowTo Use Raymarch (Basic)](../../help/Raymarch/HowTo%20Use%20Raymarch%20%28Basic%29.vl). Follow the distance delegate into `RayMarch (Basic).~SDF` and `Shading (Raymarch)` into `~Shading`.
3. Read the five bands from left to right. `SplitRay` exposes origin and direction. The remaining bands show hit position, surface normal and an extra cell color. Trace `SplitSurface` into the switch to see how those quantities reach the image.

## Try one change

In the first patch, keep Ray Target X at `0.06` and move **Ray Target Y** from `0.13` to `0.30`. The ray misses the sphere. Restore `0.13` and compare the final two steps.

## If the result surprises you

A flat first band in the Basic patch is expected for a camera whose rays share an origin. Check the direction and normal bands. If the surface appears clipped, narrow **Bounding Box Size X** from `3` to `1` and restore it. The trace region changes while the band positions stay fixed. For density distributed through a volume, follow the volume example instead.

## Continue

- [HowTo Shade SDF With Matcap](../../help/Raymarch/Shading/HowTo%20Shade%20SDF%20With%20Matcap.vl) — map the surface normal to a matcap lookup.
- [Reference Raymarch (Volume)](../../help/Raymarch/Volumetric/Reference%20Raymarch%20%28Volume%29.vl) — trace samples along a ray through a volume.
- [HowTo Use Raymarch (Material)](../../help/Raymarch/HowTo%20Use%20Raymarch%20%28Material%29.vl) — connect surface tracing to material shading.

[2D distance fields](DistanceFields.md) · [Fluids](Fluids.md)
