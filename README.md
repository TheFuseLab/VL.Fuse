# VL.Fuse

[![NuGet (including prereleases)](https://img.shields.io/nuget/vpre/VL.Fuse?logo=nuget&style=flat-square)](https://www.nuget.org/packages/VL.Fuse/) [![Matrix](https://img.shields.io/matrix/VL.Fuse:matrix.org?label=chat%20on%20element&logo=element&style=flat-square)](https://app.element.io/#/room/%23VL.Fuse:matrix.org) [![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg?style=flat-square)](https://github.com/TheFuseLab/VL.Fuse/blob/b1a2e92d59f33c62941b78fc229f4d98d3f2f68a/LICENSE)

Build shaders, particle simulations and image processing pipelines visually in [vvvv gamma](https://vvvv.org/). VL.Fuse runs shader graphs on the GPU and uses [Stride](https://www.stride3d.net/) for rendering. Change the graph while it runs and see the result as you patch.

![VL.Fuse](https://media.githubusercontent.com/media/TheFuseLab/VL.Fuse/b1a2e92d59f33c62941b78fc229f4d98d3f2f68a/documentation/fuse_banner.png)

## Install VL.Fuse 1.1

Use [vvvv gamma 8.0](https://vvvv.org/blog/2026/vvvv-gamma-8.0-release/) on **Windows x64**. For gamma 7.1, keep the 1.0 version already working in your project.

1. Create a document outside any Fuse source checkout. Open the Package Manager.
2. Search for `VL.Fuse` on NuGet.org. Select the version you want to use. For a release candidate, enable prereleases and choose the exact RC version.
3. Save and reopen the document. Check the resolved version before opening the examples.

Testing a local build? Add the folder containing the `.nupkg` as a package source and keep NuGet.org available for dependencies. See the [build instructions](https://github.com/TheFuseLab/VL.Fuse/blob/b1a2e92d59f33c62941b78fc229f4d98d3f2f68a/CONTRIBUTING.md) for details.

## Draw your first shape

Press **F1**, select **Learn** and search for `Stroke`. Under **Fuse → Signed Distance Fields**, open **Draw a Rectangle with Fill and Stroke (2D SDF)**. Compare the mask, fill and outline on the same canvas. [View the patch source on GitHub](https://github.com/TheFuseLab/VL.Fuse/blob/b1a2e92d59f33c62941b78fc229f4d98d3f2f68a/help/Signed%20Distance%20Fields/HowTo%20Draw%20a%20Rectangle%20with%20Fill%20and%20Stroke%20%282D%20SDF%29.vl).

Change **Width** from `0.06` to `0.12`. The cyan outline gets thicker. Why does the texture stay magenta? [Trace the fill and outline branches](https://github.com/TheFuseLab/VL.Fuse/blob/29513b7c97b55732eb5d04b40c03b6da645887f9/docs/guide/DistanceFields.md), then restore `0.06`.

## Learn Fuse

- [Read the illustrated guide](https://github.com/TheFuseLab/VL.Fuse/blob/29513b7c97b55732eb5d04b40c03b6da645887f9/docs/README.md) to follow a shader expression, update a buffer or couple particles to a 3D fluid. In a source checkout, start at `docs/README.md`.
- [Find examples by node](https://github.com/TheFuseLab/VL.Fuse/blob/29513b7c97b55732eb5d04b40c03b6da645887f9/docs/nodes/README.md) when you know the name of a building block. Bold links flag examples that focus on it.
- [Explore all 289 help patches by task](https://github.com/TheFuseLab/VL.Fuse/blob/29513b7c97b55732eb5d04b40c03b6da645887f9/docs/HelpPath.md) when you know the result you want. The task index is also installed as `docs/HelpPath.md`.

## Upgrade from 1.0

Work on a copy. Check external package references and unresolved pins, especially the texture input on `Texture2DVectorField` and the camera connection on `OctreePlyCull`. The [release and upgrade notes](https://github.com/TheFuseLab/VL.Fuse/blob/b1a2e92d59f33c62941b78fc229f4d98d3f2f68a/docs/Release-1.1.md) include migration examples and known pin changes. You can also read them offline in `docs/Release-1.1.md`.

## License and community

VL.Fuse 1.1 is released under the [MIT License](https://github.com/TheFuseLab/VL.Fuse/blob/b1a2e92d59f33c62941b78fc229f4d98d3f2f68a/LICENSE). The package includes the license text in `LICENSE` and separate notices for the bundled third-party tools.

[Join the Matrix chat](https://app.element.io/#/room/%23VL.Fuse:matrix.org) or [watch the original Fuse presentation](https://youtu.be/4xDShgbKTsQ?t=920).

## Supporters

### Development Partner

* [Refik Anadol Studio](https://refikanadolstudio.com/)

### Platinum Sponsor

* [Marshmallow Laser Feast](https://marshmallowlaserfeast.com/)

### Gold Sponsor

* [Takuma Nakata](https://www.takumanakata.com/)

### Sponsors

* [M-Box](https://www.m-box.de/)
* [Quayola](https://quayola.com/)
* [Schnellebuntebilder](https://schnellebuntebilder.de/)
* [Wirmachenbunt](https://wirmachenbunt.de/)
* CloneProduction

### Super Backers

* [MESO](https://meso.design/en)
* [Analog Native](https://analognative.net/)
* [Naut](https://naut.ch/)
* [Noir](https://www.instagram.com/random_noir/)
* [Arístides García](https://www.aristidesgarcia.de/)

### Backers

Tally Yalesford, Aleksei Lizunov, Shaul Tzemach, Amairu, Studio de Maan, Studio Brüll, Sebescudie, Urbandrone, C Nisidis, David Bührer, Bryan Mischling, Lorenz Potthast, Minoru Ito, Toby Knyvett, Noir, M4d, Circuitb, Karafiat, Konstantin Semilakovs, Martin Bvoerhof, Didi Bruckmayr, Randall Vásquez, Christine Mayerhofer, Tin Tran, Chris Plant, Metarchetype, Motzi, Achim Stromberger, Robe Santoro, Andreu Lucio, chk, Amir Bastan, ExperiensS, Andres Alvarez
