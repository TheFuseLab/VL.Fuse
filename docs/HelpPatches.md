# Writing a VL.Fuse help patch

For examples used in the [user guide](README.md), follow the [guide maintenance steps](GuideMaintenance.md) when changing a name, connection, control or image. Rebuild the [node index](nodes/README.md) after changing node references or help priority.

A reader should be able to open the patch, try one change, explain the result and get back to the starting point. Use English for filenames, on-canvas text and labels. Keep the exact spelling of nodes and pins so the reader can find them again.

## Acceptance checklist for a single task

Use this checklist for Introduction, General, SDF and ComputeSystem. The [guided examples](HelpPath.md) put the same questions in learning order. Keep the teaching text in native comments so it travels with the graph.

| Check | Evidence to look for |
| --- | --- |
| Find | One recognizable task in the title or opening question. Search by everyday wording and by the actual node. Mark the teaching node with high help priority where possible. Qualify similar names by category. |
| Read | Start at the question and follow the wires to a named preview, output pin or window. Check [pin alignment and wire routing](#align-nodes-and-route-wires) in both editor themes at normal zoom. Use the theme background for groups. Keep captions clear of wires and IOBox labels. |
| Try | Give a saved value, a second value, the visible or numeric difference, an unchanged reference if available and a way back. A gallery can compare two existing cases. A code example can trace a specific argument to its result instead. |
| Verify | Check the relevant channel, sign, direction, unit or state. For thin features inspect the full output. Compare the smallest feature with the preview at normal zoom. Check alpha separately if transparency matters. |
| Continue | Point to a specific next task. Keep overlapping explanations in one place. Preserve distinct node lookups, dependencies and examples when consolidating. |

**Worked check.** In the rectangle example change Width from 0.06 to 0.12. The cyan stroke thickens. The texture still shows the magenta fill. Restore 0.06. To test a different connection, route StrokeSDF to RenderTexture on a copy. Inspect all four edges at 256 × 256. At the saved width a small thumbnail can hide the horizontal edges. The stroke has a black background with alpha 1. To obtain transparency, supply an alpha mask.

Keep a separate result for each check. Record the source revision, search surface, graph evidence, editor theme, compiler, runtime, output observations and independent task test. Mark missing evidence as untested. A successful launch alone cannot establish that a preview is clear or that a user can find the patch.

## Check node help separately from Learn

Put high help priority on a visible call in the Application canvas. For local processes, select the call when testing F1. A local definition is only meaningful in its own document. For a reusable Fuse node, also test the call in a separate patch with the installed package.

When two examples share a node, choose a distinct teaching node for each if possible. In the function examples, `CustomFunction` leads to the template and `TypeFloat` leads to the typed outputs. Give the Learn search term for the related example when it is useful. Check both destinations after editing priorities. With generated nodes, verify the editor's actual target even if the list of candidates is empty.

## See the results on one canvas

Open [HelpPreviews.vl](HelpPreviews.vl) in gamma 8 with VL.Fuse loaded. The Application canvas shows five pairs of live previews. Start with the controls on the right of each pair. The captions give the saved values. Open RectangleSample to trace the shared graph.

Keep related comparisons together when they answer one question. Here the same Width control feeds the example that shows the fill and the outline side by side. Only the outline changes. A shared control makes that relationship visible without switching documents.

## Choose a format

Start with the question a user might type into the Help Browser. Copy a template into the matching topic under `help/`. Give the file a unique, descriptive name, even across folders. Keep templates in [HelpTemplates](HelpTemplates/) and experiments in `R&D/` until they are ready to ship.

| Format and template | Reader's question | What to show |
| --- | --- | --- |
| [Reference](HelpTemplates/TEMPLATE_Reference.vl) | What does this node return? | Name the node. Show its domain, key inputs, units and output with a small working example. |
| [HowTo](HelpTemplates/TEMPLATE_HowTo.vl) | How do I get this result? | Start with a verb. Trace one reproducible task from input to output. |
| [Explanation](HelpTemplates/TEMPLATE_Explanation.vl) | Why does it work? | Compare two outcomes. Identify what they share and what changes. |
| [Example](HelpTemplates/TEMPLATE_Example.vl) | Where would I use this? | Show a complete use case and point out which part to adapt. |

The templates use one rectangle so you can compare the four teaching approaches. Replace the sample graph, instructions, values and legend together. For example, `Example Steer Particles with Optical Flow` belongs with particle simulation. A patch on emitting particles from motion needs a different title and belongs with emission. Check the existing topics in [Help.xml](../help/Help.xml) before adding a folder.

## Design the first view

- Put a short question or task above the controls. Follow it with **one experiment**. Name the control, its starting value, a second value, the visible difference and how to restore the baseline. Use the same names as the controls.
- Use native VL comments. Start with **12 pt for headings and 9 pt for body text**. Leave room for wrapping. Check at normal zoom before reducing a box. Keep paragraphs close to the relevant wire, control or preview.
- Read from top to bottom. Keep the input, the operation being taught and its result easy to follow. Align parallel comparisons side by side. Number the steps when order matters. A small reference can stand alone.
- Group distinct steps with overlays. In gamma 8 the built-in title stays gray in both themes. Keep the default fill, leave the overlay name empty and place a 12 pt VL comment inside the top edge of the group. The text will follow the theme. Check both themes at normal zoom for clipping and wires crossing the text.
- Label editable IOBoxes with their effect and units where relevant, such as `Particle count`, `Lifetime (s)` or `Size (px)`. Explain indices, axes, ranges and unusual defaults. Keep secondary setup inside a clearly named process when it obscures the lesson.
- Start with a useful output. For a mouse gesture, external input or warm-up, say what to do and when the result should appear. Use packaged samples and relative paths. For a numeric result, give an expected value or relation and show where to read it.

**A short experiment from the Explanation template**

> Change Width from 0.16 to 0.4. The outline grows thicker while the filled square stays the same. Restore 0.16.

The two previews share the distance field. The reader can trace Width to StrokeSDF and see why only one image changes.

## Align nodes and route wires

Apply this layout to new and revised help patches, their local processes and regions, and the four [templates](HelpTemplates/). Follow the main path from input to result.

1. **Size the nodes first.** Show the pins needed for the lesson. Reduce each node to the smallest width gamma allows with those pins and a readable name. Keep controls, comments and previews large enough to use at normal zoom.
2. **Line up the pins.** Left-align each vertical chain. Place an input pin or IOBox directly above the pin it feeds and an output directly below its source. Align the actual connection points. Stagger neighboring controls vertically to make room for their labels and units. When the pin and the left edge disagree, favor the straight wire.
3. **Keep direct connections short.** Use a straight vertical wire wherever possible. For a longer sideways connection, use native VL control points to leave the source vertically, cross open space on a diagonal and enter the destination vertically. Aim for about **30° from horizontal**, roughly 50 units down for 87 across. Give nearby diagonals the same slope. Use only the bends that help the reader trace the wire.
4. **Leave a clear path.** Route long runs through the gap between groups. Keep wires clear of unrelated nodes, other pins, headings, labels and previews. Minimize crossings and avoid overlapping separate wires. Move a group or adjust the angle when space is tight. Keep enough room to follow each branch at a glance.

In the [Explanation template](HelpTemplates/TEMPLATE_Explanation.vl), follow the two wires from `RectangleSDF`. The first goes straight to `FillSDF`. The second crosses to `StrokeSDF` above the comparison. The shared color and softness connections run in parallel. Each preview sits under its source.

For a layout-only edit, compare the source and destination pins of each link before and after routing. Intermediate control points describe the route. Keep node identities, pin visibility, values, dependencies and behavior unchanged. Reopen in gamma 8 and inspect the actual pin positions and labels in both themes at normal zoom.

## Make the output explain the graph

Keep a legend beside the preview or the node that opens the output window. Say what color, opacity, length or auxiliary geometry measures. Give a second cue such as a labelled boundary, a count or a comparison view where color alone would be ambiguous. Check contrast and framing at the initial scale. If a diagnostic changes the original appearance, give a way back to the original view.

| Output | Useful evidence |
| --- | --- |
| Particles | Mark the source. Relate age, speed or distance to the visualization. Explain the direction of velocity trails. |
| Texture or volume | Identify the channel or slice, axes, range and resolution. Compare before and after if the effect is subtle. |
| Selection or constraint | Mark the relevant boundary. Show the selected subset and the total, or which side of a threshold a point occupies. |

## State and ComputeSystem

Keep stage order, the shared resource and its connections visible. Label what a stage reads and writes. Make the relevant stage easy to open. Explain which controls affect new particles only, what persists and which changes rebuild a resource. Distinguish pausing updates from stopping time. Give the shortest reliable restart or reset procedure.

For Brownian motion, for example, set Strength from 0.95 to 0. Watch **new** particles stay at the source. Earlier particles keep their velocity. Restore 0.95 and follow the expanding cloud. If color represents distance, show the source and explain where the color scale ends.

## Review one task with a reader and an agent

Use one practical question for both reviews. Choose a change with a visible result and, where possible, a neighboring output that should stay the same. For a reference, a comparison of two existing cases can serve the same purpose. An optional second experiment starts after the first reset.

| Where | What belongs there |
| --- | --- |
| VL canvas | The task in everyday language, a short visible path through the relevant nodes, labeled controls and results, expected change and reset. Mention prerequisites that affect the first result. |
| Saved graph | Names, categories, links, input values, dependencies and asset paths. Read these from the file. Use `HelpFocus` on the nodes the patch teaches. |
| Search | Try the task in the reader's words and the exact node name separately. Capture missing synonyms when a useful query fails. Keep the visible instructions free of keyword lists. |
| Review record | File and revision, environment, query, selected node and pin, expected and observed behavior, reset and any unverified steps. Keep measurements tied to the build and test setup. |

### Run the review

1. **Find.** Give a reader and a fresh agent the same task without a filename, node name, previous conversation or answer key. Ask each to pick a patch and explain why it fits. Check node-based discovery separately. Record whether each search used the Help Browser, an installed package or a checkout.
2. **Trace.** The reader follows the visible connections at normal zoom. The agent identifies the file, the relevant node instance, its category, the connected pin, the saved value if present and the affected output. Ask why a similar control would give a different result.
3. **Predict.** Before running the patch, name what should change and what should stay fixed. For a simulation, specify when to observe the effect and what state to reset.
4. **Try and restore.** Work on a copy with the same dependencies and relative asset paths. Change one input, compare the outputs and restore the starting state. Check that the source stayed intact. For time-dependent output, use a repeatable observation such as a count or range.
5. **Record.** Mark each check as passed, failed or untested and give the evidence. Distinguish graph inspection, compilation, runtime behavior, rendered output and editor readability. A scripted check can verify wiring and pixels. Record an independent task pass only after a fresh participant completes it.

If a task fails, fix the first missing piece. A search miss may need a clearer title or synonym. An ambiguous control needs a label or a clearer wire. A wrong result needs a reproducible test case. Repeat the same task before widening the review.

## Keep one help patch across VL and VL Script

The [VL Script (VLS) preview at the 36th vvvv Worldwide Meetup](https://www.youtube.com/watch?v=oela-hW2TWY&t=7455s) showed another way to serialize the same VL model. The team discussed instance identity [at 2:26:24](https://www.youtube.com/watch?v=oela-hW2TWY&t=8784s), optional saving as VLS [at 2:40:07](https://www.youtube.com/watch?v=oela-hW2TWY&t=9607s) and routing to repeated pads [at 2:43:58](https://www.youtube.com/watch?v=oela-hW2TWY&t=9838s). Treat these as preview observations. The syntax and default save format may change.

**Today** the published examples use `.vl`. Keep one editable source per example. Give the graph meaningful names and native comments that explain intent. Keep the nodes being taught visible and label the outputs. A reader should be able to follow the example on the canvas and an agent should be able to trace it from the document. Check contrast and wrapping in the editor even when the text is easy to read in source form.

**For search and review**, describe the task, instance, resolved node and pins, connections, values, dependencies and expected result. Derive technical facts from the native model or the available representation. Keep XML element names, local IDs and file extensions in the reader for that format. Search results should point to the source example. Rebuild any index from that source. Avoid maintaining a second copy of the graph or handwritten VLS alongside the patch.

### First native VLS trial

Use a copy of [HowTo Draw a Rectangle with Fill and Stroke (2D SDF)](../help/Signed%20Distance%20Fields/HowTo%20Draw%20a%20Rectangle%20with%20Fill%20and%20Stroke%20%282D%20SDF%29.vl) in a build with native VLS support. Record the build and compare both representations in that same build.

1. Save through the native writer, reopen and compile. Check the three distance branches, which branch feeds the texture, the two distinct Color inputs, the saved values and the four labeled previews. Verify help priorities and discovery in the Help Browser.
2. Move a node and add a comment on the canvas. Save, then change only the outline width in script. Reopen in the editor. Check that the same instance changed and that the comment, positions, groups, routed links and preview sizes survived. Restore the width and reopen again.
3. Repeat the [reader and agent review](#review-one-task-with-a-reader-and-an-agent) with the same task and separate fresh participants for each format. Compare wrong turns, help needed, unintended edits and rendered results. Record any missing information. A shorter file alone does not demonstrate easier use.
4. Before shipping a new format, check discovery, compilation, assets and the installed package on supported gamma versions. Update [document discovery](../VLTests/PatchTests.cs), [package contents](../deployment/VL.Fuse.nuspec) and [package verification](../deployment/Pack.ps1) together if the extension changes. Check that each example appears only once in search results.

## Review before publishing

- [ ] **Find it.** Search by node and by task. Check the title, topic and neighboring examples. Verify renamed files and relative assets in the package.
- [ ] **Read it.** Open and reload in gamma 8 at normal zoom. Check labels, wrapping, wire crossings and the first visible result. Trace the relevant pins and saved defaults.
- [ ] **Check the layout.** Follow the [layout standard](#align-nodes-and-route-wires) on the main canvas and inside subpatches. Trace each branch past labels and previews. Verify pin alignment, clear bends and readable spacing in both themes.
- [ ] **Try it.** Follow the text literally, compare both states and restore the baseline. Check embedded previews as well as output windows. Have another reader repeat the experiment without coaching.
- [ ] **Run it.** Check compiler messages, runtime errors and shader warnings. Export with gamma 8 when the patch is intended to run standalone. Record any editor-only dependencies.
- [ ] **For ComputeSystem**, run on the GPU. Check pause, resume, reset and relevant changes in size or count. For a migration, compare with the original on controlled inputs. Keep visual review and numerical comparison separate.

Record the patch, gamma version, values tried, expected and observed result, and any untested steps. A successful export alone leaves the visual review open.

For a release check, export a temporary copy against the exact package under test. Pin the VL.Fuse version in the copy and confirm the resolved version in the generated project. Leave the distributed help compatible with the package that contains it.
