# Fluid3D transport and velocity sources

Comparison of Fuse preview `6ba7c402` and Creative Computing DX12 `ce154adb9`.
The [CPU probe](../R&D/Fuse.Compute/FluidTransport.py) isolates the equations from the renderers.
Run from the repository root with Python 3 and NumPy. The optional file contains the four full scalar fields.

```sh
python "R&D/Fuse.Compute/FluidTransport.py" --save fields.npz
```

## Source to transport at the comparison revision

In [Fuse.Simulation.vl](../vl/Fuse.Simulation.vl), follow `Fluid3D` from
`ApplyOperators` through `Simulation`, post stages, vorticity, confinement,
divergence, pressure and projection. The standard fluid entities advect velocity,
density and color in the simulation stage **before** projection.
In Creative Computing, see `packages/CreativeComputing.Fluids/Smoke/`.
`AdvanceSmokeGrid.StandardPasses` runs diffusion, velocity transport, pressure
with projection, then dye transport. The last step therefore sees projected
velocity. Reordering the stages would change the result independently of interpolation.

| Step | Fuse preview | Creative Computing standard smoke |
| --- | --- | --- |
| Velocity storage | Cell-centered XYZ of a vector texture | Normal components on staggered grid faces |
| Velocity source | `SDFOperator (Static Value)` → `FalloffSDF` → `ComposeFluidValue` → `Compositor` | `InjectSmokeGrid.cs` and `SmokeSourceHlsl.cs` evaluate a world velocity at each face and project onto its axis |
| Source target | The animated VL graph supplies the vector. Both sphere examples also apply a separate additive noise operator. | Source Velocity or a wired Velocity Field, plus Stir and optional Follow Motion |
| Tracing | `FluidEntity (Spectral)` → `Advect3D` takes one Euler backtrace in cell indices and samples linearly at cell centers | `SmokeTransport.cs` traces through a midpoint in world space. Standard velocity uses semi-Lagrangian transport. |
| Dye | Separate color and density fields with independent Forward and Dissipation | Density-weighted dye. `AdvanceSmokeGrid.cs` selects bounded MacCormack for dye. Standalone `AdvectSmokeGrid` defaults to semi-Lagrangian. |
| Boundaries | Index clamp, optional grid offset and per-cell reset | Optional obstacle trace, domain boundary rules and validity checks for correction |

### How much speed reaches the fluid?

Let `w` be the final mask weight at one sample and `dt` the simulation interval in seconds.
The unconnected Blend Mode pins here select Normal, whose [VL implementation](../vl/Fuse.Core.vl)
interpolates from background to foreground. The separate Add operator is excluded from this test.

- Fuse Normal uses `v' = lerp(v, target, w)` on each simulation step.
- CC uses `v' = lerp(v, target, 1 - exp(-w * max(rate, 0) * dt))`. The default rate is 8/s.
- Follow Motion estimates motion across mask edges from the previous mask. It adds a pass and history when enabled. A flat mask interior supplies no motion estimate. The orbit and jet direction are independent controls in Fuse.

One point starts at rest with a constant unit target and no transport, damping or pressure.

| Exposure | Fuse 30 steps/s | Fuse 60 | Fuse 120 | CC 8/s at all three rates |
| --- | ---: | ---: | ---: | ---: |
| Full weight for 0.1 s | 100% | 100% | 100% | 55.1% |
| Weight 0.1 for 0.5 s | 79.4% | 95.8% | 99.8% | 33.0% |

These are solver rates. `Time Step = 0` already accumulates time for 60 steps/s
in `FluidSubsteps`, capped at four steps per rendered frame. In this mode a full
weight sample reaches 100% in the first step in Fuse and 12.5% in CC. Replacing
Normal with 8/s would weaken a brief jet. A zero target brakes the flow. A zero
mask releases it.

### Why the same input looks different across grids

`ResolveFluidTimeStep` multiplies seconds by six. For a stationary grid the
standard backtrace in cells is `index - velocity * 6 * dt * Forward`.
With axis-aligned cells of width `h`, the target speed before Forward is
`6 * h * abs(velocity)` world units/s. The same 10.33 input means 5.81 at
128 cells across 12 units and 2.91 at 256. For a world-space source, map its
vector through the inverse linear cell basis including any reflected axes,
then divide by six. Exclude translation. Keep per-entity Forward separate.

For zero dissipation target, Fuse multiplies the sampled value by
`1 - Dissipation * Forward * 6 * dt`. CC velocity damping uses
`exp(-max(Damping, 0) * dt)`. The numerical parameter values cannot be copied directly.

The table models 30 steps after release at 60 steps/s with uniform decaying velocity.
The density marker starts at target speed times Density Forward (0.9). Its travel
is the sum of those step lengths along the initial direction. There is no new
injection, noise, interpolation loss, confinement, projection or coupling to particles.

| Configuration | X cells | Speed input magnitude | Velocity Forward | Dissipation V / density / color | Velocity left | Density left | Color left | Travel in world units |
| --- | ---: | ---: | ---: | --- | ---: | ---: | ---: | ---: |
| Dissolve preview, inward | 128 | 10.33 | 1 | .25 / .44 / .46 | 46.8% | 29.8% | 24.4% | 1.86 |
| Glowing baseline, tangent | 256 | 10.33 | .97 | .99 / .93 / .9404 | 4.8% | 7.3% | 5.2% | 0.43 |
| Glowing local trial, inward | 256 | 14.5 | .97 | .14 / .16 / .16 | 66.4% | 64.7% | 61.6% | 1.52 |

The trial is a separate parameter set outside the shipped help files. The baseline
Glowing source has radius 0.49. The predicted travel over half a second is smaller
than that radius. This is a plausible contributor to short trails even with a working jet.

### How much structure survives transport?

Rotate two smooth spots through one turn. The exact final field equals the initial field.
The velocity is fixed and linear. A Z-invariant scalar reduces trilinear interpolation
to bilinear interpolation. This isolates a single component without the full MAC
storage, hardware precision, wall handling or the multi-channel dye acceptance test.
There is no physical decay. All methods use the same field and step count.

| 96 × 96, 180 steps | Peak retained | Relative L2 error | Final sum / initial sum |
| --- | ---: | ---: | ---: |
| Euler + linear | 25.6% | 69.0% | 80.3% |
| Midpoint + linear | 27.9% | 65.2% | 100.0% |
| Midpoint + bounded MacCormack | 68.0% | 42.6% | 106.3% |

The correction keeps more contrast at 64 and 128 cells too. At 64 cells the
sum rises by 13.5%. A bounded correction does not guarantee conservation.
Doubling the steps at 96 cells reduces the Euler peak to 19.0% through repeated
interpolation. More substeps alone do not solve the loss of detail.

## Original experiment plan for Gamma 8

1. Keep the existing default and pins. In a visible VL subpatch, separate world
   target velocity, mask and optional rate. Feed the rate unscaled seconds. Compare
   128 and 256 cells at matched world speed, identical source path and damping.
   Read back velocity at the source, velocity after projection and density outside
   the source orbit. Disable the additive noise for the first comparison.
2. With the source fixed, compare dye transport before and after projection first.
   Then compare Euler, midpoint and bounded MacCormack with **the same** frozen velocity.
   Preserve the old dye while writing an undamped forward field. Reverse sample that
   field and try `forward + 0.5 * (old - reverse)`. As in `SmokeMacCormack.cs`, fall
   back to forward for invalid traces or non-finite/out-of-range candidates against
   the original eight donors. Use a joint decision for coupled channels, account for
   obstacles, and apply decay once. Track dye sum as well as sharpness.
3. Measure GPU time and memory before enabling another pass by default. A separate
   full-resolution forward copy of R32 density plus RGBA32F color at 256 × 256 × 128
   costs 160 MiB before any reuse. Keep velocity transport unchanged for this trial.

These results describe CPU reference calculations. They do not measure GPU cost or establish
how much of a particular rendered image is due to the pressure solve, particles or shading.

## VelocitySource GPU check

The subsequent preview implements the first source change in Dissolve. Its two
jets now use a signed speed of −5.810625 world units/s. The equivalent old
128-cell input was −10.33. The VL operator uses the grid passed to Apply,
samples the supplied SDF and feeds ComposeFluidValue. VelocitySourceInputs
converts the vector, accounts for Flip Y and computes the optional per-sample
rate weight. It adds no texture or dispatch. A moving SDF still needs an
explicit velocity target. There is no motion inference or mask history.

In a Gamma 8 export, read back Velocity and Density after the solver at a
fixed 60 Hz clock with automatic substeps. Keep the example's additive noise
at 0.085. Average XYZ within 0.24 world units of the first moving source,
convert to world units/s and project onto its inward direction. The last
column sums density at XY radius below 1.96 (orbit 2.45 minus radius 0.49)
as a fraction of all density. It includes both sources.

| Grid and response | Inward speed at step 3 | Inward speed at step 30 | Inner density share at step 30 |
| --- | ---: | ---: | ---: |
| 128 × 128 × 64, direct | 4.91 | 5.19 | 54.9% |
| 256 × 256 × 128, direct | 5.54 | 5.15 | 63.7% |
| 128 × 128 × 64, rate 8/s | 1.14 | 2.36 | 24.1% |

This checks the two jet targets and the resulting field. Changing the grid
still changes the pressure solve, interpolation and density distribution.

## Fluid velocity at a particle

`SampleFluidVelocity` uses `SampleTexture3DBox` at the world position, then
transforms XYZ as a direction with normalization disabled. For Stride row
vectors the basis is `Scale(6 / Nx, ±6 / Ny, 6 / Nz) * GridTransform` with
translation removed. The sign is negative for Flip Y. This reverses the
conversion in `VelocitySource`. The basis is a uniform, so this needs no
additional volume texture or dispatch. The raw texture and the generic
`Texture3DForceField` keep their existing conventions.

In the two help patches, `ApplyVelocity` replaces velocity at Strength 1.
The old multipliers (0.56 for Dissolve and 0.24 for Using Fluid3D with
Particles) were close to the world conversion factors at their default grids
(0.5625 and 0.234375). The new defaults deliberately follow the sampled
velocity exactly. Strength is now a dimensionless multiplier. The second
example still generates its source field with its existing SDF operator.

### Gamma 8 GPU check, preview 1.1.0-fluid3d.10

Read the structured particle buffer at steps 29 and 30 and the final velocity
texture at step 30 in a 60 Hz export. Compare only particles active at both
steps with increasing age. Sample the texture independently with trilinear
interpolation at the step 29 positions, using cell centers and a zero border.
Convert those samples to world vectors and compare against step 30 particle
velocities. Relative L2 error is computed across all selected XYZ components.

| Patch | Grid | Particles checked | Median speed (units/s) | Relative L2 error |
| --- | --- | ---: | ---: | ---: |
| Dissolve | 128 × 128 × 64 | 280,058 | 2.571 | 0.055% |
| Dissolve | 256 × 256 × 128 | 279,640 | 2.660 | 0.026% |
| Using Fluid3D with Particles | 128 × 128 × 128 | 400,001 | 0.079 | 0.092% |

Across these runs the maximum deviation of the displacement from
`velocity / 60` was below 0.0000002 world units. In a separate Dissolve
control at Strength 0, all 280,121 selected particles had zero displacement
and velocity while the fluid texture still contained motion. The medians
describe different samples of a simulated flow. The transfer check uses each
run's own texture, so it remains independent of differences in the solver
and emission between resolutions.

## Dye after pressure projection, preview 1.1.0-fluid3d.11

Run Dissolve twice from reset in Gamma 8 at 128 × 128 × 64 with a fixed
60 Hz clock, changing only **Dye Last**. Read back the solver textures at
steps 29, 30 and 90. The two velocity textures match exactly at steps 30
and 90. Both runs use the same Euler backtrace and linear sampler.

| Quantity at step 90 | Before projection | After projection |
| --- | ---: | ---: |
| Density sum | 8107.92 | 8553.01 |
| Sum of DYE RGB | 6210.12 | 6572.63 |
| Cells with density above 0.1 | 14,842 | 15,493 |
| Density share at XY radius below 1.96 | 64.79% | 63.96% |

To check which velocity drives the tracers, independently predict step 30
from the step 29 textures and the **projected** velocity at step 30. Sample
trilinearly at `cell - Forward * velocity.xyz`, then multiply by
`1 - Forward * Dissipation`. Use (0.09, 0.44) for density and (0.10, 0.46)
for RGB. Compare the same 6,620 interior cells in both runs, with XY radius
below 1.62 and density above 0.0001 in both step 30 textures. This excludes
the moving sources. Divide the L2 norm of the residual by the L2 norm of
the measured values.

| Relative residual | Before projection | After projection |
| --- | ---: | ---: |
| Density | 0.569% | 0.053% |
| DYE RGB | 0.619% | 0.054% |

The late stage follows the projected field more closely. The higher sums
alone establish neither conservation nor stronger inward flow. This test
does not measure GPU time or compare interpolation schemes.

Switching on after step 30 retained the accumulated trails. The count of
nonzero density cells went from 141,332 to 148,318 and then 155,014.
Glowing Fluid, Fluid Introduction and the velocity-only Using Fluid3D with
Particles also ran through step 30 with finite sampled solver fields.

## Bounded MacCormack in Fluid3D

Preview `1.1.0-fluid3d.13` adds an opt-in **MacCormack** input to
`FluidEntity`. Dissolve enables it independently on Density and DYE. Both
use projected velocity with **Dye Last** on. Leave it on to isolate the
interpolation change. The two switches do not alter the pressure solve.

In [Advect3D](../vl/Fuse.Simulation.vl), the ordinary linear sample is the
undamped forward estimate. For a cell x, trace to x + dt v(x) and use
trilinear weights there. At each of the eight surrounding cells q, sample
the original tracer at q − dt v(q). Their weighted sum estimates the reverse
transport. This reconstructs the provisional field locally in one dispatch.
The [shader](../src/Fuse.Compute/MacCormackDye.cs) needs more texture reads
but no separate forward volume. Each entity supplies its own uniform time
scale dt. The two traces use Euler integration.

Add half the original minus reverse difference to the forward estimate.
Accept the result only when all components are finite and within the
componentwise range of the eight original donors at x − dt v(x). RGBA
shares one decision. Density is independent. Use the original linear sample
for rejected corrections, shifted grids, incomplete interpolation neighborhoods
or blocked samples. The obstacle checks cover the sampled footprints. They
do not trace the entire segment through thin obstacles. Apply dissipation
and reset once, downstream of the correction.

### Gamma 8 comparison

Start Dissolve from reset at 128 × 128 × 64 with a fixed 60 Hz clock.
Compare both switches off with both on, leaving all other defaults unchanged.
Read back the final texture of each field after step 90. For the edge metric,
divide the L2 norm of all one-cell differences along X, Y and Z by the L2
norm of the field. Omit alpha for RGB. A higher ratio indicates more local
contrast and can also reflect noise.

| Field | Linear edge metric | MacCormack edge metric | Linear sum | MacCormack sum |
| --- | ---: | ---: | ---: | ---: |
| Density | 0.4532 | 0.5366 | 8553.01 | 8839.16 |
| RGB | 0.4604 | 0.5427 | 6572.63 | 6814.97 |

Velocity was bit-identical at steps 29, 30 and 90. With both switches off,
Density and DYE also matched preview 11 exactly at those steps. Switching
on after step 30 preserved the accumulated trails. These measurements do
not establish conservation or GPU execution time.

Independently reconstruct step 30 with float32 trilinear interpolation
from step 29 and the projected velocity at step 30, using the same Forward
and Dissipation values as above. In the corrected run, 5,506 cells with
density above 0.0001 and XY radius below 1.62 were outside the sources.
After undoing dissipation, relative L2 residuals were 0.047% for density
and 0.050% for RGBA. No component exceeded the donor range by more than
0.00002. [DyeCorrectionTests](../PatchTests/DyeCorrectionTests.cs) also
exercise a half-cell shift, an obstacle, a plateau in a single color channel
and a nonzero grid offset using D3D11 WARP.

For an obstacle check, force MacCormack on in a test export of Fluid
Introduction at 128³. At step 30 all 198,146 obstacle cells had zero density
and zero RGBA. The number of nonzero density cells grew from 36,962 at
step 3 to 172,360 at step 30. Check the texture readback as well as export
success. Stride compiles the compute shader at runtime. Keep texture loads
in typed local variables to avoid ambiguous vector arithmetic in SDSL.

## Velocity advection and vorticity confinement

Preview `1.1.0-fluid3d.15` adds **Midpoint Velocity** to `FluidEntity`.
It defaults to false. The velocity entity in Dissolve enables it.
[MidpointVelocity](../src/Fuse.Compute/MidpointVelocity.cs) only replaces
the standard linear sample of the Velocity texture. Both reads use the same
pre-advection field. In cell coordinates with step h, compute
`m = x - 0.5 h v(x)` and sample at `x - h v(m)`. Shifted grids, invalid
locations and blocked midpoint or departure footprints keep the original
Euler coordinates. The two footprint tests cannot detect every crossing
of a thin wall. The normal dissipation and reset still follow the sample.

In [Confinement3D](../vl/Fuse.Simulation.vl), let g be the centered gradient
of the magnitude of curl and let w be curl. The impulse is now
`strength * solverStep * cross(g / max(length(g), 0.001), w)`.
Previously each component of g received 0.001 before normalization. That
added a diagonal force direction even when curl magnitude was constant.
The floor now only affects the denominator. The stencil still operates
in grid cells. Unlike the Creative Computing solver it assumes equal cell
spacing and does not impose an acceleration cap.

Both Confinement3D and Project3D run the existing `CheckObstacle` on the
center before writing velocity. Checking just the neighbors can leave
velocity inside a solid. In an instrumented Fluid Introduction export
with midpoint on, all 198,146 solid cells held zero velocity and density at
step 30. The same test before the center check had 95,018 nonzero velocity
components in those cells. The exported example keeps midpoint off by default.

### Gamma 8 velocity comparison

Run Dissolve from reset at 128 × 128 × 64 with a fixed 60 Hz clock, the
default 0.085 noise blend, projected dye and both MacCormack switches on.
After 360 steps, measure the velocity texture **after projection**. For
rotation and residual divergence compute centered differences anew from
that texture. The stored Vorticity and Divergence textures are intermediate
results from earlier stages. Use an XY cylinder of radius 1.96 centered
on the grid and the middle 60 depth slices. Report root mean square values.
Multiply stored speed by 0.5625 for world units/s and the cell derivatives
by 6 for inverse seconds on this grid.

| Velocity trace | Strength | Speed (units/s) | Curl magnitude (1/s) | Residual divergence (1/s) |
| --- | ---: | ---: | ---: | ---: |
| Euler | 0.81 | 1.117 | 6.607 | 0.526 |
| Midpoint | 0 | 1.014 | 4.489 | 0.093 |
| Midpoint | 0.81 | 1.135 | 6.633 | 0.518 |
| Midpoint | 1.35 | 1.210 | 8.210 | 0.972 |

Confinement accounts for most of the rotation change. The stronger setting
also increases the residual divergence considerably. Dissolve keeps 0.81.
The comparison does not establish a general optimum or a frame-time budget.

As a transport check, disable additive noise and use the velocity readback
at step 29 to predict the step 30 curl before confinement. Trace with
h = 0.1, multiply by 0.975 for velocity dissipation and difference the
result. On 28,496 cells at XY radius below 1.24 in the middle 52 slices,
the midpoint prediction had a 0.232% relative L2 residual against the
midpoint run, compared with 0.906% for Euler. In the Euler run the
residuals were 0.924% and 0.230% respectively. This verifies which trace
the shader used. It is not a measurement of absolute fluid accuracy.

## Matched pressure projection

Preview `1.1.0-fluid3d.16` keeps the existing centered gradient in
`Project3D`. The centered divergence samples velocity one cell to each
side. The gradient at those samples uses pressure two cells apart.
The original six immediate pressure neighbors therefore solve a different
equation. **Matched Projection** uses the composed operator on the same
grid, in the existing passes and textures.

For each signed axis direction e from a fluid cell i, include a link only
when both i + e and i + 2e are in the fluid. This matches the wall-normal
component mask in `Project3D` for closed grids. The intermediate test stops
the pressure stencil crossing a one-cell wall. Accumulate half the signed
velocity component at i + e into the divergence d. With n valid links, use

```text
candidate = (sum of pressure at i + 2e over valid links − 4d) / n
next      = 0.2 × current + 0.8 × candidate
```

Each centered difference contributes a factor of one half. Damping reduces
oscillations between iterations. Solids and cells without links write zero.
On a moving grid only the previous pressure reads follow the existing
first-iteration offset. The mask and d refer to the current grid. Reset
still takes precedence over either pressure calculation.

This assumes equal cell spacing and a closed outer wall. Two-cell links
split the pressure grid into independent parity classes. Compare gradients
and projected velocity, since pressure offsets between classes are arbitrary.
The additional mask reads may affect frame time. Timing and open boundaries
remain unverified.

### Gamma 8 projection comparison

Repeat the velocity comparison above with midpoint tracing and ten pressure
iterations per step. Compute residual divergence from the projected velocity
readback after 360 steps. The cylinder, units and sources are unchanged.

| Strength | Projection | Speed (units/s) | Curl magnitude (1/s) | Residual divergence (1/s) |
| ---: | --- | ---: | ---: | ---: |
| 0.81 | Original | 1.135 | 6.633 | 0.5181 |
| 0.81 | Matched | 1.134 | 6.718 | 0.0136 |
| 1.35 | Original | 1.210 | 8.210 | 0.9724 |
| 1.35 | Matched | 1.204 | 8.339 | 0.0162 |

Across all interior cells at strength 0.81 the residual also falls from
0.5721 to 0.0131 per second. With the switch off, the step 90 velocity
texture matches preview 15 bit for bit. A separate run toggled the switch
on after step 30 and off after step 90 without resetting the fields. At
step 90 the cylinder residual was 0.0115 per second. The readbacks through
step 180 stayed finite.

In Fluid Introduction at 128³ with its default velocity trace and ten
iterations, the RMS residual at step 30 fell by 86.3% over the fluid cells
and by 90.2% over the 109,526 fluid cells directly next to a solid.
All 198,146 solid cells held zero velocity and zero density in both runs.

## Pressure iteration budget

Keep **Iteration Count** at 10 for these two examples with **Matched Projection**
on. Six is an option for Dissolve when the pressure stage has a tight budget.
The pressure pass gets cheaper, but timing the complete fluid step does not
show a reliable improvement for Dissolve at six. In Fluid Introduction the
residual at six is more sensitive to the observation time.

### Measurement

* Run the Gamma 8 exports of preview 16 at a fixed 60 Hz simulation clock.
  Keep the original inputs, including strength 0.81 in Dissolve. Restart each
  example for every fixed count and the original ten-iteration solver.
  Read back the velocity after projection at steps 90 and 360. Check finite
  fields and zero density and velocity in solids.
* Compute RMS divergence from centered half differences in **stored grid
  units**. Multiply the Dissolve numbers by six to compare with the inverse
  seconds above. Use the same central cylinder for Dissolve and all fluid
  cells for Introduction. Wall samples use fluid cells sharing a face with
  a solid. The last column is the largest residual as a percentage of the
  original solver at the same time and location, across both snapshots,
  the main region, all fluid cells and the wall samples.
* For timing, use D3D11 timestamp queries on the immediate context of the
  RTX 5090. Mark the start of the first texture kernel and the end of each
  stage, including all iterations before the pressure end marker. Check the
  disjoint flag and timestamp frequency per frame. Collect queries twelve
  frames later. Each of 128 blocks in frames 121–1144 contains one of each
  count in rotating order. Verify the actual count at dispatch. No volume
  readbacks occur in this interval. Measure field quality separately since
  changing iterations every step affects the simulation history.
* Times are medians. Projection includes divergence, pressure and velocity
  correction. Fluid covers all texture stages including buoyancy when
  present. It excludes particle simulation, presentation and rendering.
  The variation of other stages can exceed the pressure savings. These
  numbers are specific to this workload and device.

### Dissolve Particles Spheres, 128 × 128 × 64

| Iterations | Pressure µs | Projection µs | Fluid ms | RMS 1.5 s | RMS 6 s | Wall RMS 6 s | Worst vs original |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 2 | 20.1 | 44.0 | 1.640 | 0.01385 | 0.01540 | 0.00287 | 19.67% |
| 4 | 39.6 | 63.5 | 1.599 | 0.00595 | 0.00668 | 0.00220 | 8.15% |
| 5 | 49.2 | 73.2 | 1.633 | 0.00452 | 0.00518 | 0.00133 | 6.00% |
| 6 | 58.9 | 82.3 | 1.686 | 0.00358 | 0.00416 | 0.00082 | 4.82% |
| 8 | 77.8 | 101.3 | 1.748 | 0.00244 | 0.00300 | 0.00049 | 3.48% |
| 10 | 95.7 | 119.4 | 1.635 | 0.00178 | 0.00226 | 0.00036 | 2.62% |
| 12 | 113.8 | 137.4 | 1.763 | 0.00139 | 0.00180 | 0.00027 | 2.08% |
| 16 | 149.2 | 172.6 | 1.790 | 0.00100 | 0.00125 | 0.00018 | 1.44% |

### Fluid Introduction, 128 × 128 × 128

| Iterations | Pressure µs | Projection µs | Fluid ms | RMS 1.5 s | RMS 6 s | Wall RMS 6 s | Worst vs original |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 2 | 33.7 | 79.0 | 1.507 | 0.01150 | 0.01330 | 0.01458 | 17.56% |
| 4 | 63.4 | 108.6 | 1.523 | 0.00609 | 0.00804 | 0.00877 | 9.70% |
| 5 | 77.6 | 123.2 | 1.536 | 0.00633 | 0.00584 | 0.00549 | 9.67% |
| 6 | 92.1 | 136.9 | 1.637 | 0.00572 | 0.00485 | 0.00453 | 8.74% |
| 8 | 121.6 | 166.8 | 1.650 | 0.00344 | 0.00416 | 0.00400 | 5.26% |
| 10 | 147.7 | 193.5 | 1.674 | 0.00270 | 0.00328 | 0.00290 | 4.13% |
| 12 | 178.3 | 223.8 | 1.639 | 0.00237 | 0.00248 | 0.00237 | 3.62% |
| 16 | 235.2 | 279.1 | 1.715 | 0.00173 | 0.00193 | 0.00184 | 2.65% |

### Choosing the count

At six iterations the median paired change in the **whole fluid step**
relative to ten was +15 µs for Dissolve and −55 µs for Introduction.
The respective 95% bootstrap intervals were −73 to +85 µs and −71 to
−22 µs. Take the median of within-block differences, then resample the
128 blocks with replacement 2,000 times. These intervals describe variation
within one run. Other GPU workloads and clock changes can move them.

For this comparison we targeted at least a 95% reduction in RMS
divergence against the original solver at both observation times and in
all measured regions. This is a working target for these examples. The
lowest tested counts meeting it in these runs were six in Dissolve and
nine in Introduction. Introduction used independent Wanderer paths for
the pressure runs. The difference between eight and nine is too small
to infer a threshold without replaying identical source positions.
A separate fixed-count check in Introduction gave worst ratios of 6.41%
at seven and 3.95% at nine. Neither was part of the interleaved timing
run. At nine the wall residual after six seconds was 0.00327 compared
with 0.00290 at ten. Two snapshots cannot guarantee the same ordering
at other times or on other grids.

The original stage timings of 1.120 ms and 0.685 ms for `ApplyOperators`
include resource preparation and waits. See the separate measurements below.

## ApplyOperators GPU profile

The timing previously attributed to `ApplyOperators` includes the work
before the dispatch. In the two preview 16 examples, the largest change
comes from avoiding unnecessary preservation of double-buffered textures
across the operator and transport stages. Keep the general preservation
default for custom graphs.

### Inside the stage

The operator shader reads the current fields and writes their partners.
With **Writes Every Texel** off, `TextureFields.Prepare` also copies the
current textures into those partners ahead of the shader. This preserves
untouched cells for partial writes. The inspected operator shaders store
every field for every in-bounds cell.

| Example | Stage µs | Preparation µs | Shader dispatch µs | Dispatch without prior copies µs |
| --- | ---: | ---: | ---: | ---: |
| Dissolve | 989.7 | 963.9 | 22.8 | 33.1 |
| Introduction | 652.4 | 549.0 | 100.2 | 101.3 |

These are separate medians from an instrumented Gamma 8 run on an RTX
5090. Timestamp boundaries surround resource preparation, effect setup
and the actual dispatch. GPU timestamps include idle time and dependencies.
Skipping preservation on just this stage moved the next stage's median
preparation from 48 to 941 µs in Dissolve and from 524 to 1,107 µs in
Introduction. With both early copies removed the pressure interval grew.
A local reduction therefore overstates the saving for the full step.

### Shader variants

Replay the generated operator HLSL using the same inputs, constant buffers,
thread groups and output textures. Retain the final stores even when
removing operators. Rotate the first variant each frame and advance by
five modulo twelve. Restore and dispatch the original shader before
publishing the textures. The numbers are medians over frames 110–337 in
microseconds per dispatch. Repeated dispatches can benefit from warm caches.

| Variant | Dissolve | Introduction |
| --- | ---: | ---: |
| Read and write unchanged fields | 14.69 | 97.74 |
| Scalar and color sources only | 14.82 | 98.67 |
| Velocity sources only | 14.98 | 99.52 |
| All sources except noise | 14.91 | 97.18 |
| Noise only | 22.58 | 101.17 |
| Complete shader recompiled | 23.07 | 100.80 |
| Complete with shared SDF evaluations | 22.67 | 100.19 |
| Original Gamma 8 shader | 22.91 | 101.17 |

Dissolve combines two `VelocitySource` nodes with 3D vector noise. Removing
noise saves about 8 µs in this test. Introduction includes temperature, a
velocity SDF operator and 4D noise. Its read/write baseline alone costs
almost as much as the complete shader. Explicit mask reuse leaves the
compiled instruction slot counts unchanged at 413 and 741. The particle
emission stage is outside this dispatch.

### Whole fluid step

Repeat with timestamps only at the start and end of the texture stages.
Use ten pressure iterations and the existing 128 × 128 × 64 and 128³
grids. Cycle settings 0,1,3,2,2,3,1,0,1,2,0,3,3,0,2,1. Each four-frame
block contains each setting once. Use frames 112–543, 108 blocks, with
no readback in the measured interval. The table shows median times in
milliseconds and the median within-block change from the original in
microseconds. It excludes drawing and particle stages.

| Copies omitted in test | Dissolve ms | Change µs | Introduction ms | Change µs |
| --- | ---: | ---: | ---: | ---: |
| None | 1.846 | 0 | 1.510 | 0 |
| ApplyOperators | 1.701 | −184 | 1.430 | −135 |
| Also early advection | 1.462 | −371 | 1.024 | −540 |
| Also late dye advection | 1.270 | −525 | 0.782 | −787 |

For all three stages the 95% block bootstrap intervals for the savings
were 461–599 and 747–835 µs respectively (2,000 resamples). The CPU time
to submit the texture stages changed from 162 to 158 µs and 196 to 190 µs.
In the more heavily instrumented run, omitting only the first copy had
no clear whole-step benefit. The combined saving held in both runs.
These measurements describe this machine and workload.

### Correctness and scope

Compare with preservation enabled after 90 and 360 steps. In Dissolve the
velocity and density readbacks matched bit for bit. In Introduction record
the Wanderer position once and replay it, driving the noise time from the
step index at 60 Hz. Velocity, density, color and temperature matched bit
for bit. Introduction used separate operator-only and three-stage runs.
Dissolve alternated the operator-only switch in pairs of frames and had a
separate three-stage run. These checks only cover the sampled frames.

The benchmark overrides preservation only in isolated exports. A production
change should require guaranteed full writes for every affected field,
including user operators, conditional branches and reset paths. Preserve
single-buffer snapshots for neighbor reads. The existing per-stage
**Writes Every Texel** contract is the starting point for that work.

## Automatic texture preservation

Preview `1.1.0-fluid3d.17` makes this decision in the common texture
kernel. The three stages above qualified in both examples with their
existing pins. The analysis uses the actual node types and assignment
targets, independently of stage names. It checks the generated entry
point once at binding as an additional veto. Rebinding reevaluates that
check before preparing the new textures.

### Gamma 8 comparison

Use the same RTX 5090, grids and ten pressure iterations as above. In
the measurement build alternate the previous preservation rule and the
automatic decision in order A B B A B A A B. Place just two GPU timestamps
around all fluid texture stages. Use steps 112–335, giving 112 adjacent
pairs. No field readbacks occur in this interval.

| Example | Previous median ms | Automatic median ms | Paired saving ms | 95% bootstrap interval ms |
| --- | ---: | ---: | ---: | ---: |
| Dissolve | 2.063 | 1.606 | 0.370 | 0.207–0.536 |
| Introduction | 1.699 | 0.943 | 0.797 | 0.662–0.898 |

Savings are the median of within-pair differences. Resample those pairs
with replacement 2,000 times for the interval. These are GPU timings for
the fluid step only. They vary with system load.

### Output checks

Independent runs of Introduction can diverge by step 360 even with the
previous kernel and the same recorded Wanderer path. To isolate the copy
decision, draw each qualifying stage twice before publishing or swapping
its output. First draw without preservation. Read the inactive partner,
then copy the current field to that same partner, repeat the draw with
unchanged inputs and compare all bytes. Use this check only on these
side-effect-free double-buffered stages.

At steps 90 and 360 all 28 comparisons matched. Dissolve writes three
operator fields, one early advection field and two late fields.
Introduction writes four, two and two respectively. This checks local
equivalence at those steps. It does not establish deterministic replay
of the entire simulation. The measurement and duplicate draws are absent
from the package.
