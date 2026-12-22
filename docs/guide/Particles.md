# Emit, integrate and draw particles

[Guide](../README.md) · [Node examples](../nodes/Particles.md) · [All tasks](../HelpPath.md)

**Open in gamma 8** — F1 → Learn → `ParticleSystem` → [HowTo Use ParticleSystem](../../help/Introduction/HowTo%20Use%20ParticleSystem.vl).

Click inside the scene to create a burst. To understand why a particle moves, changes size and finally disappears, trace one record through the stages that share its buffer.

## Follow the graph

| When | Where | What happens |
| --- | --- | --- |
| At birth | `SetCommonAttributes.Output` → `AmountEmitter.On Emit` | Initialize position, velocity, color, size and lifetime. The CPU mouse controls determine where the burst starts. |
| During the update | `EmissionStage` followed by `IntegrationStage` inside `Group (ComputeStage)` | New records enter the simulation. The force graph feeds `IntegrationStage.Force`. |
| After integration | `Group (GpuVoid)` → `IntegrationStage.Post Integration` | A `Set` operation updates the size attribute used for drawing. |
| When drawing | `Position (Particle)` and `Size (Particle)` → `SphereImposter (MaterialExtension)` | The renderer places each sphere. `IsAlive.Not` feeds `Skip` to hide inactive records. |

The grouped stages use a `StructuredBufferResource`. A particle's live state and its visibility are separate things. Check both if the buffer contains positions but the scene looks empty.

## Try one change

Click once with **Lifetime** at `4` seconds. Change it to `1` on `SetCommonAttributes`, then click again. The new burst disappears sooner. Restore `4` and click again. Changing an initialization input affects the next emission.

## If the result surprises you

If a size change vanishes on the next frame, look for a later write in Post Integration. If the motion changes when you increase iterations, check the [time-step rules](../ComputeSystem.md#frame-time-and-iterations). The integration stages handle substeps internally. A custom force that reads global frame time may still see a full frame.

## Continue

- [Reference Integration](../../help/Particles/Simulation/Reference%20Integration.vl) — compare integration modes and remove drag temporarily.
- [HowTo Debug Buffers](../../help/Particles/General/HowTo%20Debug%20Buffers.vl) — inspect individual particle records in the buffer.
- [HowTo Render Particles With DrawShader](../../help/Particles/Rendering/HowTo%20Render%20Particles%20With%20DrawShader.vl) — switch the drawing technique without redesigning emission.
- [Example Steer Particles with Optical Flow](../../help/Particles/Simulation/Example%20Steer%20Particles%20with%20Optical%20Flow.vl) — separate emission from motion driven by video.

[Compute and buffers](Compute.md) · [Neighborhoods](Neighbors.md) · [Fluids](Fluids.md)
