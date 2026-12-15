# Learn Fuse by example

Start with the rectangle if you want to draw something. Start with ShaderNode if you want to understand the GPU graph. Each row links to one editable patch. In gamma, press **F1**, select **Learn** and search for the distinctive words in the linked title. If a node has several versions, check its category and the pins connected in the example.

## First image and first shader

Open these in order for a short introduction. Each patch has a control you can change and restore.

| Task | Patch | What to look for |
| --- | --- | --- |
| Draw a shape with a filled interior and a separate outline | [HowTo Draw a Rectangle with Fill and Stroke (2D SDF)](../help/Signed%20Distance%20Fields/HowTo%20Draw%20a%20Rectangle%20with%20Fill%20and%20Stroke%20%282D%20SDF%29.vl) | Follow the two color branches. Which one produces the texture? |
| Compare a VL value with a GPU expression | [Explanation What is ShaderNode](../help/Introduction/Concepts/Explanation%20What%20is%20ShaderNode.vl) | Change A on both sides. Compare the numeric sum and the color. |
| Share a shader input across channels | [Explanation Feeding values](../help/Introduction/Concepts/Explanation%20Feeding%20values.vl) | Trace Shared through GPUIn to X and Y. |
| Read an image at a UV position | [HowTo Sample a Texture](../help/Introduction/Concepts/HowTo%20Sample%20a%20Texture.vl) | Compare Sample and SampleLevel at the marker. |
| Choose coordinates and output types for noise | [Explanation What are noise domain and co-domain](../help/Introduction/Explanation%20What%20are%20noise%20domain%20and%20co-domain.vl) | Compare scalar and vector outputs for the same input dimension. |
| Read the sign of a distance | [Explanation What is a Signed Distance Field](../help/Introduction/Explanation%20What%20is%20a%20Signed%20Distance%20Field.vl) | Find the center, boundary and exterior. Try a smaller radius. |

## Inspect a result

Use these when the first image surprises you. For editor tools, open the patch with its HDE references intact.

| Task | Patch | What to look for |
| --- | --- | --- |
| Choose a preview for a number, color or field | [HowTo Use Viewer](../help/General/HowTo%20Use%20Viewer.vl) | Compare the viewer inputs and find the one matching your data. |
| Control decimal precision | [Reference DebugValue](../help/General/Value/Reference%20DebugValue.vl) | Compare DebugValue with the raw GPUIn row. |
| Inspect a tooltip or a generated shader | [HowTo Use Fuse HDE](../help/General/HowTo%20Use%20Fuse%20HDE.vl) | Trace RetrieveUpstreamTooltip and inspect Shader Code and Last Error. |

## Values and coordinates

| Task | Patch | What to look for |
| --- | --- | --- |
| Convert a scalar or vector input | [HowTo Use Value Input](../help/General/Value/HowTo%20Use%20Value%20Input.vl) | Compare the first component across the four SRGBToRGB calls. |
| Reorder vector channels | [Explanation Overview Swizzle](../help/General/Value/Explanation%20Overview%20Swizzle.vl) | Read the xxy example in the node map. |
| Mirror coordinates or choose an atlas tile | [Reference Flip UV](../help/General/Texture/Reference%20Flip%20UV.vl) | Compare FlipY with the grid feeding FlipBookUV. |
| Distinguish local and world space | [Explanation What are Semantics](../help/General/Value/Explanation%20What%20are%20Semantics.vl) | Trace Position and PositionWS on the same sphere. |
| Index a small, fixed palette | [HowTo Use Constant Arrays](../help/General/Value/HowTo%20Use%20Constant%20Arrays.vl) | Match the first two indices to the two colors in Cons. |
| Read a palette from a buffer | [HowTo Sample Buffer](../help/General/Buffer/HowTo%20Sample%20Buffer.vl) | Follow Count into the index used by GetItem (Buffer). |
| Write individual vector components | [HowTo Use SetMember and SetItem](../help/General/Value/HowTo%20Use%20SetMember%20and%20SetItem.vl) | Compare SetMember on y with SetItem at index 2. |

## Decisions and loops

| Task | Patch | What to look for |
| --- | --- | --- |
| Test several conditions | [Reference Boolean Operations](../help/General/Control/Reference%20Boolean%20Operations.vl) | Compare any component with all components. |
| Choose between two values per pixel | [Reference Switch (Boolean)](../help/General/Control/Reference%20Switch%20%28Boolean%29.vl) | Follow the comparison into Fuse.Control.Switch (Boolean). |
| Choose between several colors | [Reference Switch](../help/General/Control/Reference%20Switch.vl) | Find the index that selects the default color. |
| Run part of a graph conditionally | [Explanation If Region](../help/Introduction/Regions/Explanation%20If%20Region.vl) | Compare a shader branch with a VL If. |
| Apply a command to a sampled color | [Reference Do](../help/General/Control/Reference%20Do.vl) | Follow Clip through Do. |
| Leave part of the background visible | [Reference Discard](../help/General/Control/Reference%20Discard.vl) | Find the region that runs Discard. |
| Repeat a calculation on the GPU | [Explanation For Region](../help/Introduction/Regions/Explanation%20For%20Region.vl) | Compare the code produced by ForEach with For (Fuse). |

## Functions and delegates

| Task | Patch | What to look for |
| --- | --- | --- |
| Pass an argument to a function | [Explanation Delegate](../help/Introduction/Regions/Explanation%20Delegate.vl) | Compare a direct input with the value supplied by Invoke. |
| Reuse a shape in different scenes | [Explanation Why to use a Delegate function](../help/Introduction/Regions/Explanation%20Why%20to%20use%20a%20Delegate%20function.vl) | Follow the same delegate into InTwoDee and InThreeDee. |
| Expose parameters on a dynamic call | [Explanation Dynamic Delegate](../help/Introduction/Regions/Explanation%20Dynamic%20Delegate.vl) | Compare Freq_2 on two instances of Invoke. |
| Choose a function in VL before evaluating it | [HowTo Pass Functions](../help/General/Function/HowTo%20Pass%20Functions.vl) | Control.Switch (Boolean) selects a delegate. Compare the two arithmetic expressions. |
| Implement a remap in three ways | [Explanation Implement a Function](../help/General/Function/Explanation%20Implement%20a%20Function.vl) | Use Index to compare a patch, a template and a mixin. |
| Return several values from a custom function | [HowTo Use Custom Functions](../help/General/Function/HowTo%20Use%20Custom%20Functions.vl) | Trace the return, out and inout values of MinusPlus. |
| Find a typed output in a nested function | [HowTo Access out and InOut Parameters](../help/General/Function/HowTo%20Access%20out%20and%20InOut%20Parameters.vl) | Open RayMarch (Surface) and follow the CastAs nodes inside Cache. |
| Find the shader source for a generated node | [HowTo Use MixinNodeFactory](../help/General/Function/HowTo%20Use%20MixinNodeFactory.vl) | Look up hash2 in [FuseExportedMixin.sdsl](../vl/shaders/FuseExportedMixin.sdsl). |

## Work with 2D distance fields

Return to the rectangle to render a field as a color. For the underlying sign convention, revisit the circle in the first section.

| Task | Patch | What to look for |
| --- | --- | --- |
| Choose a source shape | [Reference 2D SDF sources](../help/Signed%20Distance%20Fields/Reference%202D%20SDF%20sources.vl) | Compare the circle and ellipse before replacing the rectangle. |
| Combine two shapes | [Reference Combining SDFs](../help/Signed%20Distance%20Fields/Operations/Reference%20Combining%20SDFs.vl) | Identify which input remains after Difference. |
| Blend between shapes | [HowTo Lerp between two SDF functions](../help/Signed%20Distance%20Fields/HowTo%20Lerp%20between%20two%20SDF%20functions.vl) | Watch both pairs of shapes follow the same animated Mix. |
| Make a ring that is still a distance field | [Reference Outline](../help/Signed%20Distance%20Fields/Operations/Reference%20Outline.vl) | Compare OutlineSDF with the colored stroke in the rectangle patch. |
| Use the field in another operation | [Reference SDF Operations](../help/Signed%20Distance%20Fields/Operations/Reference%20SDF%20Operations.vl) | Trace an outline into a combination and compare the 2D and 3D sections. |
| Repeat shapes across neighboring cells | [Reference Domain RepeatCombine](../help/Signed%20Distance%20Fields/Domain/Reference%20Domain%20RepeatCombine.vl) | Freeze time and isolate the effect of Jitter. |
| Control the reach of a mask | [Reference Fall Off](../help/Signed%20Distance%20Fields/Reference%20Fall%20Off.vl) | Compare Inside, Both and Outside at one radius. |
| Drive a color blend with distance | [HowTo Use SDFs as a control source](../help/Signed%20Distance%20Fields/HowTo%20Use%20SDFs%20as%20a%20control%20source.vl) | Find the wire carrying the weight from FalloffSDF to Lerp. |

## Continue into rendering and simulation

These are follow-up examples. Start with the small graph before exploring the larger scenes. For simulations, compare new events after restoring a control. Earlier state can persist.

| Task | Patch | What to look for |
| --- | --- | --- |
| Deform and shade a mesh | [Explanation Basic workflow](../help/Introduction/Overview/Explanation%20Basic%20workflow.vl) | Follow the same noise into the vertex and pixel stages. |
| Use a Fuse expression in Stride | [HowTo Use Fuse To ShaderFx](../help/General/HowTo%20Use%20Fuse%20To%20ShaderFx.vl) | Follow ToShaderFX to Pixel Root and then MeshRenderer. |
| Trace a ray toward a surface | [Explanation What is Raymarching](../help/Introduction/Explanation%20What%20is%20Raymarching.vl) | Compare two successive step lengths. |
| Inspect thread indices | [Explanation Compute Introduction](../help/Introduction/Explanation%20Compute%20Introduction.vl) | Read global and local IDs at a group boundary. |
| Render a shared buffer | [Explanation What is ComputeSystem](../help/Introduction/Explanation%20What%20is%20ComputeSystem.vl) | Follow the resource from a compute stage to its renderer. |
| Explore particle lifetime | [HowTo Use ParticleSystem](../help/Introduction/HowTo%20Use%20ParticleSystem.vl) | Emit two bursts and compare how long they last. |
| Explore a complete GPU scene | [Reference What is Fuse](../help/Introduction/Overview/Reference%20What%20is%20Fuse.vl) | Find the texture that carries wave state between updates. |
| Follow motion through a fluid and particle system | [Example Fuse Hero Image](../help/General/Example%20Fuse%20Hero%20Image.vl) | Trace the velocity field to Texture3DForceField. |
