# Texture help and Fluid2D checks

## Preview 21

The Game of Life simulation still stores 0 and 1 in an R32_SInt texture.
The generated pixel shader originally declared a plain Texture2D, which
defaults to float4. Its read returned black despite valid compute output.
The graphics declaration now preserves the integer element type, including
signedness and vector width for the R32 formats supported by Fuse. The
generated shader for this patch declares Texture2D<int>. Floating-point
views keep the default graphics declaration.

- In *Game of Life*, check the moving disk and the white cells along its
  trail. Press Seed and check the new population. TextureGet reads the
  published cells at texel coordinates and the join supplies alpha 1.
  The small and large views share one RenderTexture.
- In *Write To Texture*, turn Run off and change Z from 0.5 to 0.2.
  Only the right image should change. Set Z back to 0.5 to reproduce
  the frozen slice, then resume. Both views use SampleLevel with the
  same UVs. Only the volume receives a third coordinate. Red represents
  positive noise and negative values appear black.

## Preview 20

All nine public patches under `help/Compute System/Texture` use the
package's **ComputeStage (Texture)**. No help file needs a development
document or a pinned preview version. The original filenames and document
IDs remain in place. The private adapter and the public wrapper share the
same shader graph and texture kernel.

Gamma 8 exported all nine applications against the local preview 20 test
package. The test harness instrumented the kernel in the exported apps.
At draws 1, 2, 20 and 170 it recorded 723 matching double-buffer replay
comparisons and 28 matching Fluid2D interior comparisons. The single-buffer
volume in *Write To Texture* produced nonempty output at each sample. These
checks cover the migrated graphs and their dispatch paths. They do not
measure visual equivalence to the legacy renderer or editor theme layout.

- *Use Average To Diffuse*, *Game of Life* and *Reaction Diffusion* each
  executed the seed on opening. The Seed bang drives **OnOpen**'s Simulate
  pin to repeat the operation. No test-only seed override was enabled.
- *Game of Life* used to truncate a random value scaled by 2.15, giving
  some cells a value of 2. The visible Step node thresholds one random
  component at 0.5. All nine integer readbacks ranged from 0 to 1.
- *Fake Fluid* resized from 512 × 512 to 317 × 193 and back. All four
  normal readbacks contained finite unit vectors. The largest absolute
  error in squared length was below 0.00000036.
- *Fluid Simulation* uses **Boundary Only 2D** only in HandleBoundaries.
  The other eight stage definitions run over their full texture.

## Preview 19

### Fake Fluid

In the original help patch, open `Liquid` and inspect `Expansion`. The
normal's Z component is now `max(height², 1e-6)`. A flat, empty cell yields
the unit normal (0, 0, 1) and zero XY displacement. The visible EPSILON
and Max nodes keep the change local to this example.

The Gamma 8 export of the original VL stage returned 262,144 finite unit
normals at each of draws 2, 20 and 170. The height field started empty
and reached the range 0 to 1 by draw 20. The native migration copy also
passed at draws 1, 2, 20 and 170, including a resize to 317 × 193 and
back to 512 × 512. The largest absolute error in squared length was
below 0.00000036. The native copy still preserves both fields because
its custom noise function is outside the inference.

### Automatic copy removal

The four native stage graphs below used the instrumented preview 19
kernel in existing Gamma 8 exports. The public Average and Sample help
patches used the VL stage path in preview 19. The table measures the native
migration copies described under preview 17. No full-write flags were
enabled for the tests.

| Graph | Copies per timed draw before → after | Median paired GPU saving across three runs | Byte matches |
| --- | ---: | ---: | ---: |
| Use Average, 64 × 64 | 2 → 0 | 0.0031–0.0032 ms | 24 |
| Use Sample, 64 × 64 | 2 → 0 | 0.0032–0.0035 ms | 24 |
| Use Average To Diffuse, 1024 × 1024, 20 iterations | 20 → 0 | 0.0787–0.0796 ms | 246 |
| Use Average To Diffuse 3D, 128³ | 2 → 0 | 1.078–1.571 ms | 24 |

Use the [paired timing procedure](#measurement-procedure) below. A disables
inference and B uses the actual kernel decision. Count double-buffer
preservation copies only. All 318 recorded replays matched. The 3D draw
took 0.034–0.036 ms with inference, including both stages. The Fluid2D
control retained all seven perimeter copies per draw, with 516 matching
full-field comparisons and 28 matching interior checks.

## Preview 18 follow-up

The shared provider now uses `TypeHelpers.GetPixelFormat` for the actual
shader node. The internal adapter inside **Resolution (Attribute)** marks
the size expression in the shader graph. During compilation, a native
texture stage substitutes its bound dimensions only for registered fields.
The binding scope restores the previous expression on exit.

Gamma 8 checks on the two migration copies below used the normal format
selector and UV graph. The test harness enabled the Game of Life seed,
changed the Fake Fluid dimension pad and recorded the generated shaders
and GPU readbacks.

- **Game of Life** allocated `R32_SInt` at 256 × 256. All ten recorded
  comparisons matched, with nonzero cell data at draw 170.
- **Fake Fluid** allocated `R32_Float` for height and `R32G32B32A32_Float`
  for the normal map. Both UV expressions and the dispatch guard changed
  from 512 × 512 to 317 × 193 and back in the same process. The height
  field ranged from 0 to 1 at each sampled size. The graph still
  normalizes zero vectors in flat areas. The local normalization control
  described below was disabled for this test.
- **Fluid2D** at 1024 × 1024 used two float channels for velocity, one
  for divergence and pressure, and four for dye. All 516 full-field
  comparisons and 28 interior checks matched.
- **Use Average To Diffuse 3D** bound a 128³ `R32_Float` texture. All eight
  comparisons matched, with nonzero samples after initialization.

## Preview 17 baseline

Tested with Gamma 8, preview `1.1.0-fluid3d.17` (`4b9c7a6e`) and an RTX 5090.
The nine originals under `help/Compute System/Texture` use the VL stage
path. Merely using the C# scheduler does not select `TextureKernel`.
The original Game of Life graph ran through the runtime without a single
native texture dispatch. The separate `help/Compute/Texture` folder has
no matching texture resource stages.

For the native checks, use disposable exports. Resolve the resource,
group and system nodes against the preview and link its private adapter
documents. The starting graphs for Fluid Simulation, Write To Texture,
Use Average, Use Sample and both diffusion examples come from
`R&D/Fuse.Compute/Textures` at `73fd7379` on `codex/fuse-visible-stages`.
Use the Native, Experimental and four Compatibility copies respectively.
Connect both groups of Write To Texture directly to the system.
For Game of Life and Reaction Diffusion, replace the original stages
with `ComputeStage (Texture)` inside their groups. In the Fake Fluid
Compatibility copy, put that stage and its texture resource inside a
group in `Liquid`. These conversions are test fixtures only.

## Fluid2D

On the 1024 × 1024 native graph the velocity and dye impulses, diffusion,
advection, divergence, pressure reset, pressure solve and divergence removal
already declare **Writes Every Texel**. Both diffusion passes and the pressure
pass run 30 iterations each. Automatic inference removes zero additional
copies. The perimeter dispatch still preserves the previous contents of
velocity, pressure and dye.

All 516 recorded full-grid comparisons matched byte for byte. All 28 recorded
boundary checks preserved every interior row excluding its two edge pixels.
The boundary check measures preservation only. It does not validate the
physical boundary condition.

A separate control forced a copy even for explicitly marked full writes.
Restoring the existing flags saved a median 0.81 ms per draw in that run
(52 of 64 pairs faster). This measures the benefit of the existing flags.
No inference change is needed for Fluid2D.

## Texture examples

The default inference kept the copies. The generated graphs include
`Semantic` for the dispatch ID. The averaging graphs also use a neighborhood
loop, array access and `ComputeTextureGet`. Use Sample includes the temporary
`ResourceScale` attribute. None of these observations justifies trusting
arbitrary loops or user code.

The following numbers measure an **experimental omission** of copies on
these specific double-buffered graphs. Preview 17 still preserves them
by default. All times are GPU milliseconds per compute draw. Each range
covers three runs. Other rows are single runs.

| Graph | Size | Median paired saving | Matching replays per run |
| --- | --- | ---: | ---: |
| Use Average | 64 × 64 | 0.0032 | 8 |
| Use Sample | 64 × 64 | 0.0032 | 8 |
| Write To Texture | 64 × 64 and 64³ | 0.0037 | 4 |
| Game of Life with integer storage | 256 × 256 | 0.0052 | 10 |
| Fake Fluid with both fixes below | 512 × 512 | 0.0101 | 8 |
| Reaction Diffusion | 1024 × 1024, 20 iterations | 0.117 | 81 |
| Use Average To Diffuse | 1024 × 1024, 20 iterations | 0.078–0.081 | 82 |
| Use Average To Diffuse 3D | 128³, one iteration | 1.585–1.743 | 8 |

Write To Texture only changes the 2D pass in this experiment. Its 3D
field is single-buffered. The snapshot stayed in place and the four
readbacks contained data. No replay was attempted on that field.

The 3D diffusion draw had median times of 1.62–1.77 ms with preservation
and 0.031–0.037 ms without. All 192 pairs favored omission. Review those
two passes first. Check every exit and assignment target before enabling
**Writes Every Texel** on a fixed graph. Keep inference conservative for
editable subpatches.

## Migration issues observed in preview 17

**Game of Life.** `ComputeTexture.TextureFormat` in the VL provider selects
a format by component count. It allocates `R32_Float` for integer
`CellData`, so the native bind rejects the resource. The isolated test
changed the scalar allocation to `R32_SInt` only for this export. The
field then evolved with both copy policies. A shared fix should resolve
the actual element type, including signedness, and preserve the native
format check. A global scalar format override would break float fields.

**Fake Fluid.** A byte match can include identical invalid floats. Both
size inputs used for UV calculation read 1 × 1 on a 512 × 512 field.
`TextureAttribute.Resolution` falls back to one outside the temporary
texture binding. Also, normalizing the zero gradient produced 786,432
non-finite components in the first normal map. The original test copy
kept an empty height field, including after injecting a nonzero rectangle.
The following isolated controls separated the problems.

| Change in the test harness | Height field | Non-finite normal components at draw 170 |
| --- | --- | ---: |
| Neither | Empty | 786,432 |
| Divide the gradient by `max(length(gradient), 1e-6)` | Empty | 0 |
| Feed both UV inputs the bound size each draw | Nonzero | 279,396 |
| Both | Nonzero, range 0 to 1 | 0 |

Preview 18 supplies the bound size for `IdToUV` and the sampling path.
Preview 19 guards the input of Normalize in the example itself.

## Measurement procedure

- Keep exports without a visible renderer running with a hidden host form.
  Enable the disabled seed passes for the first two draws in the test
  harness. Verify that the simulation develops nonzero output.
- Compare on draws 1, 2, 20 and 170. Before publishing, read the inactive
  partner, copy the active texture into it, dispatch again on the same
  inputs and compare all output bytes. Limit this to repeatable passes
  with double-buffered outputs and no renderer callbacks. For boundaries
  compare the interior with the active texture before swapping instead.
  Identical log entries in a draw are counted once.
- For timing, bracket the runtime's stage draw with D3D11 timestamps.
  Alternate A/B/B/A over draws 32 through 159, with 64 adjacent pairs.
  A restores the original preservation policy. B uses preview 17 or,
  in the separate experiment, omits the copy for eligible full-grid
  passes with the generated entry-point guard intact. Exclude readbacks
  and replay draws from this interval. Use the median of paired differences.
  These numbers include GPU waits inside the draw. They are neither raw
  copy bandwidth nor end-to-end frame times.
