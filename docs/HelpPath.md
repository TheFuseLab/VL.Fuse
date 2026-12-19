# Learn Fuse by example

Start with the rectangle if you want to draw something. Start with ShaderNode if you want to understand the GPU graph. Each row links to one editable patch.

In gamma 8, press **F1**, select **Learn** and enter the words in the search column. Check the linked title, since the order of results can vary with the installed packs. For `Switch Control`, choose **Switch** for the indexed version or **Switch (Boolean)** for a condition. For `SDF Operations`, choose the reference with that exact title.

Help on a selected node can lead to several examples. For instance, RectangleSDF also appears in the gallery of 2D shapes. To get straight to the outline example, search for `Stroke` in Learn.

### Find a starting point

| I want to | Start here |
| --- | --- |
| Understand the graph | [First shader](#first-image-and-first-shader) · [Inspect a result](#inspect-a-result) · [Control flow](#decisions-and-loops) · [Functions](#functions-and-delegates) |
| Design a pattern | [Color](#color-mixing-and-tone-mapping) · [Noise](#noise) · [Applications](#apply-noise) · [2D shapes](#work-with-2d-distance-fields) |
| Build a scene | [3D shapes](#choose-a-3d-distance-field) · [Transforms](#transform-points-directions-and-normals) · [Raymarching](#raymarch-surfaces-and-volumes) · [Materials](#materials-mapping-and-lighting) |
| Move data on the GPU | [Buffers](#work-with-buffers-and-compute-resources) · [ComputeSystem](#follow-data-through-computesystem) · [Neighbors](#explore-neighborhoods-and-paths) · [Textures](#explore-compute-textures-and-feedback) |
| Animate particles | [Emission](#emit-and-observe-particles) · [Forces](#particle-forces-integration-and-collisions) · [Steering](#particle-steering-fields-and-trails) · [Video motion](#optical-flow-and-particle-motion) · [Fluids](#explore-3d-fluids-and-particle-coupling) |
| Draw or import data | [Rendering](#rendering-particles-and-instances) · [Text](#fonts-glyphs-and-gpu-labels) · [Projection](#cubemaps-panoramic-slices-and-box-projections) · [Animated models](#animated-meshes-from-alembic-and-fbx) · [Point clouds](#point-clouds-and-gaussian-splatting) |

## First image and first shader

For a first shader, open **ShaderNode** and then **Feeding values**. Continue with **Value Input** below to compare input types, or skip to **Basic workflow** to see a single expression move and shade a mesh. Save the wave and fluid scenes for later.

| Task | Patch | Learn search | What to look for |
| --- | --- | --- | --- |
| Draw a shape with a filled interior and a separate outline | [HowTo Draw a Rectangle with Fill and Stroke (2D SDF)](../help/Signed%20Distance%20Fields/HowTo%20Draw%20a%20Rectangle%20with%20Fill%20and%20Stroke%20%282D%20SDF%29.vl) | `Stroke` | Follow the two color branches. Which one produces the texture? |
| Compare a VL value with a GPU expression | [Explanation What is ShaderNode](../help/Introduction/Concepts/Explanation%20What%20is%20ShaderNode.vl) | `ShaderNode` | Change the first component of A from 1 to 0.5 on both sides. Look for (0.5, 0, 1) and less red. Restore 1. |
| Share a shader input across channels | [Explanation Feeding values](../help/Introduction/Concepts/Explanation%20Feeding%20values.vl) | `Feeding values` | Change Shared from 0.25 to 0.75. In XY, X and Y increase together while Z stays at zero. Restore 0.25. |
| Read an image at a UV position | [HowTo Sample a Texture](../help/Introduction/Concepts/HowTo%20Sample%20a%20Texture.vl) | `Sample a Texture` | Move Position from (0.25, 0.5) to (0.75, 0.25) to follow the marker. Restore the position. Compare Sample with SampleLevel at Level 5 and 0, then restore 5. |
| Choose coordinates and output types for noise | [Explanation What are noise domain and co-domain](../help/Introduction/Explanation%20What%20are%20noise%20domain%20and%20co-domain.vl) | `Noise domain` | Change the top left Frequency from (3, 3) to (6, 3). Compare the horizontal spacing with the unchanged vector field. Restore (3, 3). |
| Read the sign of a distance | [Explanation What is a Signed Distance Field](../help/Introduction/Explanation%20What%20is%20a%20Signed%20Distance%20Field.vl) | `Signed distance field` | Find the center, boundary and exterior. Try a smaller radius. |

## Inspect a result

Use these when the first image surprises you. For editor tools, open the patch with its HDE references intact.

| Task | Patch | Learn search | What to look for |
| --- | --- | --- | --- |
| Choose a preview for a number, color or field | [HowTo Use Viewer](../help/General/HowTo%20Use%20Viewer.vl) | `Viewer` | Use DebugValue for digits and ColorViewer for channels. Change SphereSDF Radius from 0.53 to 0.3. Only the sphere shrinks. Restore 0.53. |
| Control decimal precision | [Reference DebugValue](../help/General/Value/Reference%20DebugValue.vl) | `DebugValue` | Change Fractional Digits from 3 to 2 above the first preview. Read 1.97 and restore 3. |
| Inspect a tooltip or a generated shader | [HowTo Use Fuse HDE](../help/General/HowTo%20Use%20Fuse%20HDE.vl) | `HDE` | Follow ColorViewer to Texture and Shader Code. Check Last Error. Compare the type from RetrieveUpstreamTooltip with the circle branch. |
| Detect an invalid vector and replace it | [HowTo Check For NaN](../help/Math/HowTo%20Check%20For%20NaN.vl) | `Check For NaN` | Change Y from -1 to 1 before Sqrt. IsNaN turns black. CheckNAN changes from the red fallback to cyan. Restore -1. |
| Read particle positions and IDs from the same buffer | [HowTo Debug Buffers](../help/Particles/General/HowTo%20Debug%20Buffers.vl) | `Debug Buffers` | Find Element Count in the Debug buffers group. At 5, each column has 20 entries. Read XYZ from Float32 and every fourth entry from Int32 for IDs 0 through 4. |

## Values and coordinates

Start with Swizzle to read channels, then SetMember and SetItem to write them. For texture coordinates, compare the flat UV previews before tracing TexCoord on a mesh. For palettes, start with two fixed colors before reading a buffer. For F1 on a node, choose Position or PositionWS for the sphere example. TexCoord can open HowTo Sample a Texture.

| Task | Patch | Learn search | What to look for |
| --- | --- | --- | --- |
| Convert a scalar or vector input | [HowTo Use Value Input](../help/General/Value/HowTo%20Use%20Value%20Input.vl) | `Value input` | Each SRGBToRGB input starts at 0.5. Change Float32 to 1. Only the scalar output should change. Restore 0.5. |
| Reorder vector channels | [Explanation Overview Swizzle](../help/General/Value/Explanation%20Overview%20Swizzle.vl) | `Swizzle` | Change X from 0.2 to 0.6. With xxy the first two rows change together. The last stays at 0.8. Restore 0.2. |
| Write individual vector components | [HowTo Use SetMember and SetItem](../help/General/Value/HowTo%20Use%20SetMember%20and%20SetItem.vl) | `SetMember` | Set New y to 0.7. Read (0.7, 0.2) at yz. At Index 1, GetItem reads 0.7 too. Restore Index to 0 and New y to 0.2. |
| Mirror coordinates or choose an atlas tile | [Reference Flip UV](../help/General/Texture/Reference%20Flip%20UV.vl) | `Flip UV` | Find the black corner in TexCoord, FlipY and Flip. It moves from top left to bottom left to bottom right. Change Tiles from 7 to 3, then restore 7. |
| Distinguish local and world space | [Explanation What are Semantics](../help/General/Value/Explanation%20What%20are%20Semantics.vl) | `Semantics` | Connect + to Position on DrawShaderGraph. Compare Position, + and PositionWS at Color. The last two look alike here. Restore Position and Sample. |
| Index a small, fixed palette | [HowTo Use Constant Arrays](../help/General/Value/HowTo%20Use%20Constant%20Arrays.vl) | `Constant arrays` | Change the red swatch in Cons to blue. Only the right half of the first preview changes. Restore red. Keep Color count at 2. |
| Read a palette from a buffer | [HowTo Sample Buffer](../help/General/Buffer/HowTo%20Sample%20Buffer.vl) | `Sample buffer` | Compare the five colors with the five bands. TexCoord X selects entries 0 through 4 with GetItem (Buffer). The last valid index is Count minus one. |

## Decisions and loops

Use a comparison to build a condition. Switch selects a value. If (Fuse) puts a branch in the shader, so it can also guard a write or a Discard command. A VL If chooses which expression goes into the shader.

For a direct comparison, set Threshold to 0.3 in both Switch (Boolean) and If Region. Both masks turn white to the right of the same boundary. Inspect SourceCode in If Region to see how the branch is expressed. Restore 0.6 in Switch (Boolean) and 0.65 in If Region.

| Task | Patch | Learn search | What to look for |
| --- | --- | --- | --- |
| Test several conditions | [Reference Boolean Operations](../help/General/Control/Reference%20Boolean%20Operations.vl) | `Boolean operations` | Turn All on. The right comparison now requires both X and Y to pass and matches the left mask. Restore false. |
| Use a threshold to split a mask into black and white | [Reference Switch (Boolean)](../help/General/Control/Reference%20Switch%20%28Boolean%29.vl) | `Switch Boolean` | Change Threshold from 0.6 to 0.3 to widen the white band. Restore 0.6. |
| Choose a stripe color by index and set a fallback | [Reference Switch](../help/General/Control/Reference%20Switch.vl) | `Switch Control` | Index 3 selects the cyan default. Change Scale from 4 to 3 to remove that band. Restore 4. |
| Run part of a graph conditionally | [Explanation If Region](../help/Introduction/Regions/Explanation%20If%20Region.vl) | `Introduction If Region` | Toggle the VL Condition off. Tree changes from 1 - 1 to 1 + 1. Restore true. Compare with the shader if on the left. |
| Apply a command to a sampled color | [Reference Do](../help/General/Control/Reference%20Do.vl) | `General Do` | Compare the original sample with the result of Do. Clip removes negative noise values. In the lower example If runs Discard for positive values. |
| Leave part of the background visible | [Reference Discard](../help/General/Control/Reference%20Discard.vl) | `Discard` | Change Radius from 1 to 0.5. The disk shrinks. White in the mask marks removed fragments. Restore 1. |
| Write one column of a texture at a time | [HowTo Write to a Texture with an If Region](../help/Compute/Texture/HowTo%20Write%20to%20a%20Texture%20with%20an%20If%20Region.vl) | `Write to a Texture with an If Region` | Turn Pause on to hold Column. Trace the comparison with DispatchThreadIdX to TextureSet. Turn Pause off to resume. |
| Repeat a calculation on the GPU | [Explanation For Region](../help/Introduction/Regions/Explanation%20For%20Region.vl) | `For region` | Compare the three PSMain sections. Set Initial minimum to 0 in For (Fuse). Only the right preview turns black. Restore 1. |

## Functions and delegates

Start with the three ways to implement the same remap. A delegate lets you pass a calculation to another node. Invoke supplies the arguments and evaluates it. Follow the first five examples to see who supplies each input. For shader code, continue with the last three.

| Task | Patch | Learn search | What to look for |
| --- | --- | --- | --- |
| Implement a remap in three ways | [Explanation Implement a Function](../help/General/Function/Explanation%20Implement%20a%20Function.vl) | `Implement function` | Index 0 uses a graph, 1 a template and 2 a mixin. Compare the same RGB gradient at all three settings. Restore 2. |
| Supply an argument when calling a delegate | [Explanation Delegate](../help/Introduction/Regions/Explanation%20Delegate.vl) | `Delegate` | Set Arg to 1. The square below Invoke turns white while the RGBA swatch stays cyan. Restore 0.35. |
| Switch functions to add two inputs or subtract with an offset | [HowTo Pass Functions](../help/General/Function/HowTo%20Pass%20Functions.vl) | `Pass functions` | Turn Condition off. Invoke switches from subtraction with Offset (0.29) to addition (0.58). The calls on the right still add up to 0.44. Restore true. |
| Reuse a curve function in 2D and 3D | [Explanation Why to use a Delegate function](../help/Introduction/Regions/Explanation%20Why%20to%20use%20a%20Delegate%20function.vl) | `Delegate function` | Set the Y component of B to 0.6. Compare the same bend across the four panels in SceneWindow. Restore -1.33. |
| Expose arguments on a dynamic delegate | [Explanation Dynamic Delegate](../help/Introduction/Regions/Explanation%20Dynamic%20Delegate.vl) | `Dynamic delegate` | Set the left Freq_2 to (4, 2). Compare horizontal spacing in the two Noise previews. Restore (2, 2). The right region already supplies Domain and Time. |
| Read return, inout and out values | [HowTo Access out and InOut Parameters](../help/General/Function/HowTo%20Access%20out%20and%20InOut%20Parameters.vl) | `InOut` | Set Start to 6. The three rows in Result change from 2, 1, 8 to 6, 3, 4. Restore 2. Follow the extra outputs through CastAs and TypeFloat. |
| Write a custom function with multiple outputs | [HowTo Use Custom Functions](../help/General/Function/HowTo%20Use%20Custom%20Functions.vl) | `Custom functions` | Set Start to 4. MinusPlus returns 8, halves val0 to 2 and writes -4 to val1. Restore 2. On the left, trace the delegate passed into the template through Cons. |
| Find the SDSL source of a generated node | [HowTo Use MixinNodeFactory](../help/General/Function/HowTo%20Use%20MixinNodeFactory.vl) | `MixinNodeFactory` | Change Scalar from 40 to 20. The colored cells double in width. Restore 40. Compare hash2 and smin with their signatures in [FuseExportedMixin.sdsl](../vl/shaders/FuseExportedMixin.sdsl). |

**Copying the remap example.** Copy [RemapMixin2.sdsl](../help/General/Function/shaders/RemapMixin2.sdsl) into a `shaders` subfolder next to the copied patch. Index 2 needs that file to compile.

**Finding node help.** In gamma 8, select a node and press **F1**. Try `CustomFunction` for the template, `TypeFloat` after `CastAs` for the typed outputs, or `Fuse.Math.smin` and `Fuse.Noise.hash2` for MixinNodeFactory. The one-input Delegate region opens the argument example. For the four scenes, use `InTwoDee` or `InThreeDee` inside the original patch. The three local remap calls and `Invoke (Dynamic)` also belong to their own documents. Use the Learn searches above when working in a separate copy.

## Coordinates, grids and subdivision

Start with a single UV coordinate. A grid gives each cell a local coordinate system. Follow the local coordinates into CircleSDF to repeat a shape. Use NinePatch for fixed margins, QuadTree for adaptive detail and GridSpace for a bounded 3D grid.

| Task | Patch | Learn search | What to look for |
| --- | --- | --- | --- |
| Convert UV to polar coordinates and back | [Reference Convert Cartesian To Polar and back](../help/Domain/Reference%20Convert%20Cartesian%20To%20Polar%20and%20back.vl) | `Cartesian` | Set Center X to 0.25. The polar origin moves left. The reconstructed UV stays the same and Error stays black. Restore 0.5. |
| Compare square, triangle and hexagon grids | [Reference Overview Of Domain Nodes](../help/Domain/Reference%20Overview%20Of%20Domain%20Nodes.vl) | `Domain Nodes` | Turn Flat Top off. Compare Edge in the hexagon and square rows. Only the hexagons rotate. Restore true. Change Frequency from 3 to 6 to compare smaller cells across all five rows. Restore 3. |
| Resize the borders of a nine-slice layout | [Reference Ninepatch](../help/Domain/Reference%20Ninepatch.vl) | `Ninepatch` | Change Left from 0.38 to 0.9. Compare ID and UV. The first column widens and the local gradient starts again at the new boundary. Restore 0.38. |
| Subdivide a square into smaller cells near a moving shape | [Reference QuadTree](../help/Domain/Reference%20QuadTree.vl) | `QuadTree` | Change Max Depth from 6 to 2. Compare the colored cells with the black outlines below Edge distance. Restore 6. Cube Depth controls the separate 3D view. |
| Find a cell position in a 3D grid | [Reference Use GridSpace](../help/Domain/Reference%20Use%20GridSpace.vl) | `GridSpace` | Set Grid Resolution to (3, 6, 6). Count three columns of spheres along X inside the same box. Restore (6, 6, 6). Compare IDToPosition with PositionToCell inside the delegate. |

## Folds and fractals

Start with the input and folded coordinates. Then compare a single grid with a subdivided grid. The two 3D examples use different constructions. One revolves a 2D profile. The other transforms the point in 3D before sampling a sphere. The last two examples use gradients to steer particles.

| Task | Patch | Learn search | What to look for |
| --- | --- | --- | --- |
| Repeat coordinates by reflection with MirrorFold | [Reference MirrorFold](../help/Domain/Fractal/Reference%20MirrorFold.vl) | `Reference MirrorFold` | Set Octaves to 1. Input XY stays smooth, Folded XY turns yellow and the fine lines below disappear. Restore 8.93. The box uses a separate 3D fold. |
| Fractalize a grid by subdividing selected cells | [Reference FractalizeGrid](../help/Domain/Fractal/Reference%20FractalizeGrid.vl) | `Reference FractalizeGrid` | Keep Index at 1 for triangles. Set Octaves to 1. The smaller triangles disappear from the lower Edge preview. Restore 4. Try Index 0 for hexagons or 2 for squares, then return to 1. |
| Revolve a repeated 2D grid into a 3D surface | [Example Fractalize A Grid 3D](../help/Domain/Fractal/Example%20Fractalize%20A%20Grid%203D.vl) | `Fractalize A Grid 3D` | Set End from 3 to 1. Narrow ridges give way to broad bands. Restore 3 and follow the profile into RevolveSDF before the two intersections. |
| Build a 3D fractal by folding and rotating coordinates | [HowTo Create 3D Fractal](../help/Domain/Fractal/HowTo%20Create%203D%20Fractal.vl) | `Create 3D Fractal` | Turn off Animate. Change Iterations from 4 to 1. A dense cluster becomes a few separate spheres. Restore 4 and turn Animate back on. |
| Compare a CircularFractal slice with its gradient | [Reference CircularFractal](../help/Domain/Fractal/Reference%20CircularFractal.vl) | `CircularFractal` | Pause the LFO and change Octaves from 10.21 to 2.25. Broad regions replace fine detail in both previews. The particles share the Z slice and use their own field settings. Restore 10.21 and release Pause. |
| Steer particles with a folded distance field | [HowTo Use MirrorFoldFractal](../help/Particles/Vectorfields/HowTo%20Use%20MirrorFoldFractal.vl) | `Use MirrorFoldFractal` | Set XY force from 0.71 to 0. New particles fill the square without following the folds. Restore 0.71. Wait five seconds after each change for the previous particles to expire. |

**Finding the grid node.** Learn lists `Reference FractalizeGrid`. The node in `Fuse.Domain.2D` is spelled `FractelizeGrid`.

## Derivatives and vector fields

Start with the circle to see how distance changes across a contour. In FBM Derivatives, compare the gradient and curl at one point before watching either one steer particles. For the octave controls, see [Explanation What is Fractal Brownian Motion (FBM)](../help/Noise/Explanation%20What%20is%20Fractal%20Brownian%20Motion%20%28FBM%29.vl).

| Task | Patch | Learn search | What to look for |
| --- | --- | --- | --- |
| Read a signed distance and its gradient on a circle | [Reference Scalable Distance Gradient Fields 2D](../help/Calculus/VectorFields/Reference%20Scalable%20Distance%20Gradient%20Fields%202D.vl) | `Scalable Distance Gradient Fields` | Set Circle radius from 0.5 to 0.75. The circle expands while its gradient still points outward. Restore 0.5. Compare the two unions in the bottom row. |
| Compare FunctionGradient and Curl2D at the same point | [Reference FBM Derivatives](../help/Noise/Reference%20FBM%20Derivatives.vl) | `FBM Derivatives` | Move Probe UV from (0.5, 0.5) to (0.35, 0.65). Cyan points uphill. Amber follows the contour. Both arrows start at the white dot and show direction only. Restore (0.5, 0.5). |
| Steer particles with different noise fields | [Example NoiseFields](../help/Calculus/VectorFields/Example%20NoiseFields.vl) | `NoiseFields` | Change Index from 3 (WarpNoise) to 0 (Noise) and then 1 (WaveNoise). Wait five seconds after each change. Compare the paths in the scene window and restore 3. |
| Switch between gradient and curl forces around magnetic poles | [Reference Magnetic Poles](../help/Particles/Vectorfields/Reference%20Magnetic%20Poles.vl) | `Magnetic Poles` | Compare Index 0 and 1 in the Angle row, then 4 and 5 in Length. Even indices use the gradient and odd indices use curl. Particle motion also depends on noise and velocity. Restore 0. |

## Shaping, filtering and composition

Start with a ramp. Watch a threshold move, then compare how values behave outside a range. Use the checkerboard to see why a pixel covering more than one cell needs filtering. The contour example uses the same idea to control line width.

| Task | Patch | Learn search | What to look for |
| --- | --- | --- | --- |
| Choose a hard threshold, a smooth curve or a pulse | [Reference Overview Shaping Functions](../help/Math/Remap/Reference%20Overview%20Shaping%20Functions.vl) | `Overview Shaping Functions` | Move Threshold from 0.51 to 0.75. Compare Step and Smoothstep, then restore 0.51. |
| Clamp or wrap a value outside an interval | [Reference Constrain](../help/Math/Reference%20Constrain.vl) | `Reference Constrain` | Lower Max from 0.62 to 0.3. Compare the original peak in Off with the plateau in Clamp, the jump in Wrap and the reflected peak in Mirror. Set Min to 0.3 and check that all three constrained curves coincide. Restore Min to -0.27 and Max to 0.62. |
| Generate random values on a grid or in polar coordinates | [HowTo Use Random](../help/Math/HowTo%20Use%20Random.vl) | `Use Random` | Set Grid scale from (10, 10) to (20, 10). Only the left pattern gains columns. Restore (10, 10). |
| Filter a rotating checkerboard | [HowTo Draw Checkerboard](../help/Math/HowTo%20Draw%20Checkerboard.vl) | `Draw Checkerboard` | Change Scale from 24 to 4 and back. Compare the moving edges. Open CheckerBoard_Filtered to trace Ddx and Ddy. |
| Keep contour lines readable at different zoom levels | [HowTo Use FWidth for contours](../help/Math/HowTo%20Use%20FWidth%20for%20contours%20.vl) | `FWidth for contours` | Compare fixed thresholds on the left with Fwidth on the right. Change the lower Frequency from (4, 4) to (2, 2), then restore it. Measure the continuous signal before Frac. |

### From a distance to a layer mask

A glow uses distance from a point. For distance from an outline, use [Reference Fall Off](../help/Signed%20Distance%20Fields/Reference%20Fall%20Off.vl) and compare Inside, Both and Outside. To reuse a shape as an opacity mask, start with the separate branches in [HowTo Draw a Rectangle with Fill and Stroke (2D SDF)](../help/Signed%20Distance%20Fields/HowTo%20Draw%20a%20Rectangle%20with%20Fill%20and%20Stroke%20%282D%20SDF%29.vl) and follow the white disk in Compose.

| Task | Patch | Learn search | What to look for |
| --- | --- | --- | --- |
| Make a glow from distance to a point | [Reference Glow](../help/Math/Remap/Reference%20Glow.vl) | `Reference Glow` | Set Radius from 0.02 to 0.1. The bright core expands. Restore 0.02 and vary Intensity to see the outer glow change. |
| Mask one layer in a composition | [Reference Compose](../help/Math/Blend/Reference%20Compose.vl) | `Reference Compose` | Reduce Mask radius from 0.89 to 0.45. Only the pattern uses the disk as its opacity mask. Restore 0.89. |
| Modulate a color blend with noise and position | [Reference Modulated Blend](../help/Math/Blend/Reference%20Modulated%20Blend.vl) | `Modulated Blend` | Try Blend at 0 and 1, then restore 0.5. Trace the transition band from the mask to the final color. |


## Color, mixing and tone mapping

Start with the color coordinates. Use the same endpoints to compare interpolation, then choose a palette or a gradient to color a scalar field. For two images, start with BlendModes. For one image, choose Contrast, OkLabAdjust or ToneMap.

### Color spaces and interpolation

| Task | Patch | Learn search | What to look for |
| --- | --- | --- | --- |
| Convert HSV and HSL to RGB and encode sRGB | [Reference Color Conversion](../help/Color/Reference%20Color%20Conversion.vl) | `Reference Color Conversion` | Lower Value from 1 to 0.5. Compare the HSV row with the encoded results below it. HSL keeps Lightness 0.5. Restore Value to 1. |
| Explore lightness and chroma in OKLab | [Reference OkLabSpace](../help/Color/Reference%20OkLabSpace.vl) | `Reference OkLabSpace` | Set Chroma from 0.33 to 0 above the right image. Its gray ramp retains the lightness gradient. Restore 0.33. |
| Mix two colors using the same interpolation ramp | [Reference Color Mix](../help/Color/Reference%20Color%20Mix.vl) | `Reference Color Mix` | Follow A, B and t into all five strips. Change Hue B from 0.62 to 0.32 and back. Set Gamma to 1 to match GammaMix with RGB. Restore 1.59. |

### From a scalar to a color

| Task | Patch | Learn search | What to look for |
| --- | --- | --- | --- |
| Find color constants, built-in palettes and temperature ramps | [Reference Color Utilities](../help/Color/Reference%20Color%20Utilities.vl) | `Reference Color Utilities` | Change cold from 10000 to 3000 in KelvinToRGB. Check the right end of the ramp and restore 10000. |
| Build a cosine palette and color noise | [Reference Palettes](../help/Color/Reference%20Palettes.vl) | `Reference Palettes` | Set the first Phase from (0, 0.33, 0.67) to (0, 0, 0). The first strip becomes gray. Restore the three offsets. |
| Sample a gradient with a moving noise field | [Reference Gradient](../help/Color/Reference%20Gradient.vl) | `Reference Gradient` | Raise Min on Smoothstep from -0.5 to 0. Look for more of the first gradient color in the output window. Restore -0.5. |

### Layers and image adjustments

| Task | Patch | Learn search | What to look for |
| --- | --- | --- | --- |
| Compare layer blend modes at the same opacity | [Reference BlendModes](../help/Color/Reference%20BlendModes.vl) | `Reference BlendModes` | Move Opacity from 0.8 to 0 and back. Compare Normal, Screen and Difference. Select Screen in Compositor to see it at a larger size. Restore Normal. |
| Compare contrast, vibrance and sharpness on a photograph | [Reference Contrast](../help/Color/Reference%20Contrast.vl) | `Reference Contrast` | Change Strength above Contrast from 0.18 to 0. Compare with the source image, then restore 0.18. |
| Adjust a photograph in OKLab | [Reference OkLabAdjust](../help/Color/Reference%20OkLabAdjust.vl) | `Reference OkLabAdjust` | Turn Apply off to bypass OKLabAdjust. Watch the building shadows in the same preview. Turn Apply back on. |
| Compare tone mapping curves on an HDR image | [Reference ToneMap](../help/Color/Reference%20ToneMap.vl) | `Reference ToneMap` | Change the first Index from Linear to Uncharted2. Compare the lamps and sky with the Uncharted2 preview below. Restore Linear. |

## Noise

Start with [domain and co-domain](../help/Introduction/Explanation%20What%20are%20noise%20domain%20and%20co-domain.vl) to choose input and output dimensions. For a visual comparison of six patterns, jump to the last group in Reference Noise node parameters. Use the patch titles below to find these comparisons in Learn. F1 on the shared Noise nodes leads back to the introduction. F1 on FBM opens [HowTo Use FBM](../help/Noise/HowTo%20Use%20FBM.vl). For a particle example, see [Example NoiseFields](../help/Calculus/VectorFields/Example%20NoiseFields.vl).

### Components and pattern selection

| Task | Patch | Learn search | What to look for |
| --- | --- | --- | --- |
| Read the X and Y components of vector noise | [Explanation Scalar and vector noises](../help/Noise/Explanation%20Scalar%20and%20vector%20noises.vl) | `Explanation Scalar and vector noises` | Set the vector Frequency to (6, 3). Match red and green to the two grayscale views. The scalar field stays fixed. Restore (3, 3). |
| Compare six noise types at the same scale | [Reference Noise node parameters](../help/Noise/Reference%20Noise%20node%20parameters.vl) | `Reference Noise node parameters` | In the last group change Grid frequency from (4, 4) to (8, 4). Compare Sine, ValueNoise, GradientNoise, Simplex, WorleySimple and Random. Restore (4, 4). |

### Octaves and volume density

| Task | Patch | Learn search | What to look for |
| --- | --- | --- | --- |
| Build fractal Brownian motion from a sine wave | [Explanation What is Fractal Brownian Motion (FBM)](../help/Noise/Explanation%20What%20is%20Fractal%20Brownian%20Motion%20%28FBM%29.vl) | `Explanation What is Fractal Brownian Motion (FBM)` | Reduce Octaves from 4 to 1. Compare the lower curve with the sine above it. Restore 4 to see the extra detail. |
| Use FBMRootNoise for volume density | [Reference FBMRootNoise](../help/Noise/Other%20Noises/Reference%20FBMRootNoise.vl) | `Reference FBMRootNoise` | Change Lacunarity from 0.59 to 1.9. Compare the four channels and the raymarched volume. At 1.9 the fine detail can make the volume look almost solid. Restore 0.59. |

### Cells and distances

| Task | Patch | Learn search | What to look for |
| --- | --- | --- | --- |
| Find cell edges from Worley distances | [Explanation What is Worley Noise](../help/Noise/Explanation%20What%20is%20Worley%20Noise.vl) | `Explanation What is Worley Noise` | Set the first Jitter to 0 to align the seeds. Restore 0.87. Below, look for small differences between F2 and F1 along cell boundaries. |
| Compare Worley distance metrics | [Reference WorleyNoise](../help/Noise/Reference%20WorleyNoise.vl) | `Reference WorleyNoise` | Set the upper Jitter to 0. Compare Euclidean and Minkowski distances for the same seeds. Restore 0.79. |
| Blend neighboring cells with Voronoise | [Reference Voronoise](../help/Noise/Other%20Noises/Reference%20Voronoise.vl) | `Reference Voronoise` | Change v above the 2D field from 0.41 to 0. Compare the boundaries and the derivatives. Restore 0.41. |

### Direction and derivatives

| Task | Patch | Learn search | What to look for |
| --- | --- | --- | --- |
| Read the slope of a sine field | [Reference SinNoise](../help/Noise/Other%20Noises/Reference%20SinNoise.vl) | `Reference SinNoise` | Change 2D scale from 4.53 to 9. Compare the spacing in the value and derivative images. Restore 4.53. |
| Rotate the bands of Gabor noise | [Reference GaborNoise](../help/Noise/Other%20Noises/Reference%20GaborNoise.vl) | `Reference GaborNoise` | Set Orientation to 0.25. Compare the 2D bands and derivatives with the independent lower pair. Restore -0.06. |
| Steer Gavoronoise and drive erosion with a slope | [Reference Gavoronoise](../help/Noise/Other%20Noises/Reference%20Gavoronoise.vl) | `Reference Gavoronoise` | Follow Direction on the left. On the right, set Frequency to (2, 2). Compare height and gradient detail. Restore (0.55, 0.55). |
| Change the sharpness of ShardNoise | [Reference ShardNoise](../help/Noise/Other%20Noises/Reference%20ShardNoise.vl) | `Reference ShardNoise` | Lower sharpness from 17.12 to 2. Compare the 2D edges and their derivatives. Restore 17.12. |

### Value noise, waves and periodic surfaces

| Task | Patch | Learn search | What to look for |
| --- | --- | --- | --- |
| Compare ValueNoise dimensions and interpolation | [Reference ValueNoise](../help/Noise/Other%20Noises/Reference%20ValueNoise.vl) | `Reference ValueNoise` | Change Grid scale from 15.57 to 5. Read inputs down and outputs across. Compare cell sizes with the separate hash examples. Restore 15.57. |
| Sample two channels of value noise from a texture | [Reference Texture Based ValueNoise](../help/Noise/Other%20Noises/Reference%20Texture%20Based%20ValueNoise.vl) | `Reference Texture Based ValueNoise` | Set Domain scale to 5. Match red and green to the two grayscale fields. Restore 18.5. |
| Compare two animated wave presets | [Reference WaveNoise](../help/Noise/Other%20Noises/Reference%20WaveNoise.vl) | `Reference WaveNoise` | Change Frequency on WaveNoise from 9 to 3. Watch the spacing on the left. Restore 9. The right preset has its own motion and scale. |
| Compare a gyroid with other periodic surfaces | [Reference GyroidNoise](../help/Noise/Other%20Noises/Reference%20GyroidNoise.vl) | `Reference GyroidNoise` | Set the first SurfaceFunction to Diamond. Compare the first and third previews, then restore Gyroid. The scene uses a separate selector. |

## Apply noise

Follow the field to the input it controls. The first example builds the field. The next two move vertices, either through a material or directly in a draw shader. Clip changes which pixels survive. Domain distortion changes where the field is sampled. The first four examples open a scene window. The last two use editor previews.

Before trying the first example, see [how FBM combines octaves](../help/Noise/Explanation%20What%20is%20Fractal%20Brownian%20Motion%20%28FBM%29.vl). To compare the shapes of the fields themselves, return to [Noise](#noise).

### Build a field and move vertices

| Task | Patch | Learn search | What to look for |
| --- | --- | --- | --- |
| Add detail to a surface with FBM | [HowTo Use FBM](../help/Noise/HowTo%20Use%20FBM.vl) | `HowTo Use FBM` | Set Octaves on the right from 8 to 1. Compare both previews at the same time. Restore 8 and look for the extra detail in the scene. |
| Use noise as a heightmap on a plane | [HowTo Use noise as a heightmap](../help/Noise/HowTo%20Use%20noise%20as%20a%20heightmap.vl) | `HowTo Use noise as a heightmap` | Wait for the material to appear in the scene window. Change Strength from 1 to 0. Look along the edge of the plane, then restore 1. |
| Displace sphere vertices with noise | [HowTo Use noise for displacement](../help/Noise/HowTo%20Use%20noise%20for%20displacement.vl) | `HowTo Use noise for displacement` | Set Scale B from 2.43 to 1. Both Lerp endpoints now give the same radius scale. Watch the color move on the round sphere. Restore 2.43. |

### Discard pixels or change the sample position

| Task | Patch | Learn search | What to look for |
| --- | --- | --- | --- |
| Cut holes in a sphere with Clip | [HowTo Use noise for clip](../help/Noise/HowTo%20Use%20noise%20for%20clip.vl) | `HowTo Use noise for clip` | Change Reject from -1 to 1. Both switch paths now keep their pixels. The holes close and the color keeps moving. Restore -1. |
| Warp grid coordinates with DomainDistortion | [HowTo Use noise for domain distortion](../help/Noise/HowTo%20Use%20noise%20for%20domain%20distortion.vl) | `HowTo Use noise for domain distortion` | Set Warp strength from (1, 1) to (0, 0). Compare the middle grid and noise with the originals above. Restore (1, 1). The bottom pair uses separate controls. |
| Chain several warps with texture based FBM | [Example FBM Warp Noise](../help/Noise/Other%20Noises/Example%20FBM%20Warp%20Noise.vl) | `Example FBM Warp Noise` | Change Octaves from 8 to 1. Read Warp 0, Warp 1 and Warp 2 from left to right, then compare Output on the far left. Restore 8. |

## Work with 2D distance fields

Return to the rectangle to render a field as a color. For the underlying sign convention, revisit the circle in the first section. To combine shapes, make a ring or repeat a cell, continue to [Combine and repeat distance fields](#combine-and-repeat-distance-fields).

| Task | Patch | Learn search | What to look for |
| --- | --- | --- | --- |
| Choose a source shape | [Reference 2D SDF sources](../help/Signed%20Distance%20Fields/Reference%202D%20SDF%20sources.vl) | `2D SDF sources` | Compare the circle and ellipse before replacing the rectangle. |
| Control the reach of a mask | [Reference Fall Off](../help/Signed%20Distance%20Fields/Reference%20Fall%20Off.vl) | `Fall Off` | Compare Inside, Both and Outside at one radius. |
| Drive a color blend with distance | [HowTo Use SDFs as a control source](../help/Signed%20Distance%20Fields/HowTo%20Use%20SDFs%20as%20a%20control%20source.vl) | `Control source` | Compare Circle falloff with Box falloff. Follow the weight from FalloffSDF to Lerp and watch the spheres change color. |

## Choose a 3D distance field

Each preview samples a distance field. Start with the sphere and boxes. For a curve, a fractal or a lattice, use the second reference. Let the previews finish compiling before comparing the shapes. To move a mesh and a ray-marched shape together, continue to [Transform a 3D distance field](#transform-a-3d-distance-field).

| Task | Patch | Learn search | What to look for |
| --- | --- | --- | --- |
| Compare 3D primitives, rounded boxes and capsules | [Reference 3D SDF primitives](../help/Signed%20Distance%20Fields/Reference%203D%20SDF%20primitives.vl) | `3D SDF primitives` | Change Bevel Size on RoundBoxSDF from 0.1 to 0. Compare with BoxSDF, then restore 0.1. In the cylinder row, compare a vertical capsule with one defined by two endpoints. |
| Bend a 3D Bezier curve or explore fractals and lattices | [Reference 3D SDF sources](../help/Signed%20Distance%20Fields/Reference%203D%20SDF%20sources.vl) | `3D SDF sources` | Set the Y component of B on BezierSDF from 0.75 to 0. The arc straightens to match LineSDF. Restore 0.75. Below, compare the Julia and Mandelbulb fractals, then struts and a gyroid sheet. |

## Combine and repeat distance fields

Start with two shapes. If F1 on CombineSDF opens the introduction, search Learn for `Combining SDFs` to see both subtraction orders. To keep the result usable as a field, try Lerp or OutlineSDF before drawing it. To change where a field is sampled, start with DomainRepeat. The last two examples add detail at several scales. Restore the initial values after each comparison.

| Task | Patch | Learn search | What to look for |
| --- | --- | --- | --- |
| Combine two shapes or reverse a subtraction | [Reference Combining SDFs](../help/Signed%20Distance%20Fields/Operations/Reference%20Combining%20SDFs.vl) | `Combining SDFs` | Compare Union and Intersect. The last two previews use Difference with opposite input order. Move the circle and watch which part survives. |
| Compare a smooth union, a cut and an intersection in 3D | [Example Union](../help/Signed%20Distance%20Fields/Example%20Union.vl) | `Example Union` | Watch the same moving pair three times. Switch Smooth Operation from Cubic to None to see the seams, then restore Cubic. |
| Merge moving spheres into metaballs | [Example Metaballs](../help/Signed%20Distance%20Fields/Example%20Metaballs.vl) | `Metaballs` | Follow the buffer from center and radius to the loop. Watch the neck between two spheres with Cubic and None. |
| Leave a gap between shapes with a custom operation | [HowTo Create a custom combination operation](../help/Signed%20Distance%20Fields/HowTo%20Create%20a%20custom%20combination%20operation.vl) | `custom combination operation` | Increase both 2D Cut Size values from 0.1 to 0.2. Compare the explicit steps with CombineWithCut. At the bottom both spreads use the same line endpoints. The 3D branch samples each line at XY and uses Z for depth. |
| Morph a circle into a triangle and a sphere into a box | [HowTo Lerp between two SDF functions](../help/Signed%20Distance%20Fields/HowTo%20Lerp%20between%20two%20SDF%20functions.vl) | `Lerp SDF` | Compare both Mix values. Lerp interpolates the distances at each position. The zero contour changes as Mix moves between 0 and 1. |
| Make a ring that is still a distance field | [Reference Outline](../help/Signed%20Distance%20Fields/Operations/Reference%20Outline.vl) | `Outline` | Raise Width from 0.1 to 0.5. Follow the 3D outline into the plane cut. For a colored line only, see StrokeSDF in the rectangle patch. |
| Find the closest point or turn a profile into a solid | [Reference SDF Operations](../help/Signed%20Distance%20Fields/Operations/Reference%20SDF%20Operations.vl) | `SDF Operations` | Change Move Me and follow the line to the surface. Follow the inverse matrix to the box frame and its distance correction. At the bottom compare RevolveSDF with ExtrudeSDF. Try Depth 0.3 instead of 0.76. The circle stays the same. |
| Repeat a 3D shape and distort only one branch | [Example Use Domain Operations](../help/Signed%20Distance%20Fields/Domain/Example%20Use%20Domain%20Operations.vl) | `Use Domain Operations` | Set Size X from 2 to 3 to change the spacing. Follow DomainRepeat to the frame and DomainDistortion to the sphere. |
| Repeat shapes across neighboring cells | [Reference Domain RepeatCombine](../help/Signed%20Distance%20Fields/Domain/Reference%20Domain%20RepeatCombine.vl) | `RepeatCombine` | Freeze both clocks with Enabled. Compare Jitter at 0.77 and 0 in the left previews. On the right, DomainRepeat samples a single cell. |
| Layer repeated cells at several scales | [Reference FBM Combine](../help/Signed%20Distance%20Fields/Domain/Reference%20FBM%20Combine.vl) | `FBM Combine` | Turn Enabled off and set Extra octaves from 9 to 0. Compare distance magnitude, contour and fill with just the base layer. |
| Add repeated surface detail or carve spherical cavities | [Reference SDF FBM Operations](../help/Signed%20Distance%20Fields/Operations/Reference%20SDF%20FBM%20Operations.vl) | `SDF FBM Operations` | Change both Octaves values from 6 to 1. Compare each surface with its own starting point. On the right SDFFbmIntersection subtracts a grid of spheres from the box at each octave. The two Union controls adjust the smoothness of these cuts. |

## Build, inspect and query distance fields

Start with the image or the mesh. Each produces a field you can sample at a position. A slice shows many samples on one plane. For a continuous control signal, revisit [FalloffSDF](../help/Signed%20Distance%20Fields/HowTo%20Use%20SDFs%20as%20a%20control%20source.vl) and watch the moving mask change the noise frequency. For a position on the surface, compare the last two examples. Only the ray projection asks you for a direction.

| Task | Patch | Learn search | What to look for |
| --- | --- | --- | --- |
| Turn a grayscale height map into terrain | [Reference HeightMap](../help/Signed%20Distance%20Fields/Operations/Reference%20HeightMap.vl) | `HeightMap` | Set Amount from 0.51 to 0. The image stays the same while the relief flattens. Restore 0.51 and follow HeightMap into PlaneSDF. |
| Carve grooves into a procedural landscape | [Example Create a terrain](../help/Signed%20Distance%20Fields/Example%20Create%20a%20terrain.vl) | `Create a terrain` | Inside the tall delegate find the thin BoxSDF below DomainRepeat. Raise its Size X from 0.04 to 0.20. The slots widen. Restore 0.04 and follow the same field into March, AmbientOcclusion and SoftShadow. |
| Bake a mesh into a 3D distance field | [HowTo Baking Mesh SDF](../help/Signed%20Distance%20Fields/HowTo%20Baking%20Mesh%20SDF.vl) | `Baking Mesh SDF` | Reduce Resolution from 128 to 32 on all three axes. Wait for the bake and inspect the teapot handle and spout. Restore 128 on all axes. Turn Show source mesh on to compare the original, then off. |
| Debug a distorted distance field with contour lines | [HowTo debug 3D SDF functions](../help/Signed%20Distance%20Fields/HowTo%20debug%203D%20SDF%20functions.vl) | `debug 3D SDF` | Raise Amplitude from 0 to 0.16. Compare the contour spacing on the DebugSDF plane and the orange surface drawn by RayMarch. Restore 0. |
| Render a 2D texture slice through a 3D distance field | [HowTo render a texture 2d slice from 3d SDF](../help/Signed%20Distance%20Fields/Operations/HowTo%20render%20a%20texture%202d%20slice%20from%203d%20SDF.vl) | `texture 2d slice` | Trace the plane through GridSpace and Invoke to FillSDF. Turn Show plane off. The inset at the top left keeps updating. Turn it back on. |
| Estimate the closest surface point for a cloud of samples | [HowTo Find Closest Position On SDF](../help/Compute%20System/SDF/HowTo%20Find%20Closest%20Position%20On%20SDF.vl) | `Closest Position` | Set Field from 2 to 0. The lines now lead to a rotating slab. Follow ClosestPointOnSDF into Target. Restore 2. A local estimate can depend on the starting point. |
| Project samples along rays and reconstruct them from a second center | [HowTo Project Position On SDF](../help/Compute%20System/SDF/HowTo%20Project%20Position%20On%20SDF.vl) | `Project Position On SDF` | Each ray starts at a white point and heads towards Red Center. Set Blue Center Y from 1.09 to -0.52. The reconstructed points line up with the white samples. Restore 1.09. The red results stay fixed. |

## Transform a 3D distance field

A mesh starts with local vertices. A ray marcher starts with sample points in world space. Follow the two branches of the same matrix to see why only the second branch needs `Invert`.

| Task | Patch | Learn search | What to look for |
| --- | --- | --- | --- |
| Use the inverse transform to move a 3D distance field with a mesh | [HowTo Transform 3D SDF](../help/Signed%20Distance%20Fields/Operations/HowTo%20Transform%203D%20SDF.vl) | `Transform 3D SDF` | At X = 0.65, turn Use Inverse off. The orange SDF moves left while the gray mesh stays on the right. Turn it back on and trace the matrix into Transform (Position) inside the delegate. For nonuniform scaling, follow TransformTRSWithInverse in Reference SDF Operations above. |

## Choose coordinates for a material

Follow the same patch of color while the torus moves. ObjectSpace gives each point on the surface a fixed set of coordinates. WorldSpace samples the noise field at the point's current position in the scene.

| Task | Patch | Learn search | What to look for |
| --- | --- | --- | --- |
| Compare object space and world space noise in a moving material | [HowTo Patch a Material](../help/Material/HowTo%20Patch%20a%20Material.vl) | `Patch a Material` | Toggle Move Right on and off, then enable Use WorldSpace and repeat. The pattern travels with the torus in ObjectSpace. In WorldSpace the torus moves through the pattern. Turn both switches off to reset. Trace both Noise outputs into PBRMaterial (Fuse). |

## Project a point in a draw shader

Start with [Semantics](../help/General/Value/Explanation%20What%20are%20Semantics.vl) for the meaning of Position. The full draw shader follows the deformed local point through World and ViewProjection. ShadingPosition receives the clip position with w intact. In the pixel shader, project the interpolated world position, divide by w and map the result to screen UVs. The upper left is (0, 0).

| Task | Patch | Learn search | What to look for |
| --- | --- | --- | --- |
| Project an object position through world space and clip space to screen UV | [Explanation Patching a draw shader](../help/Rendering/Explanation%20Patching%20a%20draw%20shader.vl) | `Patching a draw shader` | Set Object X to 0.35. The shape moves right while the blue band at world X = 0 stays centered. Set Camera X to 0.35 as well. The shape returns to the center and the band moves left. Restore both X values to 0. Turn Screen UV off to compare mesh UVs. |

## Transform points, directions and normals

Use the same matrix on a point (w = 1) and a tangent direction (w = 0). For the normal, pass the inverse transpose to `Transform (Normal)`. Leave normalization off to see the scale factors. Normalize before lighting. For a mesh example, continue with [Reference Generate Tangents](../help/Math/Vector/Reference%20Generate%20Tangents.vl).

| Task | Patch | Learn search | What to look for |
| --- | --- | --- | --- |
| Compare a point, direction and normal under translation and non-uniform scaling | [Explanation Transform a point, direction and normal](../help/Math/Vector/Explanation%20Transform%20a%20point%2C%20direction%20and%20normal.vl) | `Transform a point` | Turn on Move X. Only the pink point moves. Turn on Stretch X. The cyan tangent doubles its X component and the amber normal halves its own. Their dot product stays at 0. Enable Use Direct Matrix to break perpendicularity and see 3. Turn all three switches off to reset. |

## Raymarch surfaces and volumes

Start with the step diagram. Use **Basic** for a shading function or **Material** for a Stride material. For the individual operations open **HowTo Use Raymarch Nodes**. Both branches call `March (SDF)` on the same field. The left branch uses the interval from `CullRayBox`. The right branch sets its own limits. Give the material time to load before comparing the windows.

`ProjectPointOnSDF` tests each sampled position, including the endpoints of the ray interval. Check `Miss` before using the result. Running out of iterations also counts as a miss. With `Discard On max Distance` disabled, read the background flag on the surface. For an exact SDF leave `Step Scale` at 1. For sampled noise try a smaller value and increase `Maximum Iterations` as needed. The scale changes the step length while the hit tolerance stays independent of it.

| Task | Patch | Learn search | What to look for |
| --- | --- | --- | --- |
| Trace a ray toward a surface | [Explanation What is Raymarching](../help/Introduction/Explanation%20What%20is%20Raymarching.vl) | `What is Raymarching` | Keep Sphere selected. Each step uses the circle radius. Change Ray Target Y from 0.13 to 0.30 to miss the sphere. Restore 0.13 and compare the last two circles. |
| Read the five shading bands of the basic ray marcher | [HowTo Use Raymarch (Basic)](../help/Raymarch/HowTo%20Use%20Raymarch%20%28Basic%29.vl) | `Use Raymarch (Basic)` | Read origin, direction, hit position, surface normal and cell color from left to right. Narrow Bounding Box Size X from 3 to 1. Restore 3 and follow SplitSurface into Switch. |
| Apply a PBR material to a raymarched field | [HowTo Use Raymarch (Material)](../help/Raymarch/HowTo%20Use%20Raymarch%20%28Material%29.vl) | `Use Raymarch (Material)` | Wait for the boxes to appear. Change Diffuse to cyan. The ground and the boxes share the material. Restore (0.83, 0.11, 0, 1). |
| March a camera ray through a signed distance field and inspect the hit | [HowTo Use Raymarch Nodes](../help/Raymarch/HowTo%20Use%20Raymarch%20Nodes.vl) | `Use Raymarch Nodes` | On the left trace SetupRay through CullRayBox to March (SDF). Change Maximum Iterations from 335 to 2. Compare the hit position and normal with the independent material branch on the right. Restore 335. |
| Cast rays around a cylinder for a 360 degree view | [HowTo Raymarch 360](../help/Raymarch/HowTo%20Raymarch%20360.vl) | `Raymarch 360` | Trace the ray from CylinderMesh to March (SDF). Set Sphere radius from 0.07 to 0.18. The dots grow. Restore 0.07. |
| Vary a repeated shape by cell and compare two renderers | [HowTo Use Repeat](../help/Raymarch/HowTo%20Use%20Repeat.vl) | `HowTo Use Repeat` | Change Radius from 0.10 to 0.22. The first two previews grow. The third uses Noise at the cell index. Restore 0.10, then toggle Basic / Material off and back on. |
| Use a MatCap image to shade a distance field | [HowTo Shade SDF With Matcap](../help/Raymarch/Shading/HowTo%20Shade%20SDF%20With%20Matcap.vl) | `Shade SDF With Matcap` | Set Amplitude to 0 to see a smooth sphere. Follow the surface normal through MatCapUV into Sample. Restore 1.01 to see the lookup on a rough surface. |
| Shade many distance fields with different material IDs | [HowTo Do Raymarching](../help/Raymarch/HowTo%20Do%20Raymarching.vl) | `HowTo Do Raymarching` | Follow a shape into x+y and Combine. In Shading the second component selects a material. Reduce all three Trace box size values from 11.13 to 3.5 to clip the scene. Restore 11.13 on each axis. |
| Change the layer limit for refraction | [HowTo Use Raymarch (Transparent)](../help/Raymarch/HowTo%20Use%20Raymarch%20%28Transparent%29.vl) | `Raymarch (Transparent)` | Set Max Layers from 2 to 1, watch the pattern inside the shape, then restore 2. Follow the two refractive indices into RefractRay. Keep Maximum Iterations at 180. |
| Light a density volume from a flipbook | [Reference Simple Directional Lighting](../help/Raymarch/Volumetric/Reference%20Simple%20Directional%20Lighting.vl) | `Simple Directional Lighting` | Follow the 12 by 12 tiles into FlipBookToVolume. Set Density Scale from 0.32 to 0. The wisps disappear while the frame remains. Restore 0.32. |

## Volumes, 3D textures and zero surfaces

For **Raymarch (Volume)** start with the reference and trace one sample from position to RGB and opacity. The renderer combines samples along the ray. For **VolumeSDF** start with the comparison patch. It uses a scalar texture to define a surface at zero. Both approaches can read a 3D texture. The stored values and the way the renderer uses them determine what you see.

| Task | Patch | Learn search | What to look for |
| --- | --- | --- | --- |
| Accumulate color and opacity along a ray in front of opaque geometry | [Reference Raymarch (Volume)](../help/Raymarch/Volumetric/Reference%20Raymarch%20%28Volume%29.vl) | `Reference Raymarch (Volume)` | Start in the delegate. SplitRay supplies the sample position. Set Opacity limit from 0.14 to 0 to see only the grid. Restore 0.14 and trace the depth texture through DistanceFromTexture to Check Distance. Turn on Show coverage. Render Fullscreen switches from the box interval to Min Distance and Max Distance. Restore both switches to off. |
| Raymarch a translucent volume from RGB values in a Texture3D | [HowTo Raymarch Texture3D](../help/Raymarch/HowTo%20Raymarch%20Texture3D.vl) | `HowTo Raymarch Texture3D` | The compute shader writes RGB. The delegate reads xyz and supplies opacity in w. Raise Opacity from 0.003 to 0.05, then restore 0.003. The grid and the ray box share the same scale. |
| Draw the zero surface of a scalar noise texture | [HowTo Raymarch Texture3D SDF](../help/Raymarch/HowTo%20Raymarch%20Texture3D%20SDF.vl) | `Raymarch Texture3D SDF` | Follow the R32_Float texture through VolumeSDF to RayMarch (Basic). Reduce Scaling from (2, 2, 2) to (1, 1, 1). The field shrinks. Restore (2, 2, 2). Signed noise is not an exact distance field. |
| Compare VolumeSDF surface tracing with volume accumulation | [HowTo Use VolumeSDF](../help/Signed%20Distance%20Fields/HowTo%20Use%20VolumeSDF.vl) | `HowTo Use VolumeSDF` | Turn Show surface off and Show volume on. Compare the same static texture in both renderers. Restore Show surface on and Show volume off. Follow the shared transform into each branch. |
| Upsample a low resolution volume using scene depth | [Reference DepthUpsample Raymarch (Volume)](../help/Raymarch/Volumetric/Reference%20DepthUpsample%20Raymarch%20%28Volume%29.vl) | `DepthUpsample Raymarch` | Reduce Volume Render Size Factor from 0.5 to 0.125 and compare with 1. Check the cube edges in the color window and the unchanged depth preview. At 1, turn Post-process off. The fog disappears and the grid stays visible. Turn it back on and set Output Maximum to 0. You should see the same grid. Restore Output Maximum to 0.64 and the factor to 0.5. Reduce Maximum Iterations from 256 to 64. Look for bands in the cloud, then restore 256. Iterations control sampling along each ray. The size factor controls resolution across rays. |

## Geometry and displacement

Start with the teapot to compare two ways to move vertices. The second patch opens up the same operation so you can trace the position and normal separately. For a first example of radial motion, see [HowTo Use noise for displacement](../help/Noise/HowTo%20Use%20noise%20for%20displacement.vl).

| Task | Patch | Learn search | What to look for |
| --- | --- | --- |
| Move vertices along normals or by an XYZ offset | [HowTo Function based vertex displacement](../help/Geometry/HowTo%20Function%20based%20vertex%20displacement.vl) | `Function based vertex displacement` | Turn Scalar on teapot off. A vector gives the full XYZ offset. Turn it back on for displacement along the normal. Set the scalar Strength from 1.48 to 0 and restore 1.48. The sphere keeps the base material. |
| Build a displacement stage from positions and normals | [HowTo Use Displacement Nodes](../help/Geometry/HowTo%20Use%20Displacement%20Nodes.vl) | `Use Displacement Nodes` | Trace both outputs of DisplacementFromScalarFunction into ApplyDisplacement, then follow Transform Stage on MaterialExtension. Compare Strength 1.48 and 0. Restore 1.48. Toggle Scalar on teapot off and back on to compare the vector branch. |
| Use one noise function for shape and surface color | [HowTo Share Noise over Material Properties](../help/Geometry/HowTo%20Share%20Noise%20over%20Material%20Properties.vl) | `Share Noise` | Follow the delegate to both Invoke nodes. Set Hue scale from 1.29 to 0. The colors collapse to red while the outline stays uneven. Restore 1.29. |
| Compare how displacement, normals and roughness affect the outline and lighting | [HowTo Use Geometry Attributes](../help/Material/HowTo%20Use%20Geometry%20Attributes.vl) | `Geometry Attributes` | Set Intensity on the left from 0.12 to 0 to remove the bumps from the outline. Restore 0.12. Set Mix in the middle from 0.23 to 0. The lighting changes inside a round outline. Restore 0.23. Follow Roughness on the right to Glossiness. |
| Generate tangents from a normal and move a box in the tangent plane | [Reference Generate Tangents](../help/Math/Vector/Reference%20Generate%20Tangents.vl) | `Generate Tangents` | Compare the mesh Tangent on the left with the tangent generated by TangentSpace on the right. Set Offset to (0, 0) to stop the orbit. Restore (0.5, 0.5). Set Axis from YPositive to XPositive to tilt the orbit, then restore YPositive. |
| Expand a point list into quads, boxes and splines with shadows | [HowTo Use GeometryNodes](../help/Geometry/HowTo%20Use%20GeometryNodes.vl) | `Use GeometryNodes` | Set Index from 2 to 5 to replace billboards with splines. Compare the yellow and magenta groups and their shadows. Try 4 for boxes and 6 for axis-aligned quads. Restore 2. Index also changes the point count. |

## Curves, splines and line strips

Start with one curve, compare three curves, then sample points along a curve in a compute stage. The last three examples form a separate sequence. StripEmitter connects particle histories into lines. A strip does not need a spline.

Allocate at least `Strips * Strip Length` particles for the full history. StripEmitter only uses complete strips. With a length of 5 and a capacity of 14, two strips fit and four slots stay unused.

| Task | Patch | Learn search | What to look for |
| --- | --- | --- |
| Draw a cubic Bézier curve with SplineFromTo and two tangent handles | [Reference Spline](../help/Geometry/Reference%20Spline.vl) | `Reference Spline` | Follow the yellow curve from p0 to p3. Toggle Skip Lines to hide the white guides. Seiler gives the same curve as Cubic. Hermite reads p1 and p2 as tangent vectors. Restore Cubic and turn Skip Lines off. |
| Compare three overlapping splines made from four control points | [Reference Neighbor Spline](../help/Geometry/Reference%20Neighbor%20Spline.vl) | `Neighbor Spline` | Enable Skip outer curves to hide magenta and cyan. Enable Skip Lines to compare yellow with Reference Spline. Turn both off again. This example calls SplineFromTo three times. For Catmull-Rom or B-spline interpolation, look up the separate NeighborSpline node. |
| Sample a spline with GPU particles and color them by the curve parameter | [HowTo  Use Spline](../help/Compute%20System/Math/HowTo%20%20Use%20Spline.vl) | `Use Spline` | Set SphereRandom Radius from 0.17 to 0 to collapse each colored band to a thin path. Restore 0.17. Four buffer reads supply the points. The same random t drives Spline and hue. |
| Emit moving line strips with StripEmitter and LineStrip | [HowTo Use Line Strips](../help/Compute%20System/Rendering/HowTo%20Use%20Line%20Strips.vl) | `Use Line Strips` | Set Noise Amplitude to (0, 0, 0) and watch new segments as the emitter moves. The directional field remains active. Restore (0.24, 0.24, 0.24). |
| Vary line width along a strip with StripBlend and LineStripWidth | [HowTo Render Line Strips with weights](../help/Compute%20System/Rendering/HowTo%20Render%20Line%20Strips%20with%20weights.vl) | `Line Strips with weights` | Follow StripBlend through SmoothStep2 to Size. Reduce its multiplier from 0.03 to 0.0075 for thinner ribbons, then restore 0.03. Toggle Condition in Rendering to compare the material and effect paths. Return to false. |
| Displace a grid of lines with noise and a spherical field | [HowTo Displace Lines](../help/Compute%20System/Rendering/HowTo%20Displace%20Lines.vl) | `Displace Lines` | Set the three components of Amplitude in noise displacement from 0.65 to 0. The bend around the sphere remains. Restore (0.65, 0.65, 0.65). Leave the two-component amplitude unchanged. |

## Materials, mapping and lighting

Start with [material coordinates](#choose-coordinates-for-a-material). Follow the Fresnel and bump examples to see how a material responds to the viewing angle and surface detail. The two mapping examples use the same Index values. Choose 0 for a raymarched field, 1 for a material and 2 for a draw shader. Compare 1 and 2 to keep the geometry fixed.

| Task | Patch | Learn search | What to look for |
| --- | --- | --- |
| Use Fresnel to change the rim color with the viewing angle | [HowTo Use Fresnel](../help/Material/HowTo%20Use%20Fresnel.vl) | `Use Fresnel` | Compare the second sphere with the first. Change Exponent from 0.3 to 4, watch the rim and restore 0.3. The next two pairs use a gradient and noise. |
| Add surface detail with a procedural bump map | [HowTo Create a procedural bump map](../help/Material/HowTo%20Create%20a%20procedural%20bump%20map.vl) | `procedural bump map` | Set Bump Amt on the left to 0. The sphere becomes smooth while the tiled plane keeps its grooves. Restore 0.18. Follow the right branch from TruchetSDF through SDFToBump to SurfaceBump. |
| Compare MatCap shading on a distance field and a mesh | [HowTo Use matcap](../help/Material/HowTo%20Use%20matcap.vl) | `Use matcap` | Switch Index from 0 to 1 to see the same gold image on a teapot. Compare 1 and 2 to see how ColorMaterial and a draw shader use MatCapUV. Return to 0. |
| Map a stone texture without mesh UVs using triplanar mapping | [HowTo Use Triplanar Mapping](../help/Material/HowTo%20Use%20Triplanar%20Mapping.vl) | `Triplanar Mapping` | With Index at 0, change the left Scale from 0.14 to 0.35 on all three axes and restore it. Compare the stone pattern on the teapot at 1 and 2. Both mesh paths share one TriPlanar node. |
| Combine a triplanar normal map with a MatCap | [HowTo Combine Triplanar NormalMap MatCap](../help/Material/HowTo%20Combine%20Triplanar%20NormalMap%20MatCap.vl) | `Combine Triplanar` | Compare Normal mix at 0 and 1. Follow the remapped texture values into Lerp, MatCapUV and Sample. Restore 0.3 for a subtle grid on the same shape. |
| Light a metal torus with a procedural skybox | [HowTo Patch a SkyboxLight](../help/Rendering/HowTo%20Patch%20a%20SkyboxLight.vl) | `Patch a SkyboxLight` | Set Intensity to 0 to darken the torus. Restore 0.51. Set Background Intensity to 0 to hide the sky while keeping the reflection. Restore 0.47. |
| Reflect a scene in a flat mirror quad | [HowTo Create a Mirror Quad](../help/Rendering/HowTo%20Create%20a%20Mirror%20Quad.vl) | `Mirror Quad` | Orbit slightly to compare each box with its reflection. Change Scaling from (10, 10, 10) to (3, 3, 3) and back. Size sets the texture resolution. |
| Light a point cloud and control fog density | [HowTo Render Points With Pointlight](../help/Material/HowTo%20Render%20Points%20With%20Pointlight.vl) | `Points With Pointlight` | Set Fog Density to 0 and look at the distant points. Restore 0.18. Trace PointLight (PointCloud) and the exponential fog into the sprite color. |

## Read, write and analyze textures

Start with **Sample a Texture** in [First image and first shader](#first-image-and-first-shader). Change Level from 5 to 0 and restore 5. SampleLevel reads a texture at normalized coordinates. TextureGet and TextureSet use integer indices. The 2D and 3D examples show their results on the patch canvas.

For image analysis, choose Histogram for brightness and ColorHistogram for combinations of red, green and blue. JumpFlood answers a spatial question by propagating the nearest seed across a grid.

| Task | Patch | Learn search | What to look for |
| --- | --- | --- | --- |
| Write pixels into a 2D texture with a compute shader | [HowTo Compute Texture2D](../help/Compute/Texture/HowTo%20Compute%20Texture2D.vl) | `Compute Texture2D` | Compare the pulsing color on the left with the noise in the middle. Set Noise scale to (0, 0), then restore (0.01, 0.01). Compare pixel indices with normalized TexCoord on the right. |
| Write voxels into a 3D texture and inspect the volume | [HowTo Compute Texture3D](../help/Compute/Texture/HowTo%20Compute%20Texture3D.vl) | `Compute Texture3D` | Set Frequency to (0.07, 0.07, 0.07) and watch the pattern get finer. Restore (0.02, 0.02, 0.02). The XYZ index selects one voxel. Resolution sets the size and the dispatch count. |
| Average the colors in each row of a video | [Example Average Pixels](../help/Compute/Texture/Example%20Average%20Pixels.vl) | `Average Pixels` | Set Split to 0 for the source and 1 for the stripes. Restore 0.25. Each thread sums one row with TextureGet. The result is a one-row texture indexed by the original row number. |
| Compare brightness histograms, cumulative distribution and contrast adjustments | [Reference Histogram](../help/Compute/Texture/Reference%20Histogram.vl) | `Reference Histogram` | Read the four columns from left to right. Compare the input with Equalize, Stretch and Shift. Set Strength to 0 to remove the shift and restore 1. Equalize scales RGB by the cumulative fraction at each brightness bin. |
| Plot the color distribution of an image in RGB space | [Reference ColorHistogram](../help/Compute/Texture/Reference%20ColorHistogram.vl) | `ColorHistogram` | Change BinPerChannel from 24 to 12 and back. The grid goes from 24 cubed to 12 cubed cells. Toggle Use Video to compare the clip with noise. Restore false. |
| Find the nearest seed in a mask with jump flooding | [Reference Jumpflood](../help/Compute/Texture/Reference%20Jumpflood.vl) | `Reference Jumpflood` | Follow the mask into JumpFlood and the result into JumpfloodTarget. Change the value above Step from 0 to 0.35 and back. Compare the mask and the directions of the white lines. |

## Work with buffers and compute resources

Start with [Compute Introduction](../help/Introduction/Explanation%20Compute%20Introduction.vl) for global and local thread indices. [Sample Buffer](../help/General/Buffer/HowTo%20Sample%20Buffer.vl) shows how a pixel uses an index to look up a color.

Choose **Convert Buffer To Texture** to check numbers and **Point Grid** to compare images. Use **Append Buffer** to keep a changing list of values and **Interlocked Operations** to count matches at a shared address. **Use Resources** shows how AddProperty and Property attach and retrieve metadata on a shader graph.

| Task | Patch | Learn search | What to look for |
| --- | --- | --- | --- |
| Update a float buffer in place with a compute shader | [HowTo Use Compute Buffer](../help/Compute/Buffer/HowTo%20Use%20Compute%20Buffer.vl) | `Use Compute Buffer` | Trace GetItem, Frac and SetItem at the same index. Change Preview divisor from 3 to 8 to see a smaller slice of the buffer. Restore 3. ReadBackFloat shows the first 67 of 1024 values. |
| Convert a buffer to a texture and read back the values | [HowTo Convert Buffer To Texture](../help/Compute/Buffer/HowTo%20Convert%20Buffer%20To%20Texture.vl) | `Convert Buffer To Texture` | ReadValues requests indices 2, 3 and 2. Compare the repeated value with row three of ReadBackVec3. Turn on the lower Column Major switch in the Vector2 column, compare the first two coordinates, then turn it off. |
| Draw or crop a point grid and transpose its axes | [HowTo Convert a Point Grid to a Texture and Back](../help/Compute/Buffer/HowTo%20Convert%20a%20Point%20Grid%20to%20a%20Texture%20and%20Back.vl) | `Point Grid to a Texture` | In the Vector2 column turn on only the lower Column Major switch. Compare the upper texture with the transposed DrawBuffer image below. Restore false. On the left, move the SubBuffer2D crop by changing x from 4 to 8 and back. |
| Append and consume one value at a time | [HowTo Use Append Buffer](../help/Compute/Buffer/HowTo%20Use%20Append%20Buffer.vl) | `HowTo Use Append Buffer` | Keep both Count inputs at 1. Press Append once and wait for Number Of Elements to reach 1. Press Consume once to return to 0. Try Consume at 0 and Append at 16. The count stays put. For one operation per X thread, use Can Append 1D or Can Consume 1D inside the shader and run UpdateCount before each dispatch. |
| Reuse free particle indices with an append buffer | [HowTo Use Append Buffer To Emit](../help/Compute/Buffer/HowTo%20Use%20Append%20Buffer%20To%20Emit.vl) | `Append Buffer To Emit` | Wait for 16 free indices. Set Time Step to 0, press EMIT! once and find the age that changed from -1 to 0. Restore 0.01 and watch the free count return from 15 to 16. With time paused, an extra EMIT! at 0 free indices leaves the ages untouched. |
| Count matching values with atomic addition | [HowTo Use Interlocked Operations](../help/Compute/Buffer/HowTo%20Use%20Interlocked%20Operations.vl) | `Interlocked Operations` | Change the value above > from 0.9 to 1, then to -1. ReadBackBuffer shows (0, 0) and (1024, 1024). Restore 0.9. The first dispatch clears the counter. Each match adds one to both components. |
| Attach and retrieve shader graph properties | [HowTo Use Resources](../help/Compute/Graph/HowTo%20Use%20Resources.vl) | `Use Resources` | Change the Test1 value from 0.09 to 0.5 and back. Check the number below Property. Change the rightmost lookup key from Test2 to Test0 to retrieve four strings, then restore Test2. |

## Follow data through ComputeSystem

Start with **What is ComputeSystem** for a running graph. Use **Overview Compute System** as a node map. It opens without a render window. Both use the same vocabulary for storing data, running a stage and drawing its result.

For `CopyResource`, `CopyAttribute` and `MapResource`, connect an explicit target buffer. Copy Count 0 uses the source length. A shorter target clips the writes. CopyResource and CopyAttribute can resample to a larger count. MapResource keeps one output per source element when the requested count exceeds the source length. Its region receives the same bounded index used to read the source.

| Task | Help patch | Search in Learn | Try this |
| --- | --- | --- | --- |
| Render a shared buffer with ComputeSystem | [Explanation What is ComputeSystem](../help/Introduction/Explanation%20What%20is%20ComputeSystem.vl) | `What is ComputeSystem` | Follow ItemPosition and ItemColor into Sprite. Turn Enabled off on BufferToRenderEntity and back on. The cloud disappears and returns. ComputeStage stays connected. |
| Identify resources, stages and renderers | [Reference Overview Compute System](../help/Compute%20System/Reference%20Overview%20Compute%20System.vl) | `Overview Compute System` | Use the unconnected nodes as a map. Find StructuredBufferResource, ComputeStage and BufferToRenderEntity, then locate the same three nodes in the running introduction. |
| Draw static points from a buffer | [HowTo Draw Static Buffers](../help/Compute%20System/General/HowTo%20Draw%20Static%20Buffers.vl) | `Draw Static Buffers` | Change Sprite size on the left from 0.02 to 0.08 and back. The same 2,000 points grow. The Switch on the right is disconnected. |
| Reuse a short color palette with GetSlice | [HowTo Use GetSlice](../help/Compute%20System/Buffer/HowTo%20Use%20GetSlice.vl) | `Use GetSlice` | Change Colors from 10 to 3. ReadBackVec4 shows three entries while Centers stays at 10. Reset Colors to 10. GetSlice (Buffer) wraps the X thread index separately for each buffer. |
| Read a position attribute back to the CPU | [Reference AttributeToBuffer](../help/Compute%20System/General/Reference%20AttributeToBuffer.vl) | `AttributeToBuffer` | Change Radius from 4.92 to 2. Compare the smaller disk with the XYZ values below ReadBackVec3. Restore 4.92. Group runs the write before the copy. |
| Copy a resource to multiple offsets | [Reference Copy Resource](../help/Compute%20System/Util/Reference%20Copy%20Resource.vl) | `Copy Resource` | Change Size above RandomSpread from (10.89, 10.89) to (3, 3) and back. The ten copies move closer. Follow Offset into CopyResource. Copy Count 0 uses all 2,000 source records. Ten copies fill the 20,000 target slots. A partial copy stops at the end of the target. An offset outside the target skips the copy. |
| Create a cylinder mesh from vertex pairs | [HowTo Create a Mesh](../help/Compute%20System/General/HowTo%20Create%20a%20Mesh.vl) | `Create a Mesh` | Change Resolution from 360 to 9. Find the eight sides and the repeated pair at the seam. Restore 360. Use at least 4 pairs. |
| Move particles towards a target with damping | [HowTo Move to target](../help/Compute%20System/General/HowTo%20Move%20to%20target.vl) | `Move to target` | Change the right LFO Period from 10 to 4 seconds and back. Follow DampedInterpolation into Lerp and SetAlpha. The noise clock runs independently. |
| Blend a sphere into a box | [Example Dynamically Blend Shapes](../help/Compute%20System/General/Example%20Dynamically%20Blend%20Shapes.vl) | `Dynamically Blend Shapes` | Open the Visual class. In Animation, change the LFO Period from 10 to 4 seconds and back. Compare the shapes over a cycle. The resource still holds one million particles. |
| Interpolate scattered samples with inverse distance weighting | [Reference IDW](../help/Compute%20System/Util/Reference%20IDW.vl) | `Reference IDW` | Turn off Enable above Raymarch on the right. The wireframe box disappears while the sample sprites remain. Turn it back on. Compare IDW (Buffer) and IDW (Texture) using the same reference points. |

## Select points and draw indirectly

Start with the argument buffer in **Use Indirect Renderer**. Compare one instance per sample in **charts** with one per segment in **LineStrips**.

For selection, start with **Draw Selection Indirect**. Follow the red sphere or the moving center. Use **Select Elements with AppendBuffer** for positions on the CPU, **Indirect Selection** to update matching IDs on the GPU and **Select Indices** to keep a history.

| Task | Help patch | Search in Learn | Try this |
| --- | --- | --- | --- |
| Draw one point per instance with indirect arguments | [HowTo Use Indirect Renderer](../help/Rendering/HowTo%20Use%20Indirect%20Renderer.vl) | `HowTo Use Indirect Renderer` | Set Count to 256, then restore 4096. Follow Count to RandomSpread and DrawArgsBuffer. InstanceID reads one position per quad. Fewer points fill the same space. |
| Draw bars and markers from a shared chart buffer | [HowTo Use Indirect Renderer for charts](../help/Rendering/HowTo%20Use%20Indirect%20Renderer%20for%20charts.vl) | `Renderer for charts` | Set Columns to 50 instead of 100. Five rows become shorter. Restore 100. Each IndirectRenderer (Count) draws 500 instances. IdToCell places the samples. |
| Connect adjacent samples without joining the rows | [HowTo Use Indirect Renderer LineStrips](../help/Rendering/HowTo%20Use%20Indirect%20Renderer%20LineStrips.vl) | `Renderer LineStrips` | Turn solid off and back on. Each of five rows stays separate. The index buffer holds 495 pairs for 500 samples. Open GetPos to see how each endpoint reads its height. |
| Draw only the selected points in a second pass | [HowTo Draw Selection Indirect](../help/Compute%20System/Selection/HowTo%20Draw%20Selection%20Indirect.vl) | `Draw Selection Indirect` | Set Range inside Select to 0 and restore 1.86. Only the red dots disappear. Follow IndicesSelectStage to the right BufferToRenderEntity. The red sphere marks the center. |
| Read selected positions back to the CPU | [HowTo Select Elements with AppendBuffer](../help/Compute%20System/Selection/HowTo%20Select%20Elements%20with%20AppendBuffer.vl) | `Select Elements with AppendBuffer` | Change Range from 1.86 to 0. Wait for Number Of Elements to reach 0 and the green spheres to disappear. Restore 1.86. AppendItem stores positions. ReadBack fetches the occupied part. |
| Move and recolor selected points on the GPU | [HowTo Indirect Selection](../help/Compute%20System/Selection/HowTo%20Indirect%20Selection.vl) | `HowTo Indirect Selection` | Turn Show large hits off and back on. The extra red sprites disappear while small red points remain. IndexBuffer (FrameReset) supplies both IndicesDispatcher and the second draw. |
| Accumulate time inside a moving selection | [HowTo Select Indices](../help/Compute%20System/Selection/HowTo%20Select%20Indices.vl) | `Select Indices` | Turn Reset age on, then off. The colors clear and gradually return. Reset (Indices) clears the current list every frame. Age persists between visits to the selection. |

## Explore neighborhoods and paths

Start with **VoronoiTracking** to see how the moving points are connected. In **Follow Networks** each group has a goal. In **Search Paths** the walkers share a goal. Compare the values stored on edges in **Network Trails** with the signals written to nodes in **Network Signals**.

Use `GetMaxNeighbors` after `VoronoiTracking` to size the edge buffer and decode edge IDs. The node limits Max Neighbors to 1 through 64 and to the number of four-byte entries that fit per point. A change in the effective width or point count discards the previous lists. Keep RandomSamples positive to discover new neighbors after a resize.

| Task | Help patch | Search in Learn | Try this |
| --- | --- | --- | --- |
| Find nearby points and draw the edges within a radius | [Reference VoronoiTracking](../help/Compute%20System/Neighborhood/Reference%20VoronoiTracking.vl) | `VoronoiTracking` | Set Max Distance to 0.03 and restore 1. The white points remain as most colored edges disappear. VoronoiTracking samples candidates and retains up to eight neighbors here. Use a positive distance for this color mapping. |
| Follow a network toward or away from a goal | [HowTo Follow Networks](../help/Compute%20System/Neighborhood/HowTo%20Follow%20Networks.vl) | `Follow Networks` | Turn Show walkers off, then on. GetNeighborInfo supplies the network behind the colored walkers. Turn Steer Away off to let PathToTargetClosest choose the neighbor nearest the goal. Restore it to select the farthest. |
| Search paths through neighbors toward a shared goal | [HowTo Search Paths](../help/Compute%20System/Neighborhood/HowTo%20Search%20Paths.vl) | `Search Paths` | Turn Target lines on and back off. The red segments connect walkers to their current nodes. TrajectoryNeighborTo compares squared distances to Goal. Depths 0 checks immediate neighbors. Extra steps add local lookahead without guaranteeing a shortest path. |
| Read trail weights on network edges | [Reference Network Trails](../help/Compute%20System/Neighborhood/Reference%20Network%20Trails.vl) | `Network Trails` | Turn Show walkers on to see the white paths over the colored edges. NetworkTrails updates edge weights before IntegrationStage. Follow the buffer through Hue scale to the line color. Turn Show walkers off again. |
| Send pulses across a network | [Example Network Signals](../help/Compute%20System/Neighborhood/Example%20Network%20Signals.vl) | `Network Signals` | Set Burst size beside the LFO to 0. Let the red pulses fade, then restore 30. Open the local NetworkSignals process to see how each signal contributes to both endpoints. |

## Explore compute textures and feedback

Start with **Write To Texture**. Compare **Use Sample** and **Use Average** with the same block size. The first reads UVs, the second averages a neighborhood. Then choose a branch. Diffusion smooths a field, Game of Life and Reaction Diffusion update local state, and the two fluid examples compare visual feedback with velocity transport.

| Task | Help patch | Search in Learn | Try this |
| --- | --- | --- | --- |
| Write noise into a plane and a volume | [HowTo Write To Texture](../help/Compute%20System/Texture/HowTo%20Write%20To%20Texture.vl) | `HowTo Write To Texture` | Set the left Frequency to (0.025, 0.025, 0.025) and restore (0.11, 0.11, 0.11). DispatchThreadId selects a cell in each TextureResource. |
| Sample a compute texture with UVs | [HowTo Use Sample](../help/Compute%20System/Texture/HowTo%20Use%20Sample.vl) | `Use Sample` | Set Block size to 8, then restore 2. Compare the PCG3D source with the SampleLevel read at index / resolution. Keep the divisor positive. |
| Average nearby texels by cell index | [HowTo Use Average](../help/Compute%20System/Texture/HowTo%20Use%20Average.vl) | `HowTo Use Average` | Repeat the block experiment. Compare the smoothed edges with the UV read above. Start here for Average. |
| Diffuse a square over time | [HowTo Use Average To Diffuse](../help/Compute%20System/Texture/HowTo%20Use%20Average%20To%20Diffuse.vl) | `HowTo Use Average To Diffuse` | Set Mix to 0 and press Add square. Restore 0.87 and watch the edges soften over repeated steps. |
| Diffuse a trail through a 3D grid | [HowTo Use Average To Diffuse 3D](../help/Compute%20System/Texture/HowTo%20Use%20Average%20To%20Diffuse%203D.vl) | `Use Average To Diffuse 3D` | Toggle Show source off and on. Follow CellToPosition into the volume and SampleTexture3DBox back to the ray. |
| Count eight neighbors in Game of Life | [HowTo Game of Life](../help/Compute%20System/Texture/HowTo%20Game%20of%20Life.vl) | `Game of Life` | Turn Apply rules off and on. The moving disk still writes cells. Neighborhood2D (8 Moore) supplies the eight values for each sum. |
| Grow a reaction diffusion pattern | [HowTo Reaction Diffusion](../help/Compute%20System/Texture/HowTo%20Reaction%20Diffusion.vl) | `Reaction Diffusion` | Compare 1 and 20 steps per frame after Reset. Follow Laplace2D (8 Karl Sims) and the reaction term for A and B. |
| Displace a plane with a fading texture trail | [HowTo Fake Fluid](../help/Compute%20System/Texture/HowTo%20Fake%20Fluid.vl) | `Fake Fluid` | Set Height to 0, then restore 1.3. Compare the red trail, the normals and the moving surface. Open the local Liquid process to inspect the feedback. |
| Transport dye in a 2D velocity field | [HowTo Fluid Simulation](../help/Compute%20System/Texture/HowTo%20Fluid%20Simulation.vl) | `Fluid Simulation` | Set Dye transport to 0 and restore 20. Open the local Fluid2D process for the pressure projection and ApplyFluid2D for dye transport. |

## Explore 3D fluids and particle coupling

Start with **Fluid Introduction** to see how the fields fit together. **Glowing Fluid** animates the sources. **Using Fluid3D with Particles** reads the velocity field into a separate particle simulation. **Dissolve Particles Spheres** combines both ideas. In the last two examples, ComputeSystem updates the fluid before the particle stages. Both use a fixed fluid step of 1/60 s per update.

For the two particle time steps and a comparison with `EulerAccel`, press F1 on `IntegrationStage` or open [HowTo Use Simulation Stage](../help/Particles/Simulation/HowTo%20Use%20Simulation%20Stage.vl).

Both particle examples use `IntegrationStage` in `DirectVelocity` mode. Particle motion and age use the frame delta. In **Using Fluid3D with Particles**, `Texture3DForceField` writes velocity in `Pre Integration`. Leave `Force` open to use that value. In **Dissolve Particles Spheres**, follow `Vector` through `Limit` to `Force`. This caps speed at 3.5 before moving each particle. In this mode, `Force` supplies velocity directly, independent of mass.

Follow `IsAlive.Not` to the renderer’s `Skip` pin. Expired particles disappear even if the buffer still contains a position and velocity. On the next update, `EmissionStage` can reuse the slot immediately. A new particle starts at age zero and takes its first step in that same update.

| Task | Help patch | Search in Learn | Try this |
| --- | --- | --- | --- |
| See how two sources feed density and color into a 3D fluid grid | [Explanation Fluid Introduction](../help/Fluid/3d/Explanation%20Fluid%20Introduction.vl) | `Fluid Introduction` | Change the cyan Density from 2 to 0 and restore 2. Compare the red and cyan plumes. Follow the fields through FluidEntity and Fluid3D. Iteration Count controls the pressure solve. |
| Make glowing trails with moving fluid sources | [Example Glowing Fluid](../help/Fluid/3d/Example%20Glowing%20Fluid.vl) | `Glowing Fluid` | Change Orbit Radius from 1.65 to 0.8. Restore 1.65 and pulse Simulation Reset. Follow the two SDFOperator calls for color and the BlendOperator for velocity. |
| Steer particles with a fluid velocity texture | [Example Using Fluid3D with Particles](../help/Fluid/3d/Example%20Using%20Fluid3D%20with%20Particles.vl) | `Using Fluid3D with Particles` | Set Strength on Texture3DForceField to 0. Observe the next generation of particles, then restore 0.24. Toggle Show Obstacles to reveal the obstacle field. Show Volume draws the velocity field. |
| Dissolve two spheres into particle trails | [Example Dissolve Particles Spheres](../help/Fluid/3d/Example%20Dissolve%20Particles%20Spheres.vl) | `Dissolve Particles Spheres` | Set Strength on Texture3DForceField to 0 for one orbit and restore 0.27. The emitters still trace a ring at zero strength. Compare its smooth edges with the uneven trails at 0.27. Follow SphereEmitter and AgeOverLifeTime to see when each particle grows and fades. |

## Emit and observe particles

Start with a click in **ParticleSystem**. Then separate three questions. Where does a point start? When may a slot in a buffer be reused? Which data reaches the screen or the CPU? **Emission Stage** compares two emitters. **Probability Recycler** and **One Loop Emission** show different ways to reuse slots.

| Task | Help patch | Search in Learn | Try this |
| --- | --- | --- | --- |
| Emit particles on click and change their lifetime | [HowTo Use ParticleSystem](../help/Introduction/HowTo%20Use%20ParticleSystem.vl) | `ParticleSystem` | Click in the scene. Compare Lifetime 4 and 1 on SetCommonAttributes. Restore 4 and click again. |
| Sample points and face normals on a box | [Reference RandomBoxSurface](../help/Compute%20System/Math/Reference%20RandomBoxSurface.vl) | `RandomBoxSurface` | Change Radius on SphereRandom from 0 to 0.27. The dots spread away from the faces. The red lines keep their directions. Restore 0. |
| Distribute points evenly over a sphere | [Reference Fibonacci Sphere](../help/Math/Vector/Reference%20Fibonacci%20Sphere.vl) | `Fibonacci Sphere` | Change COUNT from 500 to 100. The gaps grow while the sphere keeps its radius. Restore 500. |
| Combine two emitters in one particle pool | [Reference Emission Stage](../help/Particles/Emission/Reference%20Emission%20Stage.vl) | `Emission Stage` | Turn off Enabled at ProbabilityEmitter. Watch a full pulse. The right source stops adding points while the left continues. Turn it back on. |
| Recycle dead particles with a varying probability | [Reference Probability Recycler](../help/Particles/Emission/Reference%20Probability%20Recycler.vl) | `Probability Recycler` | Set Peak from 0.03 to 0. Wait for the old points to disappear. Restore 0.03 and watch the next pulse. |
| Emit and integrate particles in one compute pass | [Reference One Loop Emission](../help/Particles/Emission/Reference%20One%20Loop%20Emission.vl) | `One Loop Emission` | Set Chance from 0.0074 to 0. The cloud clears over three seconds as particles expire. Restore 0.0074 to see new points. |
| Read emitted positions back to the CPU | [HowTo Readback emit values](../help/Particles/Emission/HowTo%20Readback%20emit%20values.vl) | `Readback emit` | Change Max per frame from 1000 to 8. Watch Amount over a full pulse. The list can retain its last result between pulses. Restore 1000. |
| Spawn particles from another particle buffer | [HowTo Use 2 Particle Systems](../help/Particles/Emission/HowTo%20Use%202%20Particle%20Systems.vl) | `2 Particle Systems` | Change Lifetime from 1.17 to 0.1. The trails shrink while the magenta source points remain. Restore 1.17. Try Amount above Source count. Each source still spawns at most one trail particle per frame. |
| Emit particles where camera rays meet a distance field | [HowTo Emit particles based on Camera and sdf](../help/Particles/Emission/HowTo%20Emit%20particles%20based%20on%20Camera%20and%20sdf.vl) | `based on Camera` | Set Probability on ProbabilityRecycler from 0.03 to 0. Wait three seconds for existing particles to expire. Look for the surface, then restore 0.03. |
| Fade particle size with camera distance | [HowTo Fade Particle Size Based On Camera Pos](../help/Particles/General/HowTo%20Fade%20Particle%20Size%20Based%20On%20Camera%20Pos.vl) | `Fade Particle Size` | Change Fade end from 3 to 15. More spheres stay small across the scene. Restore 3 and move the camera toward the cloud. |
| Turn a depth map and a color image into a point cloud | [HowTo Use A depth Map](../help/Particles/General/HowTo%20Use%20A%20depth%20Map.vl) | `depth Map` | In XYZ scale, change Z from -1 to 0. View the flowers from the side. The points form a flat sheet and keep their colors. Restore -1. |
| Write particle colors into a 3D texture | [Reference AttributeToTexture](../help/Particles/General/Reference%20AttributeToTexture.vl) | `AttributeToTexture` | Turn off Enabled on BufferToRenderEntity. The sprites disappear while the colored volume remains. Turn it back on. |
| Visualize particle occupancy in a volume | [Reference Presence Texture](../help/Particles/General/Reference%20Presence%20Texture.vl) | `Presence Texture` | Turn on Enabled at BufferToRenderEntity to draw white points over the volume. Compare the points with the trail. Turn it off again. |

**Readback or GPU lookup?** Readback emit values sends positions to the CPU. In 2 Particle Systems, GetObject reads a source entry on the GPU. Min and Max limit the request to the available source points. An invalid GetObject index returns a zero-filled object, which would otherwise spawn particles at the origin. For the two volume examples, compare the attribute stored in each cell. AttributeToTexture writes particle color. PresenceTexture shows occupancy.

## Particle forces, integration and collisions

Start with **Simulation Stage** to see where a force enters the update. Compare independent kicks with a field sampled at the particle position. Then follow a particle to a wall or a surface. The two integration examples at the end show how to build a custom step.

| Task | Help patch | Search in Learn | Try this |
| --- | --- | --- | --- |
| Compare acceleration and prescribed velocity | [HowTo Use Simulation Stage](../help/Particles/Simulation/HowTo%20Use%20Simulation%20Stage.vl) | `Simulation Stage` | On IntegrationStage, switch Integration Mode from EulerAccel to DirectVelocity. New particles now move at the field velocity immediately. After three seconds, restore EulerAccel. Trace Step Size and Step Size Age back to TimeDifference. |
| Spread particles with random kicks from BrownianMotion | [HowTo Use BrownianForce](../help/Particles/Simulation/HowTo%20Use%20BrownianForce.vl) | `BrownianForce` | Lower Strength from 0.95 to 0.1. New particles stay closer to the center. Allow 10 seconds for the old particles to expire, then restore 0.95. |
| Swirl particles with a curl noise field | [HowTo Use CurlForce](../help/Particles/Simulation/HowTo%20Use%20CurlForce.vl) | `CurlForce` | Change Strength from 0.1 to 0. After six seconds only the small launch velocities remain. Look for the round emission area. Restore 0.1 to bring back the swirls. |
| Keep particles inside a box or wrap at its edges | [Reference AlignedBoxConstraint](../help/Particles/Simulation/Reference%20AlignedBoxConstraint.vl) | `AlignedBoxConstraint` | Change Mode from Clamp to Wrap. Follow particles at the right wall. They reappear on the opposite side while the box stays fixed. Restore Clamp. |
| Bounce particles off a signed distance field with SDFCollider | [HowTo Use Collision](../help/Particles/Simulation/HowTo%20Use%20Collision.vl) | `Use Collision` | Change Shape index from 2 to 1. Watch the particles hit the changing surface instead of the combined shapes. Restore 2. Toggle Enabled on Collision to let particles through, then turn it back on. |
| Render repeated obstacles and collide particles with the same field | [HowTo Use SDF Repeat for Collision](../help/Particles/Simulation/HowTo%20Use%20SDF%20Repeat%20for%20Collision.vl) | `SDF Repeat` | Raise Bounce from 0.18 to 0.9. Watch newly arriving particles after contact. The spacing of the ridges stays the same. Restore 0.18. |
| Attract particles to an SDF surface and keep them close | [HowTo Use ConformToSDF](../help/Particles/Simulation/HowTo%20Use%20ConformToSDF.vl) | `ConformToSDF` | Turn on Enable at LineFromTo. Each red line shows the contribution from ConformToSDF stored in Target before integration. The dots still show positions. Turn Enable off again. |
| Sample a velocity field twice per step with Runge Kutta 2 | [HowTo Use Runge Kutta2 Integrator](../help/Particles/Simulation/HowTo%20Use%20Runge%20Kutta2%20Integrator.vl) | `Runge Kutta2` | Set all three Frequency components from 0.69 to 0. Every particle now samples the same noise coordinate. The starting cube keeps its shape. Restore 0.69 on all axes. |
| Compare particle integration with damping and drag | [Reference Integration](../help/Particles/Simulation/Reference%20Integration.vl) | `Reference Integration` | Change Index from 1 to 2. Set Drag from 2.11 to 0. Particles now accelerate without resistance. Wait five seconds, then restore Drag to 2.11 and Index to 1. |

**Which surface behavior?** AlignedBoxConstraint limits coordinates after integration. Collision responds to contact with a surface. ConformToSDF contributes a force even at a distance. In SDF Repeat for Collision, open CreateSDF to find DomainRepeat.

**Which integration node?** IntegrationStage runs the update. IntegrationStage (Region) can sample a field more than once in a step. Reference Integration builds a ComputeStage from individual operations. All four paths share one IntegrateAge after Switch. At Index 3, keep Step Size Age on Integrate at 0 so particles live for the same five seconds as at indices 0 to 2.

## Particle steering, fields and trails

Start with **Reference Wander** for one steering rule. Follow the three paths below to compare vector sources, sensor feedback and trails. For the motion step itself, see [particle integration](#particle-forces-integration-and-collisions).

### From targets to fields

Compare a target with a field. In **2D VectorFields** the field supplies velocity directly. **FlowFieldFollow** steers toward a field vector. The ocean example reads a texture and **Use Jumpflood** finds targets from a mask.

| Task | Help patch | Search in Learn | Try this |
| --- | --- | --- | --- |
| Steer a wandering particle with radius and jitter | [Reference Wander](../help/Particles/Steering/Reference%20Wander.vl) | `Reference Wander` | Raise Wander Radius from 0.32 to 0.8. Watch the circle grow. Restore 0.32, then change Wander Jitter from 0.05 to 0.2 to move the target faster. Restore 0.05. |
| Pursue a moving target and flee at close range | [HowTo Seek And Flee](../help/Particles/Steering/HowTo%20Seek%20And%20Flee.vl) | `Seek And Flee` | Set Min Distance on FleeEvade from 1.08 to 0. Watch the particles close in on the red sphere. Restore 1.08. Change Prediction from 45 to 0 to bring the two targets together, then restore 45. |
| Move particles with a 2D noise vector field | [Example 2D VectorFields](../help/Particles/Templates/Example%202D%20VectorFields.vl) | `2D VectorFields` | Set both Frequency values from 2.55 to 0. All positions sample the same vector. Wait five seconds for the old particles to expire, then restore 2.55 on both axes. |
| Follow a flow field and avoid a moving target | [HowTo FlowFieldFollow](../help/Particles/Steering/HowTo%20FlowFieldFollow.vl) | `FlowFieldFollow` | Set Strength on FlowFieldFollow from 0.3 to 0. New particles still avoid the target. Restore 0.3 and compare the paths away from the target. |
| Read ocean currents from a vector texture | [HowTo Use Textures as VectorField](../help/Particles/Simulation/HowTo%20Use%20Textures%20as%20VectorField.vl) | `Textures as VectorField` | Set Strength from 0.5 to 0. Wait five seconds and compare the remaining motion with the current map. Restore 0.5. Keep Normalized Texture Data on. |
| Steer particles toward a mask with jump flooding | [HowTo Use Jumpflood](../help/Particles/Simulation/HowTo%20Use%20Jumpflood.vl) | `Use Jumpflood` | Change Index from 2 to 0. Compare direct position updates with drag at 2. Restore 2. To study the distance lookup on its own, open Reference Jumpflood. |

### From sensors to feedback

Start with the sensor geometry. In **Set Density Follow** the particles read a separate volume. In **SlimeMold** they write the next field themselves. For the occupancy grid alone, see [Reference Presence Texture](../help/Particles/General/Reference%20Presence%20Texture.vl).

| Task | Help patch | Search in Learn | Try this |
| --- | --- | --- | --- |
| Place particle probes for obstacle avoidance | [HowTo Set Probes](../help/Particles/Steering/HowTo%20Set%20Probes.vl) | `Set Probes` | Increase Side Range from 0.25 to 0.5. Look for a wider spread around each particle. Restore 0.25. Toggle Enabled at DebugProbes off and on to isolate the obstacle. |
| Use a density texture to steer particles | [HowTo Set Density Follow](../help/Particles/Steering/HowTo%20Set%20Density%20Follow.vl) | `Density Follow` | Turn Invert on DensityFollow off. Compare where particles gather relative to the visible volume. Turn Invert back on. See HowTo Set Probes for the sensor geometry. |
| Create slime mold patterns with particle feedback | [Example SlimeMold](../help/Particles/Steering/Example%20SlimeMold.vl) | `SlimeMold` | Raise Side Range from 0.12 to 0.25. Watch how the paths branch as the sensors sample farther apart. Restore 0.12. Compare with HowTo Set Density Follow, which uses a separate noise field. |

### From leaders to trails

The small Wanderer example uses Trails and two buffers. Use TrailsSimulation in **Reference Trails** to change the motion of the followers separately. Its follower buffer has 700,000 entries.

| Task | Help patch | Search in Learn | Try this |
| --- | --- | --- | --- |
| Draw trails behind wandering particles | [Example Wanderer Trails](../help/Particles/Steering/Example%20Wanderer%20Trails.vl) | `Wanderer Trails` | Turn off Show leaders. Follow the remaining lines, then turn the leaders back on. Raise Wander Jitter from 0.06 to 0.2 to change the turns. Restore 0.06. |
| Simulate lead and follower particles in separate buffers | [Reference Trails](../help/Particles/Trails/Reference%20Trails.vl) | `Reference Trails` | Turn Wide lines off to compare the two line renderers, then turn it back on. Toggle Show points to see the sampled positions. Leave Show points off. |

## Optical flow and particle motion

Start with the white lines on the bundled video. Compare the next two examples on the same footage. One uses speed to select births. The other uses a vector to steer particles. The last example uses a repeatable ring sequence to compare current flow with its history.

| Task | Help patch | Search in Learn | Try this |
| --- | --- | --- | --- |
| Draw motion vectors over video | [Example Flow Lines For Optical Flow](../help/Compute%20System/Examples/Example%20Flow%20Lines%20For%20Optical%20Flow.vl) | `Flow Lines For Optical Flow` | Turn off Show backgrounds. Follow the white lines along a moving edge, then turn the backgrounds back on to compare the lines with the video. |
| Emit particles near moving edges | [Example Use Optical Flow For Emission](../help/Particles/Simulation/Example%20Use%20Optical%20Flow%20For%20Emission.vl) | `Optical Flow For Emission` | Lower Threshold from 0.15 to 0.01. Watch the quieter parts of the video start to emit. Restore 0.15 and wait for the extra particles to fade. |
| Steer existing particles with video motion | [Example Steer Particles with Optical Flow](../help/Particles/Simulation/Example%20Steer%20Particles%20with%20Optical%20Flow.vl) | `Steer Particles with Optical Flow` | Set Strength on Texture2DVectorField from 500 to 0. Particles still appear but stop following the moving edges. Restore 500 and compare their paths. |
| Compare two ways to advect optical flow | [Example Use Optical Flow](../help/Compute/Texture/Example%20Use%20Optical%20Flow.vl) | `Use Optical Flow` | Turn on Additive. Compare the trails in the Advection window with the current flow. Watch the particles respond to the same selection, then turn Additive off. |

## Rendering particles and instances

For the coordinate chain, start with [Patching a draw shader](#project-a-point-in-a-draw-shader). To choose a shape, compare the two six-way switches. Both use the same order from 0 to 5. The examples below separate the source of the positions from the method used to draw them.

### From points to shaded spheres

| Task | Help patch | Search in Learn | Try this |
| --- | --- | --- | --- |
| Draw spheres from mesh vertices | [HowTo Draw sphere imposters](../help/Geometry/HowTo%20Draw%20sphere%20imposters.vl) | `Draw sphere imposters` | Lower Count on RandomMesh from 3000 to 300. Look at the outline and highlights of one sphere. Restore 3000. |
| Render a buffer as spheres with shadows | [HowTo Render Sphere Imposters](../help/Compute%20System/Rendering/HowTo%20Render%20Sphere%20Imposters.vl) | `Render Sphere Imposters` | Turn off Is Shadow Caster. Compare the ground below the cluster with the highlights on the spheres. Turn the shadows back on. |
| Compare sprites and compute quads | [Reference PointQuadComputeRenderer](../help/Compute/Draw/Reference%20PointQuadComputeRenderer.vl) | `PointQuadComputeRenderer` | Turn off Show quads. Leave Show sprites on to see the small marks. Turn Show quads back on and change Orientation from 0 to 0.125, then restore 0. |

### From one shape to several materials

| Task | Help patch | Search in Learn | Try this |
| --- | --- | --- | --- |
| Switch between six particle draw shaders | [HowTo Render Particles With DrawShader](../help/Particles/Rendering/HowTo%20Render%20Particles%20With%20DrawShader.vl) | `Particles With DrawShader` | Change Technique from 1 to 5 to replace sprites with boxes. Try 0 for points. Restore 1 and change Sprite image from 2 to 0 and back. |
| Switch between particle material extensions | [HowTo Render Particles With Material](../help/Particles/Rendering/HowTo%20Render%20Particles%20With%20Material.vl) | `Particles With Material` | Set Change Technique from 5 to 2. Compare the round silhouettes and the shadows with the boxes. Restore 5. |
| Draw several shapes at once from one particle buffer | [HowTo Render Particles With Multiple Materials](../help/Particles/Rendering/HowTo%20Render%20Particles%20With%20Multiple%20Materials.vl) | `Particles With Multiple Materials` | Reduce Width on LineFromToWidth from 0.01 to 0.001. Look for pairs of spheres in the outer shell. Restore 0.01. |
| Align boxes with particle velocity | [HowTo Render Boxes](../help/Particles/Rendering/HowTo%20Render%20Boxes.vl) | `Render Boxes` | Set Direction from (0.45, 0, 0) to (0, 0.45, 0). Watch new boxes travel upwards. Restore (0.45, 0, 0). |
| Rotate and stretch a moving sprite | [HowTo Rotate and Scale Sprite](../help/Particles/Rendering/HowTo%20Rotate%20and%20Scale%20Sprite.vl) | `Rotate and Scale Sprite` | Change Stretch from 100 to 0. The triangles still turn, but no longer stretch along their path. Restore 100. |

### From repeated meshes to moving instances

For instances that face their direction of travel, compare **Render Boxes** with **Use InstancedRenderer**. The first builds three axes with `OrientAlongVelocity`. The second connects particle velocity through `Normalize` to the `Direction` input of `InstancedRenderer`. For a stationary mesh, choose an explicit direction before normalizing.

| Task | Help patch | Search in Learn | Try this |
| --- | --- | --- | --- |
| Place many copies of one mesh | [HowTo Use Instanced Renderer](../help/Compute%20System/Rendering/HowTo%20Use%20Instanced%20Renderer.vl) | `Use Instanced Renderer` | Reduce Count from 10000 to 1000 to see individual rings. Change the seed from 3 to 4, then restore 3 and 10000. |
| Instance a mesh on moving particles | [HowTo Use InstancedRenderer](../help/Particles/Rendering/HowTo%20Use%20InstancedRenderer.vl) | `Use InstancedRenderer` | Change Scale from (0.12, 0.12, 0.12) to (0.04, 0.2, 0.04). Compare the silhouettes, then restore the three values to 0.12. |
| Bounce sphere imposters off a surface | [HowTo Use Imposter Renderer](../help/Particles/Rendering/HowTo%20Use%20Imposter%20Renderer.vl) | `Use Imposter Renderer` | Raise Bounce from 0.1 to 0.8. Watch how high the spheres rebound, then restore 0.1. |

### From surfaces to accumulated images

| Task | Help patch | Search in Learn | Try this |
| --- | --- | --- | --- |
| Raymarch an opaque shape for each particle | [HowTo Raymarch Particles](../help/Particles/Rendering/HowTo%20Raymarch%20Particles.vl) | `Raymarch Particles` | Reduce Count from 20000 to 2000 to separate the surfaces. Follow the changing outline of one sprite, then restore 20000. |
| Compare layers inside transparent particles | [HowTo Raymarch Particles Transparent](../help/Particles/Rendering/HowTo%20Raymarch%20Particles%20Transparent.vl) | `Raymarch Particles Transparent` | Set Max Layers from 40 to 1 to isolate the first layer. Restore 40 and compare overlapping surfaces. |
| Accumulate particle colour in a texture | [Reference Use TextureRenderer](../help/Compute%20System/Rendering/Reference%20Use%20TextureRenderer.vl) | `Use TextureRenderer` | Change Light from 0.83 to 0.45. Compare the brightness of fresh particles while the pattern moves. Restore 0.83. |
| Fade particle trails in a feedback texture | [HowTo TextureTrails](../help/Particles/Rendering/HowTo%20TextureTrails.vl) | `TextureTrails` | Turn off Show Red Debug Particles. Lower History Decay from 0.98 to 0.8 and watch the trails shorten. Restore 0.98 and turn the red marks back on. |

## Fonts, glyphs and GPU labels

For a fixed grid, start with ShaderToyFontAtlas. For text with variable character widths, follow the MSDF examples from the atlas to one label per position and then to rotated text. The PNG and its JSON metrics must travel together.

| Task | Help patch | Search in Learn | Try this |
| --- | --- | --- | --- |
| Sample one cell of a font texture | [HowTo Use ShaderToyFontAtlas](../help/Rendering/Font/HowTo%20Use%20ShaderToyFontAtlas.vl) | `ShaderToyFontAtlas` | Set ID on the first FlipBookUV from 53 to 54. The selected digit changes from 5 to 6. Restore 53, then replace WE with GO and back. |
| Read a multi-channel distance field font | [HowTo Use MSDF FontAtlas](../help/Rendering/Font/HowTo%20Use%20MSDF%20FontAtlas.vl) | `MSDF FontAtlas` | Change the first Text input from WE to GO. Check the first mask preview and the output window. Restore WE. |
| Label positions with words and numbers | [HowTo Use MSDF Font with ComputeSystem](../help/Rendering/Font/HowTo%20Use%20MSDF%20Font%20with%20ComputeSystem.vl) | `MSDF Font with ComputeSystem` | Change Word on AddText_String from 0 to 1. Look for ARE instead of WE, then restore 0. Try Frac Digits at 0 to round the decimal label, then restore 3. |
| Arrange text along circular paths | [HowTo Use MSDF Font with ComputeSystem Rotated](../help/Rendering/Font/HowTo%20Use%20MSDF%20Font%20with%20ComputeSystem%20Rotated.vl) | `ComputeSystem Rotated` | Change the shared Radius of the numeric labels from 6 to 3. Watch the numbers move inward while the other rings keep their radius. Restore 6. |

## Cubemaps, panoramic slices and box projections

For six images on a sphere, start with Cubemap. For a live capture, use SceneCubemap. For a numbered flat atlas, start with BoxGrid_Atlas. The panoramic examples compare the original scene with a second view of its projection.

### From cubemap to panoramic slice

For a display wrapped around a column, follow **CylindricalSliceRenderer** from the camera atlas to the cylinder. Try 3 and 6 views. Each camera renders a perspective image. The patch converts the angle around the column to a horizontal texture coordinate with `Tan`. It leaves the vertical texture coordinate unchanged. Height at unit depth sets the visible height one unit in front of each camera.

If the left sphere in **Validation** is black, first check the UV seam. In **EquirectangularSliceRenderer**, set both rotations to 0 and UV offset to (0.5, 0). The purple box should appear on both outer spheres. The middle sphere compares their red channels. Red alone marks a contribution from the cubemap, green alone from the slice. The shared area can appear yellow.

| Task | Help patch | Search in Learn | Try this |
| --- | --- | --- | --- |
| Sample a cubemap from six image files | [Reference Cubemap](../help/Rendering/Reference%20Cubemap.vl) | `Reference Cubemap` | Turn off Use FilePath to switch from the gallery to the basilica. Orbit the sphere and inspect the edges between faces. Turn Use FilePath back on. |
| Capture a scene as a cubemap | [Reference SceneCubemap](../help/Rendering/Reference%20SceneCubemap.vl) | `SceneCubemap` | Move Eye Position along X from -0.11 to 0.6. Compare the coloured objects on the sphere and their position in the scene. Restore -0.11. |
| Check an equirectangular panorama against a scene | [Reference EquirectangularSliceRenderer](../help/Rendering/Projection/Reference%20EquirectangularSliceRenderer.vl) | `EquirectangularSliceRenderer` | Change Horizontal Rotation from 0 to 0.125. Follow the purple box towards the edge of the slice. Restore 0. Set UV offset to (0, 0) to see the opposite hemisphere, then restore (0.5, 0). |
| Wrap a three-view atlas around a cylinder | [Reference CylindricalSliceRenderer](../help/Rendering/Projection/Reference%20CylindricalSliceRenderer.vl) | `CylindricalSliceRenderer` | Change the middle value of Atlas rotation from -0.148 to 0. Track a coloured box in the atlas and on the cylinder. Restore -0.148. Horizontal Rotation affects the spheres separately. |
| Project computed particle colours into a panoramic slice | [Example Slice 360 with TextureRenderer](../help/Compute%20System/Rendering/Example%20Slice%20360%20with%20TextureRenderer.vl) | `Slice 360 with TextureRenderer` | Change Horizontal Rotation from -0.29 to -0.04 and follow the colour bands. Restore -0.29. The noise keeps changing while the camera turns. |

### From an atlas to a projected box

| Task | Help patch | Search in Learn | Try this |
| --- | --- | --- | --- |
| Identify face order and orientation in a box atlas | [Reference BoxGrid_Atlas](../help/Rendering/Projection/Reference%20BoxGrid_Atlas.vl) | `BoxGrid_Atlas` | Turn on Enable Helper to inspect the face boundaries. Find tile 5 and check its arrow in the other views. Turn Enable Helper off again. |
| Project world positions onto a box from a viewpoint | [Reference 360 To BoxGrid](../help/Rendering/Projection/Reference%20360%20To%20BoxGrid.vl) | `360 To BoxGrid` | Move View Position along X from 0 to 2. Compare the projected points with the helper grid. Return X to 0. |
| Build a grid from repeated line masks | [Reference Liner](../help/Rendering/Reference%20Liner.vl) | `Reference Liner` | Set Brightness on the second Liner from 0.46 to 0. Compare its preview with the combined grid. Restore 0.46. |
| Compare full and cropped box projections | [Overview 360 To BoxGrid](../help/Rendering/Projection/Overview%20360%20To%20BoxGrid.vl) | `Overview 360 To BoxGrid` | Turn on Exclude Faces. Compare the remaining points in the full and cropped views. Turn it off again before moving the camera. |
| Cull projected points before drawing them | [Reference 360 To BoxGrid Cull](../help/Rendering/Projection/Reference%20360%20To%20BoxGrid%20Cull.vl) | `360 To BoxGrid Cull` | Change UV Margin from 0.01 to 0.1. Move the view slightly and inspect the boundary of the visible points. Restore 0.01. |

### From individual points to coverage

| Task | Help patch | Search in Learn | Try this |
| --- | --- | --- | --- |
| Place points on a box with an orthogonal projection | [Reference orthogonal To BoxGrid](../help/Rendering/Projection/Reference%20orthogonal%20To%20BoxGrid.vl) | `orthogonal To BoxGrid` | Lower Element Count from 400000 to 40000. Compare the gaps between projected points, then restore 400000. |
| Render a point density texture on a box | [Reference orthogonal render To BoxGrid](../help/Rendering/Projection/Reference%20orthogonal%20render%20To%20BoxGrid.vl) | `orthogonal render To BoxGrid` | Raise Element Count from 40000 to 100000. Compare the density in both views, then restore 40000. |
| Fill gaps in a projected atlas with nearby seeds | [Reference 360 Jumpflood](../help/Rendering/Projection/Reference%20360%20Jumpflood.vl) | `360 Jumpflood` | Change View Position along X from 0 to 1. Follow one boundary between two colours in the projected texture and the filled result. Restore X to 0. |

## Animated meshes from Alembic and FBX

Use the bundled files first. The five Alembic examples select the mesh at index 1 in Wave.abc. Index 0 is a transform. When changing the file, check the scene hierarchy before sampling. The two FBX patches use the fish in Reef.fbx, first for colour and then for skeletal animation.

### Sample an animated Alembic surface

| Task | Help patch | Search in Learn | Try this |
| --- | --- | --- | --- |
| Align boxes with an animated Alembic surface | [Example Spawn Boxes](../help/IO/Alembic/Example%20Spawn%20Boxes.vl) | `Spawn Boxes` | Turn on Show mesh to compare the boxes with the original surface. Turn Show mesh back off and raise the middle Size value from 0.01 to 0.08. Restore 0.01. |
| Connect pairs of points on an Alembic mesh | [Example Connect Surface Points](../help/IO/Alembic/Example%20Connect%20Surface%20Points.vl) | `Connect Surface Points` | Raise Line width from 0.001 to 0.005. Compare the connecting lines with the endpoint markers, then restore 0.001. |
| Grow strands from an animated mesh | [Example Spawn Hair](../help/IO/Alembic/Example%20Spawn%20Hair.vl) | `Spawn Hair` | Reduce Strand length from 0.15 to 0.03. Look at the outline of the raised hand and the underlying mesh. Restore 0.15. |
| Emit particles from an Alembic mesh | [Example Spawn Particles](../help/IO/Alembic/Example%20Spawn%20Particles.vl) | `Spawn Particles` | Change Motion threshold from 0.04 to 0. Watch where new particles appear on the figure. Restore 0.04 and let the older particles fade. |
| Turn an animated mesh into a distance field | [Example SDF Avatar](../help/IO/Alembic/Example%20SDF%20Avatar.vl) | `SDF Avatar` | Change Resolution from (128, 128, 128) to (64, 64, 64). Inspect the fingers and the gap between the legs. Restore all three values to 128. |

### Sample and animate an FBX model

| Task | Help patch | Search in Learn | Try this |
| --- | --- | --- | --- |
| Sample a textured FBX mesh as points | [Reference Pointcloud from FBX Model on GPU](../help/IO/FBX/Reference%20Pointcloud%20from%20FBX%20Model%20on%20GPU.vl) | `Pointcloud from FBX` | Reduce Point count from 300000 to 30000 to separate the samples. Inspect a fin and the colour boundary, then restore 300000. |
| Animate several FBX instances on the GPU | [Reference Instanced Animation From FBX Model on GPU](../help/IO/FBX/Reference%20Instanced%20Animation%20From%20FBX%20Model%20on%20GPU.vl) | `Instanced Animation From FBX` | Change the second Clip Index from 2 to 0. Compare the silhouettes across the row. Restore 2 to blend two different clips again. |

## Point clouds and Gaussian splatting

Start with Tree.ply to see position and colour as individual points. The octree examples limit the points sent to the renderer. For oriented splats, use Knot.ply or generate the attributes in a compute stage.

### From PLY points to animation

| Task | Help patch | Search in Learn | Try this |
| --- | --- | --- | --- |
| Draw points from a PLY file | [HowTo Render a PLY Pointcloud](../help/IO/PLY/HowTo%20Render%20a%20PLY%20Pointcloud.vl) | `Render a PLY Pointcloud` | Change Colour divisor from 255 to 100. Look for brighter leaves inside the same frame. Restore 255 and orbit around the tree. |
| Twist a PLY point cloud | [HowTo Transform a PLY Pointcloud](../help/IO/PLY/HowTo%20Transform%20a%20PLY%20Pointcloud.vl) | `Transform a PLY Pointcloud` | Set Angle from 0.004 to 0. Compare the trunk and the outer branches. Try 0.01 for a larger twist, then restore 0.004. |
| Draw several copies of a PLY mesh | [HowTo Render a PLY Pointcloud Multiple Times](../help/IO/PLY/HowTo%20Render%20a%20PLY%20Pointcloud%20Multiple%20Times.vl) | `Pointcloud Multiple Times` | Some trees overlap at first. Orbit to separate the copies. Change Count from 5 to 1, then to 8. Check the placement of the trees and return to 5. |
| Animate a point cloud with particles | [HowTo Animate Pointcloud](../help/IO/PLY/HowTo%20Animate%20Pointcloud.vl) | `Animate Pointcloud` | Reduce Period from 5 to 2. Watch how quickly the moving band crosses the tree. Restore 5. |

### Select visible points

Use **OctreePly BoxGrid** for groups of points in a PLY file. **360 To BoxGrid Cull** tests individual points. When comparing the two octree paths, match the viewport height and pass the same view warp to the projected culling and drawing nodes. Compare the projected images first. The selected cells in the outside view can differ.

| Task | Help patch | Search in Learn | Try this |
| --- | --- | --- | --- |
| Inspect the visible cells of a point cloud | [Reference OctreePly](../help/IO/PLY/Reference%20OctreePly.vl) | `Reference OctreePly` | Turn on Show octree cells and orbit around the tree. Move closer and compare the size of the cells on the trunk and in the crown. Turn the cells off again. |
| Compare two ways of culling for a BoxGrid | [Reference OctreePly BoxGrid](../help/IO/PLY/Reference%20OctreePly%20BoxGrid.vl) | `OctreePly BoxGrid` | Wait for Is Completed. Toggle Use BoxGrid culling. Compare the projected texture first. The outside views show the selected points in space. Turn on Show octree cells to inspect the selection. Restore culling on and cells off. |

### From stored to procedural splats

| Task | Help patch | Search in Learn | Try this |
| --- | --- | --- | --- |
| Inspect the shape of a Gaussian splat | [Reference Gaussian Splatting](../help/IO/Gaussian%20Splatting/Reference%20Gaussian%20Splatting.vl) | `Reference Gaussian Splatting` | Set Colour mode to 2. Raise Mix from 0 to 1 to see the sprites. Zoom in to compare their outlines. Restore Mix and Colour mode to 0. |
| Compare an animated splat with its source | [Example Gaussian Splatting Animation](../help/IO/Gaussian%20Splatting/Example%20Gaussian%20Splatting%20Animation.vl) | `Gaussian Splatting Animation` | Set all three Amplitude values from 0.8 to 0. Watch the left knot settle and compare it with the right one. Restore 0.8 on all three axes. |
| Colour displaced splats with a noise mask | [Example Gaussian Splatting Noise](../help/IO/Gaussian%20Splatting/Example%20Gaussian%20Splatting%20Noise.vl) | `Gaussian Splatting Noise` | Set all three Amplitude values from 1.2 to 0. Compare the red region and the outline of the knot, then restore 1.2 on all axes. |
| Build Gaussian splats without a PLY file | [Example Procedural Gaussian Splatting](../help/IO/Gaussian%20Splatting/Example%20Procedural%20Gaussian%20Splatting.vl) | `Procedural Gaussian Splatting` | Reduce Count from 1000000 to 100000. Zoom in to see individual splats in the ring. Return to 1000000. |

## Continue into rendering and simulation

These are follow-up examples. Start with the small graph before exploring the larger scenes. For simulations, compare new events after restoring a control. Earlier state can persist.

| Task | Patch | Learn search | What to look for |
| --- | --- | --- | --- |
| Deform and shade a mesh | [Explanation Basic workflow](../help/Introduction/Overview/Explanation%20Basic%20workflow.vl) | `Workflow` | Change Amplitude from 2 to 0. The sphere stops wobbling and its color becomes uniform. Trace Noise to both shader stages and restore 2. |
| Use a Fuse expression in Stride | [HowTo Use Fuse To ShaderFx](../help/General/HowTo%20Use%20Fuse%20To%20ShaderFx.vl) | `ShaderFx` | Follow ToShaderFX to Pixel Root and then MeshRenderer. Toggle Torus to compare the flat surface with a curved mesh, then turn it off. |
| Inspect thread indices | [Explanation Compute Introduction](../help/Introduction/Explanation%20Compute%20Introduction.vl) | `Compute introduction` | In the lower ComputeGraph1D, change Thread Group Size from 4 to 8. At index 4, ReadBack changes from (4, 0) to (4, 4). Restore 4. |
| Explore a complete GPU scene | [Reference What is Fuse](../help/Introduction/Overview/Reference%20What%20is%20Fuse.vl) | `What is Fuse Overview` | Find the texture that carries wave state between updates. |
| Follow motion through a fluid and particle system | [Example Fuse Hero Image](../help/General/Example%20Fuse%20Hero%20Image.vl) | `Hero` | Trace the velocity field to Texture3DForceField. |
