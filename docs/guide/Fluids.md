# Simulate and display a 3D fluid

[Guide](../README.md) · [Node examples](../nodes/Simulation.md) · [All tasks](../HelpPath.md)

**Open in gamma 8** — F1 → Learn → `Fluid Introduction` → [Explanation Fluid Introduction](../../help/Fluid/3d/Explanation%20Fluid%20Introduction.vl).

The orange geometry and the colored plumes share a space, but they reach the screen through different renderers. Trace the obstacle field, the simulation and the display separately.

![Red and cyan fluid near orange solid obstacles inside the wireframe simulation bounds](images/fluid-grid.png)

## Follow the graph

| Question | Follow |
| --- | --- |
| Where does the solve happen? | `GridSpace (3D)` supplies the grid to `Fluid3D`. The obstacle operator describes the solid regions. |
| What advances the simulation? | `Fluid3D.Output` feeds `ComputeSystem.Compute Stage`. The saved **Iteration Count** is `10`. |
| Where does the visible volume come from? | Follow the color and density attributes through `SampleTextureResource3D`. Look for the samples used by `Raymarch (Volume)`. |
| Why does the volume stop at the solids? | `RayMarch (Basic).Distance` feeds the volume renderer's `Check Distance`. This is a visibility decision alongside the simulation's obstacle handling. |

## Try one change

Reduce **Vorticity Strength** from `1.7` to `0`. Watch how the curls soften over time. Restore `1.7` and let the flow develop again. Compare the motion over several frames. The screenshot records one instant.

## If the result surprises you

If the volume moves but particles stay still, open [Using Fluid3D with Particles](../../help/Fluid/3d/Example%20Using%20Fluid3D%20with%20Particles.vl). The system schedules the fluid first. The particle stage samples velocity at each particle position using the grid transform.

Trace `SampleFluidVelocity` through `ApplyVelocity` to `IntegrationStage.Pre Integration`. In `DirectVelocity` mode this is a velocity in world units per second. The integrator applies time. Multiplying by the time step upstream would apply it twice. Set **Strength** from `1` to `0` and back to isolate this coupling.

## Continue

- [Example Using Fluid3D with Particles](../../help/Fluid/3d/Example%20Using%20Fluid3D%20with%20Particles.vl) — toggle Show Obstacles and Show Volume to inspect the shared space.
- [Example Dissolve Particles Spheres](../../help/Fluid/3d/Example%20Dissolve%20Particles%20Spheres.vl) — compare a moving emitter with velocity sampled from the fluid.
- [Reference Raymarch (Volume)](../../help/Raymarch/Volumetric/Reference%20Raymarch%20%28Volume%29.vl) — inspect the volume renderer separately.

[Texture compute](TextureCompute.md) · [Particles](Particles.md) · [Raymarching](Raymarching.md)
