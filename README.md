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

[Explore all 289 help patches by task](https://github.com/TheFuseLab/VL.Fuse/blob/b1a2e92d59f33c62941b78fc229f4d98d3f2f68a/docs/HelpPath.md). The index is also installed as `docs/HelpPath.md`. For compute, search for `What is ComputeSystem` in Learn and follow the stages from top to bottom. Try `Write To Texture` for texture resources or `Fluid Introduction` for a 3D simulation.

## Export a help patch with its files

In gamma 8, use **F10** and select **Relative to output**. Gamma keeps asset paths relative to the executable. Moving just the EXE folder can leave a patch without its textures or models.

The **HowTo Render Particles With DrawShader** example automatically includes its sprite texture when exported under its original name with the installed package. For other examples with external assets, use the bundle script below.

In PowerShell 7, start in the installed package folder. Supply the original help patch and the directory containing the exported EXE. Choose a new destination outside the export.

```powershell
$name = 'HowTo Render Particles With DrawShader'
./tools/New-HelpBundle.ps1 -Patch "help/Particles/Rendering/$name.vl" -ExportDirectory "D:/Exports/$name/$name" -Destination "D:/Shows/Particles"
```

Move the **whole destination folder**. Start the EXE at the path printed by the script. It preserves the layout of the example and copies its static resource files and shared library assets. Add any paths you set dynamically yourself. In a source checkout the script is under `deployment`.

## Upgrade from 1.0

Work on a copy. Check external package references and unresolved pins, especially the texture input on `Texture2DVectorField` and the camera connection on `OctreePlyCull`. The [release and upgrade notes](https://github.com/TheFuseLab/VL.Fuse/blob/e5c89080da30b2bbda93b9227580f978b0fbb577/docs/Release-1.1.md) include migration examples and known pin changes. You can also read them offline in `docs/Release-1.1.md`.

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
