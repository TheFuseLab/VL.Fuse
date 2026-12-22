# VL.Fuse 1.1 for vvvv gamma 8

Use gamma 8.0 on Windows x64. Keep a working copy of the old project, its assets and its original package references. For gamma 7.1, stay on the 1.0 build already working in that project.

## Changes in RC4

- Particle simulations and draw shaders now address raw GPU records by byte offset. This fixes overlapping particle data on AMD hardware. For supported packed records, out-of-range reads return zero and writes are skipped.
- Depth sorting and the ColorHistogram example now use Fuse's GPU sorter. Other CUDA nodes still require compatible hardware. On SortBuffer, leave **Is Float** off for signed integer keys and turn it on for 32-bit floating-point keys. Equal keys keep their input order.
- GPU skinning reads all four rows of each FBX transform. Custom skeletons must store parents before children, as the bundled loader does.
- Several buffer examples now specify a four-byte float stride. HowTo Use Viewer and Reference Liner show their intended outputs on startup. Fourteen examples have updated window positions for smaller displays.
- Export **HowTo Render Particles With DrawShader** with **Relative to output** and keep its original project name to include the particle texture automatically. For renamed projects, see the export instructions in the package README.

## Other changes in 1.1

- **RC3** skips empty stage pins between direct stages for the same buffer. Keep stages for that buffer together. A disabled stage with a graph or an explicit group still occupies its place in the sequence.
- A **Compute Graph** region can wrap a stage in a condition. Assign resource fields inside **ShaderNode**. A field assignment outside the bound stage now reports the field name. Earlier builds could change a local value without storing it in the buffer or texture.

- The package includes a [help index](HelpPath.md) with search terms for the examples in Learn.
- ComputeSystem keeps the optional AttributeValues input, typed output, Enabled switch and external scheduling option. Use ComputeStage (StructuredBuffer) for indexed buffers and ComputeStage (Texture) for images and volumes.
- For a fluid simulation, open **Explanation Fluid Introduction** in Learn, then **Example Glowing Fluid**. Use **Example Dissolve Particles Spheres** to follow the velocity into the particle system.
- IntegrationStage defaults to EulerAccel. Use DirectVelocity when your graph supplies velocity directly. Set any speed limit upstream and leave Force open to preserve that velocity. Position advances by velocity times the step duration. The mode uses index 3.
- Buffer operations and neighbor lookups have bounds checks. Strip indices remain nonnegative across ring wrap. Zero velocity has a defined orientation fallback.
- Rendering updates include SDF hit testing, volume depth limits, tone mapping at black and optical flow colors. A green surface or a shadow can appear while a material is compiling. Wait for the final material before comparing shapes.

## Upgrade a project copy

1. Open a copy in gamma 8. Select the intended VL.Fuse 1.1 version in the document dependencies. Avoid having a source checkout and an installed package compete for the same name.
2. Resolve additional packages first. For examples that explicitly reference VL.Addons or VL.OpenEXR, the tested gamma 8 versions were 0.5.4 and 1.0.1 respectively. Check the actual nodes in your project before removing a reference. A direct reference to a local VL file or a C# project requires its own migration.
3. Inspect unresolved nodes and pins. Check the cases below before reconnecting wires. Compare the output, including any default values on unconnected pins.
4. Save the copy, close it and reopen it. Verify the resolved package version, check the image after startup and exercise the controls that matter to your project.

Before changing a project with an older integration node, compare it with **Reference Integration**. Check travel distance, age and the speed limit with the same time step. If you supply velocity directly, check the instructions for DirectVelocity above. Avoid advancing age twice.

### Known differences in older graphs

These are cases found in saved 1.0 examples. Open the corresponding current patch in Learn for an editable reference.

| Symptom | What to check |
|---|---|
| A vector field reports that TextureInput is not a Texture | Connect the original Stride texture directly to Texture2DVectorField. Keep TextureIn (Fuse) on the branch that needs a shader input, such as SampleTexture2DBox (GridSpace). See [Textures as VectorField](../help/Particles/Simulation/HowTo%20Use%20Textures%20as%20VectorField.vl). Avoid applying the conversion twice. |
| OctreePly has a missing Ply Progress pin or OctreePlyCull no longer takes Camera | Use Progress for loading progress. Pass the camera through CameraOctreeFrustumProvider into Frustum Provider. Check the visibility margin in [OctreePly](../help/IO/PLY/Reference%20OctreePly.vl). |
| SubChannels fails to resolve in an older gradient UI | Compare the channel setup with [Gradient](../help/Color/Reference%20Gradient.vl), which uses Publish in the SubChannels category. |
| A local shaping example reports missing Curves or Graph pins | The old example had extra preview outputs. Keep the numerical Output connections and review any consumer of Curves or Graph. Compare the current [shaping functions](../help/Math/Remap/Reference%20Overview%20Shaping%20Functions.vl) before removing any connected pins. |
| 360 To BoxGrid has missing Zoom Region, State Output or ProjectPosition (CPU) | The projection interface changed. Rebuild the view warp and face selection using the [overview](../help/Rendering/Projection/Overview%20360%20To%20BoxGrid.vl) and the [projection example](../help/Rendering/Projection/Reference%20360%20To%20BoxGrid.vl). |
| UnitAxis uses a different axis | The default is +Y. Select XPositive for the previous +X result. Replace an invalid Y_Positive selection with YPositive. A connected AxisIndex takes precedence. |

For legacy FBX examples referencing a local VL.AssimpUtils project or Human.vl, compare the loader and skeleton nodes in [the current FBX example](../help/IO/FBX/Reference%20Instanced%20Animation%20From%20FBX%20Model%20on%20GPU.vl). Removing missing references alone does not migrate those nodes.

The old CheckObstacle and FluidOperator calls are retained as obsolete entry points. NuGet may still report NU1701 for AudioSwitcher.AudioApi, AudioSwitcher.AudioApi.CoreAudio and VL.Alembic. Verify projects using those packages on their destination machines.

## Tools that bind pins by numeric position

These positions compare the internal pre-integration 1.1 snapshot c5774679 with the integrated release candidate. They are zero-based indices in the symbol list, including implicit pins. This table describes that specific comparison. Older 1.0 documents can have additional differences. Prefer named pins when possible.

| Node | Input | Previous | Current |
|---|---|---:|---:|
| Sprite (Effect) | Enable | 17 | 18 |
| Sprite (Effect) | Semantics | 18 | 19 |
| Fluid3D | Update | 13 | 15 |
| FluidEntity (Spectral) | SetSimulation | 13 | 15 |
| FluidEntity (Spectral) | Post Simulation Operator | 14 | 16 |
| FluidEntity (Spectral) | Post Simulation Stage | 15 | 17 |
| FluidEntity (Spectral) | SetPostSimulationStage | 16 | 18 |

## Export check

For an interactive scene such as **HowTo Use Geometry Attributes**, choose a Windows application (WinExe). Check that the left shape changes and that closing the window ends the application. The console export of that example kept running after the close request in local testing. **Reference ValueNoise** can be tested as a console export without a persistent window. Framework-dependent x64 exports require the matching .NET 10 Desktop Runtime.
