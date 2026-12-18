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
can keep drawing while **Has Changed** is false.

## Fluid3D

Open `Fuse.Simulation.Fluid.3D.Fluid3D` to inspect the solver. Its operator and
entity graphs stay editable. The texture stages use the private compute
adapters. Leave **Time Step** at zero for automatic timing. The optional
**Time Step** on `TemperatureFluidEntity` accepts the same timing input.

The four examples in [help/Fluid/3d](../help/Fluid/3d) use only the package
for Fuse nodes. For prototypes that imported `Fuse.Fluid3D.Native.vl` or the
compatibility version of `ComputeSystem` directly, replace those references
with the public processes. Check downstream connections that previously
received `IGraphicsRendererBase`. The experimental C# process is called `ComputeRuntime`
and is an implementation detail.

## Regression checks

Run these commands from the repository root with Gamma 8 installed.
Set `VVVV_EXE` to the executable if using a custom installation.

```powershell
dotnet test PatchTests -c Release
dotnet test VLTests -c Release --filter TestCategory=ComputeSystem
```

The second command checks compilation of help patches that reference
`ComputeSystem`. For a rendering check, open the packaged Fluid3D examples
and verify that the fields evolve and that each preview responds to reset.
In the Node Browser, check that the package exposes one default
`ComputeSystem` and one default `ComputeStage` under `Fuse.Compute`.
The private adapter folders and timing helpers should remain hidden.
