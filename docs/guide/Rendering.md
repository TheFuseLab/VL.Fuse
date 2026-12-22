# Move and shade a mesh

[Guide](../README.md) · [Node examples](../nodes/Rendering.md) · [All tasks](../HelpPath.md)

**Open in gamma 8** — F1 → Learn → `Workflow` → [Explanation Basic workflow](../../help/Introduction/Overview/Explanation%20Basic%20workflow.vl).

One scalar noise field drives the silhouette and color of a sphere. Follow the two branches to see what the shader can change at each stage.

## Follow the graph

| Branch | Wiring | Result |
| --- | --- | --- |
| Vertex | Follow `Position` and the noise-dependent scale to `xyz+w (join)`, then `DrawShaderGraph (Simple).Position`. | Vertices move relative to the center. The mesh determines how finely the silhouette can bend. |
| Pixel | Follow the color branch through `ToVector4` and `SRGBToRGB` into `DrawShaderGraph (Simple).Color`. | The shader colors visible fragments of the displaced surface. |
| Stride | Connect the graph's `Output` to `MeshRenderer.Effect Instance`. | The mesh renderer uses the generated effect. |

A shared expression can run at different sample positions in these two stages. A smooth color gradient can cover a triangle whose outline is still straight.

## Try one change

Set **Amplitude** from `2` to `0`. Expect a round, uniformly colored sphere. Restore `2`. For a test that leaves color varying, use the displacement example below and make both radius scales equal.

## If the result surprises you

If only the color changes, trace the position wire to the vertex input and check the mesh resolution. If you want Stride to handle lighting, use the material example below and follow the signals into `PBRMaterial (Fuse)`. Keep the camera and lights fixed while comparing coordinate spaces.

## Continue

- [HowTo Use noise for displacement](../../help/Noise/HowTo%20Use%20noise%20for%20displacement.vl) — set Scale B to 1 to isolate the color path.
- [HowTo Patch a Material](../../help/Material/HowTo%20Patch%20a%20Material.vl) — compare object and world space in a PBR material.
- [Explanation Transform a point, direction and normal](../../help/Math/Vector/Explanation%20Transform%20a%20point%2C%20direction%20and%20normal.vl) — check the transform of a point, tangent and normal under nonuniform scaling.
- [HowTo Use Fuse To ShaderFx](../../help/General/HowTo%20Use%20Fuse%20To%20ShaderFx.vl) — follow a Fuse expression into a ShaderFX pixel root.

[Shader expressions](ShaderNodes.md) · [Noise and fields](Noise.md) · [Raymarching](Raymarching.md)
