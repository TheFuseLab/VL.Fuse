# Working with VL.Fuse

[Install VL.Fuse](../README.md#install-vlfuse-11) · [Find a patch by task](HelpPath.md) · [Find a patch by node](nodes/README.md) · [Upgrade to 1.1](Release-1.1.md)

**Start with [the rectangle](guide/DistanceFields.md).** Open **F1 → Learn** in vvvv gamma 8, search for `Stroke` and choose **Draw a Rectangle with Fill and Stroke (2D SDF)**. Double the outline width. Why does the texture stay magenta? Trace the wire entering the texture renderer.

| [Fields and shapes](guide/DistanceFields.md) | [Neighborhoods](guide/Neighbors.md) | [Volumes](guide/Fluids.md) |
| --- | --- | --- |
| [![Cyan outline of a rectangle](guide/images/rectangle-stroke.png)](guide/DistanceFields.md) | [![Colored connections between nearby particles](guide/images/neighbors.png)](guide/Neighbors.md) | [![Fluid flowing around orange obstacles](guide/images/fluid-grid.png)](guide/Fluids.md) |

## How to read a Fuse patch

A VL wire can carry a value, a shader expression, a resource or a stage that performs work. Start at the output you care about and trace upstream.

- **What is evaluated?** A `ShaderNode<T>` describes a calculation. Follow the coordinates and inputs that vary per pixel, vertex or compute invocation.
- **Where is the result used?** A draw graph turns expressions into a rendering effect. A compute stage can write records or texture cells that later stages read. Identify the resource shared between the writer and reader.
- **When does it run?** Follow the stage order into `ComputeSystem`. Separate changes to the simulation from changes to the renderer displaying it.

For a first shader, work through **Shader expressions → Noise and fields → Mesh rendering**. For a simulation, follow **Compute and buffers → Particles → Fluids**. Each chapter opens one editable example, traces its connections and gives a small experiment you can undo.

## Choose a guide

| Topic | What you will learn | F1 → Learn |
| --- | --- | --- |
| [Shader expressions](guide/ShaderNodes.md) | Compare CPU values, GPU expressions and generated code. | `ShaderNode` |
| [2D distance fields](guide/DistanceFields.md) | Turn a distance into a mask, an outline or a texture. | `Stroke` |
| [Texture sampling](guide/Sampling.md) | Separate UVs, the sample position and the mip level. | `Sample a Texture` |
| [Noise and fields](guide/Noise.md) | Choose a scalar, a vector and a coordinate space. | `Noise domain` |
| [Mesh rendering](guide/Rendering.md) | Trace the vertex and pixel paths into Stride. | `Workflow` |
| [Shader functions](guide/Functions.md) | Read return values, mutable arguments and delegates. | `Custom functions` |
| [Raymarching](guide/Raymarching.md) | Trace an SDF and inspect its shading inputs. | `What is Raymarching` |
| [Compute and buffers](guide/Compute.md) | Separate allocation, writes, scheduling and drawing. | `What is ComputeSystem` |
| [Texture compute](guide/TextureCompute.md) | Follow a dispatch into a texture and inspect a frozen slice. | `HowTo Write To Texture` |
| [Particles](guide/Particles.md) | Trace one particle from birth to its last visible frame. | `ParticleSystem` |
| [Neighborhoods](guide/Neighbors.md) | Control the search radius and the edge budget. | `VoronoiTracking` |
| [Fluids](guide/Fluids.md) | Separate simulation, volume rendering and particle coupling. | `Fluid Introduction` |
| [Point clouds](guide/PointClouds.md) | Trace file attributes to a draw call and check the color range. | `Render a PLY Pointcloud` |

## Diagnose a result

| Symptom | First check |
| --- | --- |
| A preview changes but the exported texture does not | [Check the branch connected to the texture input](guide/DistanceFields.md#follow-the-graph). |
| A pattern slides as a mesh moves | [Compare object and world coordinates](guide/Noise.md#if-the-result-surprises-you). |
| A buffer contains data but the scene is empty | [Trace the resource into the renderer](guide/Compute.md#follow-the-graph) and check the [particle visibility test](guide/Particles.md#follow-the-graph). |
| A simulation changes speed with iteration count | [Check where the time step is applied](ComputeSystem.md#frame-time-and-iterations). |
| A file example lacks its model or texture | [Check sample assets and formats](HelpSamples.md). |

## Using the reference with an AI assistant

Give the assistant the package version, a patch name and the observation you need to explain. For example, “In the rectangle patch, which wire must I change to export the cyan outline? Name both pins and tell me what should stay unchanged.”

Start with the [node index](nodes/README.md) or [task index](HelpPath.md). Read the linked `.vl` file for the actual connections. The [repository context](../AI_CONTEXT.md#working-with-help-patches) explains how to follow IDs across a graph. A captured output records one state. The **Try one change** sections describe experiments to repeat in gamma.

## Deeper references

- [ComputeSystem](ComputeSystem.md) covers scheduling, resources, stages and simulation timing.
- [Fluid transport](FluidTransport.md) compares solver behavior at specific revisions.
- [Architecture](../ARCHITECTURE.md) and [patterns](../PATTERNS.md) cover implementation work.
- [Writing help patches](HelpPatches.md) and [maintaining the guide](GuideMaintenance.md) explain how examples, images and node references stay connected.
