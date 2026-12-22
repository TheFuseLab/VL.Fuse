# Changelog

All notable changes to the Fuse project will be documented in this file.

## 1.1.0-rc.4

- Fixed raw particle buffer access on AMD hardware and read-only views for vertex and geometry shaders.
- Fixed GPU skinning of instanced FBX models and guarded skeleton traversal.
- Switched depth sorting and ColorHistogram to the Fuse GPU sorter. SortBuffer now accepts floating-point keys and preserves the order of equal keys.
- Corrected buffer strides, viewer connections, the Liner example and window positions on smaller displays.
- Added a help export tool and automatic texture export for HowTo Render Particles With DrawShader.

## 1.1.0-rc.3

- Compute graphs skip empty stage pins and report misplaced resource field assignments.

## 1.1.0-rc.2

Requires vvvv gamma 8.0 and .NET 10 on Windows x64. Keep gamma 7.1 projects on the 1.0 series.

The second release candidate updates package documentation and metadata. The runtime changes below describe the 1.1 line. See the [migration guide](docs/Release-1.1.md) before upgrading an existing patch.

### Added

- Typed ComputeStage variants for structured buffers and textures, native Fluid3D and DirectVelocity particle integration.
- A task-based help index and 289 help patches in the package.
- GPU-only loading for octree point clouds and support for BoxGrid projections.
- A bundled MixinNodeFactory example that works without enabling project-wide shader discovery.

### Changed

- Package references now use gamma 8's dependency resolver. The package includes nested shader directories, help shaders, the native FBX loader and the font atlas generator.
- Static FBX models use the same synthetic root bone with ufbx and Assimp.

### Fixed

- Bounds checks for append, copy and neighborhood operations. Corrected SDF hit tests, volume depth limits, optical flow colors and tone mapping at black.
- Restored legacy CheckObstacle and FluidOperator calls and corrected first-frame rendering in selected examples.
- `StripEmitter` now keeps `StripId` and `StripBlend` nonnegative when the write position wraps around the first strip.
- HowTo Render Line Strips with weights now sizes the particle buffer from `Strips` and `Strip Length` so both renderers use valid indices.
- `UnitAxis` now defaults to +Y. To keep the previous +X result, set `Orientation` to `XPositive`. If a saved pin or IOBox contains the invalid name `Y_Positive`, select `YPositive` for +Y. A connected `AxisIndex` still takes precedence.
- Shader generation for texture indexing, 3D value noise derivatives, interlocked buffer operations and nodes with colliding hash codes.
- CircularFractal now includes the last whole octave and weights partial octaves consistently. The field fades in from zero over the first octave. Sampling the origin no longer divides by zero.
- Compute effects are disposed when a rebuild replaces them.
- Updated particle, texture trail, shaping function and viewer examples to match the current nodes.

## 0.1.X - Unreleased

### Added

- Fresnel node and help patches
- New Texture object method nodes as per https://docs.microsoft.com/en-us/windows/win32/direct3dhlsl/dx-graphics-hlsl-to-type  
- New 3D SDF fractals
- Easing functions

### Changed

- Added more documentation on Noise and SDF
- Explicit GpuIn no longer required when working inside of regions

### Deprecated

### Removed

### Fixed

- Texture sampling will now work when used in Stride Matieral context
- VolumeSDF working with Raymarch (Material) 
