# Maintaining the Fuse guide

[User guide](README.md) · [Writing help patches](HelpPatches.md) · [Node index](nodes/README.md)

## Choose where to edit

| Change | Edit |
| --- | --- |
| New example or a renamed file | Put the editable patch in `help/`. Add its task, Learn term and reversible experiment to [HelpPath](HelpPath.md). Check [Help.xml](../help/Help.xml) if the browser topics change. |
| New concept or common debugging question | Start from an existing [guide chapter](guide/DistanceFields.md) and add a row to the [guide](README.md). Keep the worked example small enough to follow one output. |
| Node name, category, wiring or teaching priority | Save the patch in gamma. Check the chapter against the saved graph, then rebuild the node pages. |
| Implementation or scheduling change | Update the relevant technical note. Link it from the chapter where the behavior is visible. |

A patch can teach more than one node. Prefer the existing patch when the experiment and the expected result are the same. Add a dedicated patch when the reader needs a different setup or a different observation.

## Chapter structure

1. **Open in gamma 8** gives the F1 Learn term and a relative link to the public patch. Include the distinguishing words of the title for similar results.
2. **Follow the graph** identifies the result, the important pins and any stage or resource boundary. Explain why the connections matter.
3. **Try one change** gives the saved value, test value, expected difference, a comparison when available and the reset value.
4. **If the result surprises you** identifies the next wire, control or resource to inspect.
5. **Continue** links to related patches with a reason to open each one.

Use the spelling of controls on the canvas. Check `Link` endpoints and IOBox values against the saved file. Test the instructions in gamma before treating an expected change as observed.

## Refresh the node index

Run from the repository root with Python 3. No gamma installation or external Python packages are needed for this step.

```sh
python docs/tools/node_index.py
python docs/tools/node_index.py --check
```

The generator reads process and operation calls in public XML help files whose saved category starts with `Fuse.`. It groups by category and name. Each patch appears once per entry. Any instance with high help priority promotes the patch to a bold link. The index includes calls in local definitions and cannot resolve overloads or confirm F1 ordering. The category labels describe the saved files.

Review the generated diff. If a whole category disappears, remove its obsolete generated page after checking the cause. The check reports stale files without writing. Run the existing `HelpCollectionTests` for task coverage and graph integrity.

## Image sources

Use an unmodified capture that answers a question in the text. Include alt text describing the useful observation. A frame from an animation illustrates a state. Compare motion in the running patch. Check the source patch, selected pin or render surface and saved controls again whenever replacing an image.

| Chapter | Capture in this guide |
| --- | --- |
| [Rectangle](guide/DistanceFields.md) | Diagnostic previews of `ShapeSDF (2D).Output`, `StrokeSDF (2D).Output` and `RenderTexture (Fuse).Texture`. |
| [Noise](guide/Noise.md) | Diagnostic previews of `Noise (2D Scalar).Output` and `Noise (3D Vector).Output`. |
| [Raymarching](guide/Raymarching.md) | Interactive ray example with Sphere selected. |
| [Compute](guide/Compute.md) | Colored sprites in the introductory compute scene. |
| [Neighborhoods](guide/Neighbors.md) | White points and the edge renderer together. |
| [Fluids](guide/Fluids.md) | Obstacle surfaces and the volume within the grid. |
| [Point clouds](guide/PointClouds.md) | The tree and its bounding box. |

The initial captures come from local gamma 8 GPU test runs against development builds. The original help files matched the guide's source patches. Pin previews used diagnostic copies with observers. Scene captures are complete render surfaces. Keep figures in `docs/guide/images/` small. This directory stores PNGs directly in Git so the guide also works in source archives. Large assets elsewhere in the repository still use Git LFS.
