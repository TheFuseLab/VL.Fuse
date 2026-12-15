# Writing a VL.Fuse help patch

A reader should be able to open the patch, try one change, explain the result and get back to the starting point. Use English for filenames, on-canvas text and labels. Keep the exact spelling of nodes and pins so the reader can find them again.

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
- Read from top to bottom. Keep the input, the operation being taught and its result easy to follow. Use named overlays for distinct steps. Number them when execution order is difficult to see. A small reference can stand alone. Align parallel comparisons side by side.
- Label editable IOBoxes with their effect and units where relevant, such as `Particle count`, `Lifetime (s)` or `Size (px)`. Explain indices, axes, ranges and unusual defaults. Keep secondary setup inside a clearly named process when it obscures the lesson.
- Start with a useful output. For a mouse gesture, external input or warm-up, say what to do and when the result should appear. Use packaged samples and relative paths. For a numeric result, give an expected value or relation and show where to read it.

**A short experiment from the Explanation template**

> Change Width from 0.16 to 0.4. The outline grows thicker while the filled square stays the same. Restore 0.16.

The two previews share the distance field. The reader can trace Width to StrokeSDF and see why only one image changes.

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

## Review before publishing

- [ ] **Find it.** Search by node and by task. Check the title, topic and neighboring examples. Verify renamed files and relative assets in the package.
- [ ] **Read it.** Open and reload in gamma 8 at normal zoom. Check labels, wrapping, wire crossings and the first visible result. Trace the relevant pins and saved defaults.
- [ ] **Try it.** Follow the text literally, compare both states and restore the baseline. Check embedded previews as well as output windows. Have another reader repeat the experiment without coaching.
- [ ] **Run it.** Check compiler messages, runtime errors and shader warnings. Export with gamma 8 when the patch is intended to run standalone. Record any editor-only dependencies.
- [ ] **For ComputeSystem**, run on the GPU. Check pause, resume, reset and relevant changes in size or count. For a migration, compare with the original on controlled inputs. Keep visual review and numerical comparison separate.

Record the patch, gamma version, values tried, expected and observed result, and any untested steps. A successful export alone leaves the visual review open.

For a release check, export a temporary copy against the exact package under test. Pin the VL.Fuse version in the copy and confirm the resolved version in the generated project. Leave the distributed help compatible with the package that contains it.
