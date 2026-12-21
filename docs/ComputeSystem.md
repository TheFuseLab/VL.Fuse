# ComputeSystem in Gamma 8

Reference `VL.Fuse` in the patch. In the Node Browser, start with
`Fuse.Compute.ComputeSystem`. Connect one or more stages to the **Compute Stage**
pin group in execution order. Use **Enabled** to pause execution. Set
**External Scheduler** only when another renderer will draw the output.

## What stays in VL

The public process keeps the optional **AttributeValues** input on Create,
the existing stage group, **External Scheduler**, **Enabled**, the concrete
**Output** of type `ComputeSystem (Spectral)` and **Has Changed**.
The spectral variant remains available for an existing spread of stages.
`ComputeStage`, `Group (ComputeStage)`, `StructuredBufferResource` and
`TextureResource` keep their VL definitions.

The spectral implementation shares one stage group with the C# runtime.
The runtime prepares resources, builds the graph and schedules each enabled
frame unless scheduling is external. A changed ticket, changed resource
allocation or explicit invalidation can trigger a rebuild. A steady graph
can keep drawing while **Has Changed** is false. When **External Scheduler**
is enabled, call Draw on the output. Both scheduling paths enter the same
runtime. Each draw starts a fresh selection scope and respects **Enabled**.

## Frame time and iterations

`DeltaTime (Global)` starts with the current VL frame duration in seconds.
Each dispatch in that frame sees the same initial value, including draws
scheduled externally. Assigning to the global inside a shader changes the
local value for the rest of that invocation. A new frame updates the input
without rebuilding the shader.

`Iteration Count` repeats a pass. For a custom integrator, divide the
elapsed time by the number of substeps when each repetition advances the
simulation. `IntegrationStage` and `OneLoopEmissionIntegration` already
divide **Step Size** and **Step Size Age** internally. Forces in the pre-
and post-integration graphs still read the full frame duration by default.

The cache inside `Integrate` tracks the force graph, the two step inputs
and the integration mode. Keep its **Force** trigger disconnected. The
particle **Force** input goes through a cache border. The clock updates
`GPUIn` outside the region, so a change in frame duration does not require
a new shader graph.

In [Seek And Flee](../help/Particles/Steering/HowTo%20Seek%20And%20Flee.vl),
`SeekPursuit` needs the time multiplier when its result is added directly
to velocity. `FleeEvade` already includes it.

The steering examples use `IntegrationStage` with **DirectVelocity**. The
pre-integration graph updates velocity and applies any speed limit. Leave
**Force** open to keep that velocity. Position advances by velocity times
the step duration. The existing modes keep their saved indices 0 through
2. **DirectVelocity** is index 3. **EulerAccel** remains the default.

For mass-based integration, a non-positive, non-finite or subnormal mass
makes the contribution from division by mass zero. A particle that already
has velocity can still move.

## Build a native structured buffer stage

Choose **ComputeStage (StructuredBuffer)** in **Fuse.Compute**. Connect
**Set** or **Group (GpuVoid)** to **ShaderNode**. Connect the stage and
**StructuredBufferResource** to **Group (ComputeStage)**. The public VL
process forwards the pins to the existing adapter. The C# kernel discovers
the scalar and vector fields used by the graph and runs the stage. A plain
attribute graph needs at least one structured field.

For a single stage you can also connect **StructuredBufferResource**
directly to **Resource** on **ComputeStage (StructuredBuffer)**. Connect
the stage to **ComputeSystem** and pass the same resource to the renderer.
Use the explicit group when a second stage depends on the first, as in
[AttributeToBuffer](../help/Compute%20System/General/Reference%20AttributeToBuffer.vl).
There the position write must run before the copy to the readback buffer.

Leave unused stage pins empty. The runtime skips unconnected pins and stages
without a graph. Direct stages for the same buffer form one group in pin order.
A different buffer or an explicit group ends that run. Disabling a stage keeps
its place in the sequence.

Use **Compute Graph** to control when the bound stage runs. Put assignments
to buffer and texture fields inside **ShaderNode**. The bound stage already
contains its reads and stores. An extra field assignment in the surrounding
region is rejected, including when **Write Attributes** is off.

An explicit **Resource** takes precedence over the enclosing group. Disconnect
it to use the group again. Switching resources invalidates the stage ticket,
even if the buffers have identical dimensions. This switches which buffer
is read and written. It does not copy data between them.

A group buffer with no field declarations during a rebuild keeps its prior
layout and storage. This lets a simulation resume after a temporary override.
Removing the last field deliberately has the same effect until a new layout
is declared or the owner is disposed. Resizing, resetting or changing the
layout can still recreate the buffer.

Linear dispatch uses **Thread Group Size** from the active resource. With
257 elements, 64 threads launch five groups and 256 threads launch two.
A custom dispatcher or a selection can specify its own width.

To inspect how a buffer becomes geometry, open
[Create a Mesh](../help/Compute%20System/General/HowTo%20Create%20a%20Mesh.vl).
Each pair of vertices shares an angle. The last pair repeats the first,
so nine pairs produce eight sides. **TriangleStrip** joins the rims and
**CullNone** lets you see the inside. The two rims stay open.

## Render the updated buffer

The [rendering examples](../help/Compute%20System/Rendering) keep the
renderer visible in VL. They use **ComputeStage (StructuredBuffer)** for
the attribute writes or particle integration.

* **HowTo Use Instanced Renderer** draws one torus per element. Reduce
  **Instance count** from 10000 to 1000 to see the gaps between rings.
* **HowTo Render Sphere Imposters** passes the size attribute to
  **SphereImposter**. Double **Max size** from 0.03 to 0.06 and compare
  the overlaps. **Jitter radius** changes the distribution of centers.
* **Reference Use TextureRenderer** recycles particles, integrates their
  motion and writes the image in that order. Compare **Resolution scale**
  at 1 and 0.25 with the same million particles. The quad still fills
  the window.
* **Example Slice 360 with TextureRenderer** runs two texture stages on
  that same buffer. One projects the slice onto the sphere and the other
  draws the background. Move **Horizontal Rotation** from 0.50 to 0.38
  and back to center the slice again.

## Follow a strip through the buffer

**StripEmitter** owns the ring position and generates the line indices.
Allocate **Strips** times **Strip Length** elements. Connect the same
resource to the group and the renderer. The emitter limits its dispatch
and index count to complete strips that fit. It refreshes the indices when
the count or strip length changes, including after a one-shot emission.

1. In **HowTo Use Line Strips**, try 40 strips instead of 200. At 4000
   points per strip this changes capacity from 800000 to 160000. The
   **Angle divisor** of 400 only affects the input to **DiskRandom**.
2. In **HowTo Render Line Strips with weights**, follow **StripBlend**
   through **SmoothStep2** to **Size**. Change **Peak width** from 0.03
   to 0.09 and back. Both renderers use the same indices. **Use effect**
   switches from the material with shadows to the draw shader.
3. In **HowTo Displace Lines**, set all three **Noise amount** components
   to zero to isolate the moving sphere. Restore 0.65 on each axis.

The two moving trails use **Integrate** in **EulerAccel** mode followed
by attribute writes inside **ComputeStage (StructuredBuffer)**. The
displacement example writes positions directly. In all three graphs the
emitter runs first. **StripId** starts at zero at the ring head in each
row. **StripBlend** is that offset divided by the strip length.

[HowTo Use Spline](../help/Compute%20System/Math/HowTo%20%20Use%20Spline.vl)
uses four points per curve. The same parameter **t** drives position and
hue. Set **Scatter radius** to zero to see the curves, then restore 0.17.

## Compare two surface queries

[Find Closest Position On SDF](../help/Compute%20System/SDF/HowTo%20Find%20Closest%20Position%20On%20SDF.vl)
uses the field gradient to estimate a nearby surface point. Change **Field**
from 2 to 0 and follow the cyan targets as the slab rotates. Restore 2.
The solver and **RayMarch** share the output of **Switch**.

[Project Position On SDF](../help/Compute%20System/SDF/HowTo%20Project%20Position%20On%20SDF.vl)
casts a ray from each white sample towards **Red Center**. The first two
writes store the sample and the red hit. The third moves away from **Blue
Center** by the sample-to-hit distance. Set **Blue Center** Y to -0.52
to bring the blue endpoints back towards the samples. Restore 1.09.

Both examples use one **ComputeStage (StructuredBuffer)**. The visible
**Group (GpuVoid)** orders the writes. **BufferToRenderEntityGroup** reads
the same resource for the point and line passes.

## Read and reuse buffer attributes

[RandomBoxSurface](../help/Compute%20System/Math/Reference%20RandomBoxSurface.vl)
stores the sampled position plus a random offset in **Position** and the inward
face normal in **Target**. Raise **Radius** from 0 to 0.27 to scatter the white dots.
Each red line still ends at **Position + Target**. Restore 0.

[Copy Resource](../help/Compute%20System/Util/Reference%20Copy%20Resource.vl)
fills one buffer before the **ForEach** copies run. **Source count × Copies**
sets the target capacity. Copy i starts at **i × Source count**. At the defaults
the last copy uses records 18,000 through 19,999. Change **Spread size** from
(10.89, 10.89) to (3, 3) to bring the clouds together, then restore both values.

[IDW](../help/Compute%20System/Util/Reference%20IDW.vl) uses inverse distance
weighting to interpolate color and size from seven moving points. The sample
group sets positions before **IDW (Buffer)** adds attributes. Drawing waits for
matching, positive strides. **IDW (Texture)** reads the same reference points
on a 192 × 192 × 8 grid. Keep the depth above one so **SampleTexture3DBox**
receives a volume. Toggle **Show volume** and **Show samples** to compare the
continuous field with the dots. Both compute paths keep running.

## Follow a network

Start with `Reference VoronoiTracking`. The ID buffer reserves one slot per
possible directed edge. Its group count follows the node count and its group
size comes from `GetMaxNeighbors`. Node IDs and positions are written before
the search. The edge renderer skips empty slots. When the effective width
or the number of nodes changes, the lists start empty. Set **RandomSamples**
above zero to find neighbors again.

`IDBuffer` stores a draw index, group and lane as a padded Int3. With
more than one group and a positive width, the element count is **Groups ×
Group Size**. Otherwise **Size** supplies the count. A nonpositive width
maps group and lane to zero. The sizing helper checks both the count
and the 16-byte stride before narrowing to a signed buffer size.
A negative or unrepresentable size yields no work.

In `HowTo Follow Networks`, the first stage initializes the edge IDs, the
second group builds the network and the last group moves the walkers.
Toggle the two layers independently. `Reference Network Trails` reads the
accumulated **float** weight per edge for its hue. The integer deposit
counter inside the process is a different buffer. `HowTo Search Paths`
updates distances to the goal before integration. Enable Target lines to
inspect the next hop.

Open the local process in `Example Network Signals` to follow a burst from
emission through integration and the endpoint writes to the fade pass.
Set Burst size to zero to let the current signals die out.

## Select the elements to draw

The four Selection examples separate the list of IDs from the work done
with that list.

* **Draw Selection Indirect** passes the result of **IndicesSelectStage**
  to **Indices** on the second **BufferToRenderEntity**.
* **Select Elements with AppendBuffer** stores positions instead of IDs.
  **ReadBack** transfers the occupied entries to the CPU for the sphere loop.
* **Indirect Selection** passes the same list to **IndicesDispatcher** and
  the second draw. Connect the dispatcher to **Index Provider** on the stage
  that edits the selected positions and colors. Turning off **Show large hits**
  leaves that stage running.
* **Select Indices** clears the list each frame. The selected points
  accumulate **Age**. **Reset age** enables a separate stage that clears
  the history for every point.

### Share a selection between stages

Keep the predicate, the producer and the order of the consuming stages visible
in the patch. In **Indirect Selection**, turn off **Walk** to hold the center
still. Change **Thread Group Size** on **IndicesDispatcher** from 256 to 64.
The same particles should move and the second draw should still use the
same IDs. Restore 256 and turn **Walk** back on. The width changes how the
work is grouped. The predicate determines membership.

The public VL **IndicesDispatcher** takes the existing **Indices** type.
Its **IndicesDispatchInfo** supplies the pre-render command, the dispatcher
and the range guard to the structured stage. Keep these together. A guard
must reject a padded lane before it fetches an index. The kernel checks the
mapped element against the current buffer before accessing its attributes.
**SelectStage** defaults to 64 threads and the standalone dispatcher to 256.

Internally, the experimental **SelectIndices** producer owns an
`IndexSelection` tied to one resource generation. Its readers share the list
within one execution. Each native dispatcher accepts 1–1024 threads. At 256
it uses the producer's indirect arguments directly. Other widths use a
single GPU thread to build private arguments from the live count. No CPU
readback is needed. A second reader can choose another width without
overwriting the first reader's arguments. Changing the resource invalidates
the old list until the producer publishes again. An append consumer removes
entries and must use its own counter snapshot.

### Choose a dispatcher

The public dispatchers stay editable in VL. Their **Index** operations return
the same address for reads and writes. The structured kernel evaluates that
address once per active lane.

* **OffsetDispatcher** maps lane `i` to `Offset + i * Dispatch Count`.
  **Dispatch Count** is the stride (default 1). **Element Count** limits how
  many lanes to run. The VL process skips negative offsets, nonpositive
  strides and empty ranges. It clips the lane count before the multiplication
  can overflow. The kernel still checks the mapped index against the resource.
  For a 10,000-element buffer, offset 5, stride 7 and 1,430 requested lanes
  reach 1,428 elements, from 5 through 9,994.
* **RandomDispatcher** samples with replacement. Keep **Constant Random** on
  to repeat the same addresses with unchanged settings. Turn it off to advance
  the random input on **Update**, even while the kernel stays bound. Multiple
  lanes may hit the same element. Use a unique index list if concurrent writes
  to one address would race.
* **AppendBufferDispatcher** consumes up to **Element Count** entries from
  **Input**. Each consumer takes a fresh count before dispatch. With 248
  entries and a request for 33, the next consumer sees 215. Parallel appends
  can change the order of IDs between frames. Use **IndicesDispatcher** to
  visit the same entries again without removing them.

### When the indirect count changes

For **HowTo Indirect Selection**, inspect the argument buffer connected to
the mesh. The live append count and the draw arguments have different lifetimes.

1. **AppendBuffer (FrameReset)** requests a reset before the producing stage.
   The GPU applies it when binding the writer's unordered access view. The
   old count can still be visible before that bind.
2. After the writer finishes, **UpdateCount** copies the new count into the
   indirect draw arguments for this frame, including zero for an empty selection.
3. When binding an index buffer for a reader, the structured kernel temporarily
   preserves the live counter, then restores the producer's reset setting.
   Reading IDs leaves the count intact. Consuming IDs decreases the live count.
   A previously copied draw count remains a snapshot until another copy.

## Build a native texture stage

Use **ComputeStage (Texture)** in **Fuse.Compute**. Connect the output of
**Set** or **Group (GpuVoid)** to **ShaderNode**. Connect the stage and a
**TextureResource** to **Group (ComputeStage)**. Feed that group into
**ComputeSystem** and read the result with **GetTexture** on the same
resource and attribute.

The public VL process delegates to the shared texture adapter. The C#
kernel runs the graph. The shader nodes, seed controls and order of the
stages remain editable in VL. Existing **ComputeStage** calls keep their
original behavior.

Start with *HowTo Write To Texture* for two independent resources. Compare
*HowTo Use Average* and *HowTo Use Sample* for pixel and UV coordinates.
Follow the two diffusion examples for repeated writes and the 3D grid.
*Game of Life* uses integer cells, *Reaction Diffusion* stores two channels,
and *Fake Fluid* writes two attributes in a single stage.

For *HowTo Fluid Simulation*, open **HandleBoundaries**. Its optional
**Boundary Only 2D** pin visits the perimeter once and preserves the
interior. Enable it only for a Fluid2D edge pass. Ordinary texture stages
leave it off.

## Texture formats and resolution

`TextureResource` selects the format from the field's shader type. For example,
`int`, `uint` and `float` use `R32_SInt`, `R32_UInt` and `R32_Float` respectively.
Both sides of a double-buffered field use the same format. The native kernel
checks the actual view against the shader type before dispatch.

Use **Resolution (Attribute)** when computing UVs from a texture field. The
native texture stage supplies its bound width, height and depth when compiling
the graph. A resize rebinds the stage, including cached UV expressions.
External textures and buffer attributes retain their VL resolution input.
For a resize, update the resource's **Dimension** pin and keep any explicit
grid dimensions in sync with it.

## Full texture writes

The shared `TextureKernel` can skip the copy from a double-buffered
texture into its inactive partner. With **Writes Every Texel** off, the
kernel now checks the graph at binding time. For a full grid of known
nodes it loads each local from the current texture and stores the result
after the graph. A conditional assignment may leave that local unchanged.
An early exit can skip the store, so the kernel keeps the copy in that case.

This also covers the native **Average** graphs with constant neighborhood
offsets and **Sample** graphs using the bound resource scale. The analysis
visits the loop bounds, body and assignment targets. Mutable offset arrays
or a loop body without its enclosing region keep preservation enabled.
Leave **Writes Every Texel** off to use this automatic check.

Unknown nodes, renderer hooks and unrecognized shader bodies keep the
conservative default. Enabling **Writes Every Texel** explicitly still
promises that every in-bounds thread reaches all its stores. Only make
that promise for graphs you control. Boundaries and Compute Graph regions
always retain preservation. Single-buffer neighbor reads still use a snapshot.
See the [Fluid3D measurements](FluidTransport.md#automatic-texture-preservation)
and [texture help and Fluid2D checks](TextureKernelChecks.md).

## Fluid3D

Open `Fuse.Simulation.Fluid.3D.Fluid3D` to inspect the solver. Its operator and
entity graphs stay editable. The texture stages use the private compute
adapters. Leave **Time Step** at zero for automatic timing. The optional
**Time Step** on `TemperatureFluidEntity` and `VelocitySource` accepts the same timing input.

For a jet, add `VelocitySource` under `Fuse.Simulation.Fluid.3D.Operators`.
Connect its output to an **Operator** pin on the `FluidEntity` for `Velocity (Fluid3D)`.
Supply an SDF and a world velocity (Vector3, units/s). The operator reads the
grid from the solver on each update. **Forward** on the advected entity still
scales its travel. Existing `SDFOperator (Static Value)` patches keep their units.

In [Dissolve Particles Spheres](../help/Fluid/3d/Example%20Dissolve%20Particles%20Spheres.vl)
set **Blend** to zero to isolate the two jets. Set **Use Rate** on one source
to true to compare its slower response at 8/s with the opposite jet. Restore
**Use Rate** to false and **Blend** to 0.085. With a fixed time step, connect
the same value in seconds to both sources and the solver. **Enabled** off
releases the flow. A zero velocity actively brakes it inside the mask.
See the [transport comparison](FluidTransport.md) for measurements and limits.

### Transport density and color after projection

Enable **Advect Dye After Projection** on `Fluid3D` to let `Density` and
`DYE` follow the velocity from `Project3D` in the same substep. The default
is off for existing patches. Dissolve, Glowing Fluid and Fluid Introduction
enable it. In Dissolve toggle **Dye Last** while running to compare trails.
Reset between runs for a comparison from an empty grid.

Open `Fluid3D` to follow the two outputs of `SplitFluidAdvection`. Velocity
and temperature stay in `Simulation`. The entity post stages, buoyancy and
pressure solve keep their places. `AdvectDye` follows `Project3D` inside
`FluidSubsteps`. It reuses the double buffers and adds one texture dispatch
per substep when the graph splits. Each field keeps its own Forward and
Dissipation settings.

For custom graphs, keep each passive tracer in a separate entity reading
`Velocity` and writing only `Density` or `DYE`. A mixed tracer write, a
tracer without a velocity input, a renderer dependency in the simulation
group or a missing velocity writer keeps the group together. Leave the switch
off if a pre-projection stage must read freshly advected dye.

### Preserve detail with MacCormack

On the `FluidEntity` for `Density (Fluid3D)` or `Color (Fluid3D)`, turn on
**MacCormack** to reduce smoothing. It defaults to off. Keep **Dye Last**
on in Dissolve and try disabling both **MacCormack** switches. Reset and
compare the thin edges of the two trails. Turn both switches back on to
restore the example. Velocity and temperature keep linear transport.

Open `Advect3D` to see `SampleLevel` feed `MacCormackDye` before the existing
dissipation and reset logic. This option assumes the standard Fluid3D
velocity and obstacle textures, a spatially uniform Forward and a stationary
grid. A nonzero cell offset selects linear sampling for that step. The
correction adds texture reads inside the current dispatch. It allocates no
extra volume. See [measurements and boundary handling](FluidTransport.md#bounded-maccormack-in-fluid3d).

### Trace velocity and tune swirl

On the `FluidEntity` for `Velocity (Fluid3D)`, **Midpoint Velocity** traces
half a step first, then uses the velocity there to trace the full step.
It is off by default. Dissolve enables it. It affects velocity only, so the
two MacCormack switches still control the passive tracers independently.
The midpoint method adds one velocity sample and two obstacle samples in
the current pass. A shifted grid or an invalid trace uses the original
Euler coordinates.

In Dissolve keep **Dye Last** and both **MacCormack** switches on. Set
**Vorticity Strength** to 0 and reset. Restore 0.81 and reset again to see
the additional rotation. To compare the two velocity traces, keep strength
fixed and switch **Midpoint Velocity** off and back on.

Two fixes apply to existing Fluid3D graphs as well. `Confinement3D` now
divides the curl-magnitude gradient by its length with a floor of 0.001.
Uniform rotation receives zero confinement force. Both `Confinement3D`
and `Project3D` zero velocity in the solid cell itself. Near walls or in
nearly uniform flow, results may therefore differ even with midpoint off.

### Fluid3D pressure projection

Expose **Matched Projection** on `Fluid3D` to switch the divergence and
pressure stages together. The optional pin defaults to off. Dissolve
Particles Spheres and Fluid Introduction enable it. Leave **Iteration Count**
at 10 for the first comparison. For repeatable results reset the simulation
before each run. The same pressure field is reused on a live switch.

If you assemble the stages yourself, drive **Matched Projection** on
`Divergence3D` and `Pressure3D` from the same Boolean. Keep `Project3D` after
the pressure iterations. See the [projection measurements](FluidTransport.md#matched-pressure-projection)
for the wall treatment and limits.
The [GPU timing comparison](FluidTransport.md#pressure-iteration-budget)
supports keeping ten iterations in both examples. Try six in Dissolve
when reducing pressure cost matters more than the remaining divergence.

### Transfer fluid velocity to particles

Connect the velocity texture from `GetTexture`, the solver's **Grid Space** and
`Position (Particle)` to `Fuse.Simulation.Fluid.3D.SampleFluidVelocity`.
The result is a world vector in units per second. Feed it to `ApplyVelocity`
with **Additive** off. Connect its output to **Pre Integration** on
`IntegrationStage`, select **DirectVelocity** and leave **Force** open.
Run the fluid first so each particle reads the current field. The integration
stage advances both position and age once per step.

At **Strength** 1 the particle follows the sampled vector. At 0 it stops even
when the fluid is moving. Both particle examples use 1. In Dissolve, `Limit`
caps the sampled velocity at 3.5 world units per second before `ApplyVelocity`.
`Texture3DForceField` remains available for other vector textures.

The four examples in [help/Fluid/3d](../help/Fluid/3d) use only the package
for Fuse nodes. For prototypes that imported `Fuse.Fluid3D.Native.vl` or the
compatibility version of `ComputeSystem` directly, replace those references
with the public processes. Check downstream connections that previously
received `IGraphicsRendererBase`. The experimental C# process is called `ComputeRuntime`
and is an implementation detail.

### Compatibility with earlier Gamma 8 builds

Press F1 on `ComputeSystem`, `ComputeStage` or `ComputeStage (StructuredBuffer)`
to open **Explanation What is ComputeSystem**. The running example uses
the typed buffer stage. The unconnected generic stage in the reference
section shows the interface for existing patches. F1 on `ComputeStage (Texture)`
opens **HowTo Write To Texture**. F1 on `Fluid3D` opens **Explanation Fluid
Introduction**.

Saved patches can still call `Main.Pressure3D.CheckObstacle` and
`Fuse.Simulation.Fluid.3D.Operators.FluidOperator`. Both processes are marked
obsolete. The former forwards to the solver's pressure boundary check.
The latter keeps its three-argument update delegate for state, attribute
and sampling position. For new custom operators, implement `IFluidOperator.Apply`
to receive `Grid Space` as well. The solver handles pressure boundaries
inside `Fluid3D`.

## Which examples use native stages?

The 127 help documents containing `ComputeSystem` use the public package.
76 show at least one typed stage, including the unwired map and the
introduction. The remaining 51 compose higher-level processes such as
`EmissionStage`, `IntegrationStage` and `Fluid3D`. The scheduler runs in
C# throughout. Several of these processes still build passes in VL and
use the original `ComputeStage` internally.

* [What is ComputeSystem?](../help/Introduction/Explanation%20What%20is%20ComputeSystem.vl)
  traces the working example from attributes to sprites. The other
  stage nodes illustrate different ways to connect a resource.
* [One Loop Emission](../help/Particles/Emission/Reference%20One%20Loop%20Emission.vl)
  keeps the simulation editable. Open `OneLoopEmissionIntegration` to see
  emission and integration feed one structured pass. In this example
  the local process passes **Resource** on Update. The package process
  retains its existing Create pin and stores the provider for subsequent
  updates. Its **GetComputeStage** operation returns the stage held by
  that provider.
* [Debug Buffers](../help/Particles/General/HowTo%20Debug%20Buffers.vl)
  compares particle positions with a five-record readback. The two
  inspection fields below it display the stage's error and shader source.
* [Density Follow](../help/Particles/Steering/HowTo%20Set%20Density%20Follow.vl)
  combines a texture stage in its own resource group with a particle
  simulation.

## Inspect a particle or model preview

* [Animate Pointcloud](../help/IO/PLY/HowTo%20Animate%20Pointcloud.vl)
  writes the blended position before integration. The animation flag and
  particle ID are updated afterwards. Reduce **Period** from 5 to 2 seconds
  to sweep the band across the tree faster. Restore 5.
* [Set Probes](../help/Particles/Steering/HowTo%20Set%20Probes.vl)
  multiplies acceleration by strength and frame duration. Add that change
  in velocity and the avoidance result to the current velocity before
  limiting speed. The post-integration graph updates the probe positions.
* [Wanderer Trails](../help/Particles/Steering/Example%20Wanderer%20Trails.vl)
  runs `TrailsSimulation` before `LineStripComputeRenderer`. Turn off
  **Show samples** to see the lines between consecutive followers.
  **Max Distance** skips segments longer than 0.25 world units. Increase
  it if the leader travels farther between frames. Restore 0.25 and turn
  the samples back on.
* [DrawShader](../help/Particles/Rendering/HowTo%20Render%20Particles%20With%20DrawShader.vl)
  shares 100,000 slots across six draw modes. Choose 1 for sprites or 5
  for boxes. The second switch selects the sprite image.
* [Spawn Particles](../help/IO/Alembic/Example%20Spawn%20Particles.vl)
  samples a moving mesh. Reduce **Motion threshold** from 0.04 to 0.
  Emission spreads to slower parts of the figure. Restore 0.04.
* [OctreePly BoxGrid](../help/IO/PLY/Reference%20OctreePly%20BoxGrid.vl)
  shares projection and spherical warp with the projected point renderer.
  Both culling paths use the same viewport height. Once loading finishes,
  turn **Use BoxGrid culling** off and compare the selected points with
  the projection. Turn it back on to restore the tree crown.

## Which stage should I use inside a process?

For particle attributes in one structured buffer, build the calculation
from visible nodes and pass it to **ComputeStage (StructuredBuffer)**.
Its output implements `IComputeStageProvider`. Feed it to **Group
(ComputeStage)** or call **GetComputeStage** if an operation needs the
stage itself. An existing public output inferred as the concrete VL
`ComputeStage` has a different type. Check its consumers before changing it.

`TrailsSimulation` uses one reset pass per particle buffer. Both set age
to lifetime. `VoronoiTracking` and `NetworkTrails (NeighborHood)` retain
their separate buffers for neighbor data. A structured pass reads and
updates a record in place. If a shader needs the previous values of other
records, supply a separate snapshot before dispatch.

## Regression checks

Run these commands from the repository root with Gamma 8 installed.
Set `VVVV_EXE` to the executable if using a custom installation.

```powershell
dotnet test PatchTests -c Release
dotnet test VLTests -c Release --filter "TestCategory=ComputeSystem|TestCategory=Library"
```

The second command compiles the library documents and the help patches
that reference `ComputeSystem`. It includes processes that the examples
do not instantiate. For a rendering check, open the packaged Fluid3D examples
and verify that the fields evolve and that each preview responds to reset.
In the Node Browser, check that the package exposes one default
`ComputeSystem` and one default `ComputeStage` under `Fuse.Compute`.
The private adapter folders and timing helpers should remain hidden.

### Check for repeated graph builds

Open [Network Trails](../help/Compute%20System/Neighborhood/Reference%20Network%20Trails.vl)
in its own Gamma instance. Leave **Run simulation** and **Update trails**
on. After startup, observe **Has Changed** on `ComputeSystem` and the
private bytes of the process for at least two minutes. With fixed wiring,
the edges should keep moving while **Has Changed** stays false. If it
pulses every frame, inspect the stage tickets before changing the resource
allocator. A new integration graph can cause all stages to rebuild.

In the Gamma 8 comparison with the default patch, private bytes increased
by 119 MB in 39 seconds with the cache forced. After removing that trigger
the process used 18 MB less after 119 seconds. The four structured stages
kept the same effect instances. The allocation rate reported by
`dotnet-counters` dropped from 327 to 7 MB/s. This rate includes temporary
objects. Use the trend after startup and stable stage tickets for comparison.

### Audit forced caches

Run `python "R&D/Fuse.Compute/AuditCaches.py"` from the repository root.
The CSV lists each forced region once, including local definitions. The
summary on stderr counts all library documents, including the HDE and
compatibility patches. Help patches are consumers and are outside this scan.
A literal true pad or an unwired true default forces evaluation whenever
the enclosing process runs. The script follows routing points and leaves
computed triggers, slots and event inputs unclassified.

For the Gamma 8 preview, 93 of 873 library caches still have literal triggers
(85 pads and eight defaults). Of those, 15 have incoming links outside
the top borders and two contain slot pads. Inspect those dependencies first.
For example, `March (Voxel)` reads a GPU input directly, and `Collision`
passes `This` to a local operation. Also check for side effects such as
`TextureIn (Fuse)` calling `SetValue` and mutable resource queries such as
`GetElementCount`. A stable object identity alone cannot signal these changes.

The `fuse_operations` column flags calls to operations in `Fuse.dll` within
the region. Before the fixes this found `Integrate`, `ProjectPointOnSDF`
and `March (Volume)`. It does not expand other VL processes. Follow those
calls separately if the effects or pipeline states keep changing.

| Gamma 8 help patch | .NET allocation before → after | Observation with fixed wiring |
| --- | --- | --- |
| HowTo Project Position On SDF | 41.7 → 7.5 MB/s | Runtime ticket held at 2, the structured kernel kept its effect and 42 pipeline states were observed repeatedly. |
| Example Glowing Fluid | 48.1 → 12.7 MB/s | Compute ticket 19 was stable even before the fix. Pipeline state counts previously grew from 998 to 3,666. Repeated settled samples showed 40 with both sources still moving. |
| HowTo Set Probes | 7.8 MB/s before | Runtime ticket held at 13. No change made to this process. |

These are short local comparisons of packages `1.1.0-fluid3d.38` and
`.39`, with about 30 seconds of allocation counters per run. Counts are
managed heap observations and can include objects awaiting collection.
They do not measure retained GPU memory. For volume rendering check the
render pipeline as well as compute tickets. The blue-noise texture input
now crosses the cache border so replacing it invalidates the sampled graph.

### Separating particle forces from geometry rebuilds

Compare a stable scene with an animated particle force in separate Gamma
instances. Inspect the active simulation stage as well as the renderer.
A newly allocated shader node can change a whole group's ticket even when
the geometry stage itself is stable.

| Gamma 8 patch | .NET allocation, preview .39 → .41 | Checks with fixed wiring |
| --- | --- | --- |
| Example Fuse Hero Image | 805.2 → 17.7 MB/s | Ticket 31 and 83 pipeline states persisted while the particles moved. |
| HowTo Set Probes with the test modification below | 245.9 → 7.8 MB/s | Ticket 13 and 52 pipeline states persisted while the shader time advanced. |
| HowTo Draw Static Buffers | 8.0 MB/s in .39 | 11 geometry stages, three Sprite instances and 34 pipeline states in both samples. |
| HowTo Use GeometryNodes | 7.8 MB/s in .41 | At index 2, seven geometry stages and 44 pipeline states in both samples. |

In **Hero Image**, follow the particle update to `Drag`. The mass-dependent
branch builds a shader from the product of coefficient and global delta time.
Cache this branch on the product node and **Mass Enabled**. The clock stays
upstream, and **Enabled** still selects the result downstream. The intermediate
preview .40 changed only `ApplyToForceOrVelocity` and still rebuilt this
stage. Checking only literal Force triggers would miss `Drag`.

For the **NoiseForce** check, use a temporary copy of **HowTo Set Probes**.
Add `NoiseForce` as a fifth input to the existing four-input `Group (GpuVoid)`
on **Post Integration**. Connect `Stopwatch.Time` to **Time**, disable the helper
and leave **Apply to Velocity** off. Before the fix the six inputs of
`ApplyToForceOrVelocity` stayed the same while its output changed every frame.
Its cache now observes the vector, strength, enabled flag and all three mode
switches. The outer `NoiseForce` region still evaluates. The same shader
output now survives updates of the time value.

The allocation samples cover 24–38 seconds. GPU memory retention was not
measured. The geometry and Sprite examples showed no growing
pipeline count, so their cache triggers remain in place. Before changing
them, account for the quad arrays supplied through slots, the line vertex
count and the local Sprite operations on the current instance.

### Multi-sample particle integration

Use a temporary copy of **HowTo Use Runge Kutta2 Integrator**. Leave the
region's own mode at its default and change **Integration Mode** on the
stage. Gamma 8 first calls the region directly and then calls it again
through the stage. With RK4 on the stage, the trace showed one sample
followed by four samples on each frame. A single shared force body
alternated between positions and rebuilt the Noise shader graph.

The region and the stage now use separate instances of the internal
`IntegrationPass`. Each pass resets its sample cursor before invoking the
selected integrator. It creates at most four force bodies on demand and
keeps them until disposal. Every active sample still evaluates its VL
body on each update. Stateful nodes inside the body now have independent
state per sample and pass. Put a clock or other shared state outside the
region when all samples should see the same value. The guarded mass
division caches its shader node on both inputs. Time and the force
evaluation stay outside that cache.

| Stage mode | Noise calls in the active shader | Guarded mass divisions |
| --- | ---: | ---: |
| RungeKutta2Forward | 2 | 0 |
| RungeKutta4Forward | 4 | 0 |
| RungeKutta2Accel | 2 | 2 |
| RungeKutta4Accel | 4 | 4 |
| VerletAccel, LeapFrogAccel | 2 | 2 |

The table reflects preview .46. The stage ticket settled in each mode
during the Gamma 8 switching check on .45, which predates the RK2 mass fix.

With RK4 Accel, managed allocations averaged 178.1 MB/s in preview .41
and 7.4 MB/s in .45 over 24-second samples. The active graph still had
89 nodes. To check live values, switch back to RK2 Forward and set all
three **Frequency** components from 0.69 to 0 and back. The trails
straightened and spread out again while the stage ticket stayed at 19.
These checks cover graph reuse and live input changes. They do not
measure long-term GPU memory retention or numerical integration error.

### Numerical checks for particle integration

**Compatibility change in preview .46.** The `Force` output inside
`RungeKutta2Accel` now supplies a force, as in RK4 Accel, Verlet Accel and
LeapFrog Accel. Both midpoint samples use the existing guarded mass
division. If a custom RK2 body already divides by mass, remove that
division. For a prescribed acceleration independent of mass, return
`mass * acceleration` for particles with positive mass. The two Forward
Runge-Kutta modes consume velocity fields and ignore mass.

In both acceleration Runge-Kutta graphs, keep the next position in a
local `DeclareValue` until the velocity update completes. The shader emits
the inputs to each `Set` when it first needs them. Writing the particle
position first let the final force sample read a mixture of the old
and new states.

`ParticleIntegrationTests.IntegrationNumerics` follows the VL links,
rebuilds the corresponding Fuse operators and executes their HLSL using
Direct3D 11 WARP. Each thread simulates one second. Use masses 0.5, 1, 2
and 4 at 15, 30, 60 and 120 Hz. At the three higher rates also alternate
between half and one and a half frame intervals for the six region modes
under test. With the uniform symplectic Euler control this gives 312 cases.
For .46 the same checks also ran separately on the shader bodies from
the Gamma 8 export, with a test force inlay and local particle variables.

For the spring `F = -9x`, start at `x = 1` with zero velocity. At one
second the exact position is `cos(3 / sqrt(mass))`. The table shows
absolute position errors at unit mass and uniform steps. The earlier
values use the VL links from .45. The corrected values use the .46 export.

| Mode | 15 Hz | 30 Hz | 60 Hz |
| --- | ---: | ---: | ---: |
| RK2 Accel before | 0.264 | 0.143 | 0.0745 |
| RK2 Accel corrected | 0.00558 | 0.00106 | 0.000222 |
| RK4 Accel before | 0.0497 | 0.0254 | 0.0128 |
| RK4 Accel corrected | 0.0000120 | 0.000000534 | < 0.0000001 |
| Velocity Verlet | 0.000696 | 0.000176 | 0.0000441 |
| Leapfrog | 0.000696 | 0.000176 | 0.0000441 |

The remaining components exercise constant force, a force ramp proportional
to time, and linear drag. For `F = -2v`, the current Verlet and leapfrog
implementations sample the old and half-step velocities respectively.
Their drag error decreases approximately linearly with the step size.
Use RK2 or RK4 Accel for higher accuracy with velocity-dependent forces.
The tests allow for Float32 roundoff and method-specific truncation error.
They do not cover the separate history-based `Verlet` node outside the
region, physical GPU drivers or long-term energy drift.

### Long runs and GPU cost

Use Verlet or Leapfrog for long spring motion with a fixed step when two
force evaluations fit the budget. RK4 gives much smaller phase errors in
this test. Prefer it when the timing of the motion matters. Explicit
midpoint (RK2) injects energy into the undamped oscillator. Smaller steps
reduce this effect. A one-second accuracy check can miss it.

`IntegrationLongRun` advances the same spring for 300 simulated seconds
on D3D11 WARP. With unit mass and 30 uniform steps per second, the table
reports the signed change in energy, the largest absolute deviation at
any step and the final phase error. Positive angles mean a lead.

| Region mode | Final energy change | Peak deviation | Phase error |
| --- | ---: | ---: | ---: |
| EulerAccel | +3.36% | 5.26% | +0.420 rad |
| RungeKutta2Accel | +25.23% | 25.23% | +1.496 rad |
| RungeKutta4Accel | −0.0112% | 0.0112% | −0.00065 rad |
| VerletAccel | −0.227% | 0.251% | +0.376 rad |
| LeapFrogAccel | −0.227% | 0.251% | +0.376 rad |

For unit mass, RK2 gained 2.85% at 60 Hz. Alternating half and
one-and-a-half steps at the same mean rate raised the gain to 7.47%.
At 30 Hz the uniform-step gain ranged from 1.42% at mass 4 to 146% at
mass 0.5. The relevant step size for this spring is `dt * sqrt(9 / mass)`.
For circular velocity fields the two Forward modes measure squared radius
instead of mechanical energy. The 224 scenarios cover all four masses,
all four rates and both step schedules. Tests check the predicted
amplification, including known growth. Passing does not imply stability
for arbitrary fields or step sizes.

#### Timing the integrator alone

Run the explicit hardware benchmark with
`dotnet test PatchTests -c Release --filter "Name~IntegrationGpuTimings"`.
The two sizes use 32 bytes per particle. Each measurement averages eight
dispatches after a buffer reset and one untimed step. A readback of the
first particle checks the complete batch against WARP before timing.
GPU timestamps exclude rendering, shader compilation, setup and readback.

Median microseconds per dispatch on an RTX 5090 using the Gamma 8 preview
.46 shader bodies. Each entry uses 31 interleaved measurements. The linear
field is a spring for acceleration modes and a rotation for Forward modes.
The last two columns use a synthetic field with 16 trigonometric terms.

| Mode | Linear, 1,048,576 | Linear, 4,194,304 | Trig, 1,048,576 | Trig, 4,194,304 |
| --- | ---: | ---: | ---: | ---: |
| EulerAccel | 26.29 | 173.97 | 15.68 | 174.18 |
| RungeKutta2Accel | 26.37 | 173.83 | 28.23 | 175.20 |
| RungeKutta4Accel | 26.60 | 173.87 | 54.16 | 317.27 |
| VerletAccel | 26.86 | 173.69 | 28.25 | 172.93 |
| LeapFrogAccel | 26.62 | 174.22 | 28.20 | 172.80 |
| RungeKutta2Forward | 26.27 | 173.80 | 27.88 | 173.98 |
| RungeKutta4Forward | 26.04 | 174.14 | 53.38 | 253.54 |

The linear results were close. With the larger field, four evaluations
cost about twice as much as two at the smaller particle count. Sample
count alone is a poor predictor of runtime. Other applications shared
the GPU. In the larger RK4 Accel trig case the 10th and 90th percentiles
were 212 and 463 microseconds. Recheck the actual field and buffer layout
on target hardware before choosing a performance budget.
