# Media for the Fuse help patches

The four samples below were created for VL.Fuse and are covered by the repository's MIT license. All paths are relative to the package root. The patches should open offline without selecting a file.

| Sample | What to expect | When replacing the sample |
| --- | --- | --- |
| `resources/models/Reef.fbx` | A skinned fish with three animation clips (Glide, Swim, Turn) and a UV layer. The FBX examples sample its surface and animate six instances. | The instanced patch reads clips 0 and 2. Use clips on the same skeleton or change the indices. Adjust Scene Scale for the units of the new file. |
| `resources/models/Knot.ply` | A trefoil with 3,840 Gaussian splats, arranged in 320 rings of 12. The reference shows the rest shape. The other patches displace the splats. | Use binary little-endian Gaussian PLY data with position, normals, spherical harmonic coefficients, opacity, log scales and rotation. The sample uses only the constant harmonic for color. |
| `resources/textures/BoxGridAtlas.png` | Six numbered tiles with arrows marking the top. The atlas is also used to show UVs on the fish. | Each tile is 256 × 384 pixels. The BoxGrid patch divides the six rectangles (x, y, width, height) by 768 to normalize the coordinates. Adjust the rectangles and normalization together. |
| `resources/textures/Flow/` | A seamless sequence of 48 PNG frames at 192 × 192 pixels. Alternating rows of rings move one pixel per frame in opposite directions. | Use a numbered image sequence. Check the directory, search pattern, playback and looping on ImagePlayer. |

The PLY and BoxGrid octree examples share the existing `resources/models/Tree.ply` point cloud. The semantics example uses the existing `resources/textures/Shadertoy/01.jpg`. Keep the original credits for these assets.

Before packing, fetch Git LFS content and verify that the package contains the binary files. The help examples require the actual data to render.
