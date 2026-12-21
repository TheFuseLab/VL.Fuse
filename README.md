# VL.Fuse

[![Nuget (with prereleases)](https://img.shields.io/nuget/vpre/VL.Fuse?logo=nuget&style=flat-square)](https://www.nuget.org/packages/VL.Fuse/) [![Matrix](https://img.shields.io/matrix/VL.Fuse:matrix.org?label=chat%20on%20element&logo=element&style=flat-square)](https://app.element.io/#/room/#VL.Fuse:matrix.org) [![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg?style=flat-square)](https://opensource.org/licenses/MIT)

![VL.Fuse](https://raw.githubusercontent.com/TheFuseLab/VL.Fuse/1.0/documentation/fuse_banner.png)

VL.Fuse lets you build GPU programs visually in vvvv gamma. Patch shaders, particle simulations and image processing pipelines in VL.

It is built for use in [vvvv gamma](https://visualprogramming.net/) and follows its "always runtime" model allowing for fast design and programming work with no build or compile process in between you and your results.

Rendering uses the [Stride 3D Engine](https://stride3d.net/) integration for vvvv, allowing for game engine style PBR materials, lighting & post effects all without having to write a single script.

As a community supported effort we make it to use in real world projects and aim to share the fruits of its research & development with our peers in the creative coding and generative design communities.

Here is the preview release presentation: [Release Presentation: FUSE](https://youtu.be/4xDShgbKTsQ?t=920)

## Installing

Use [vvvv gamma 8.0](https://vvvv.org/blog/2026/vvvv-gamma-8.0-release/) on Windows x64 for VL.Fuse 1.1.

1. Start with a new document outside any Fuse source checkout. If you received a local package, add the folder containing the `.nupkg` as a NuGet source. Keep nuget.org available for dependencies.
2. In the document dependencies, search for `VL.Fuse`. Enable prereleases if you are testing a release candidate. Select the exact version you want to test.
3. Save the document, reopen it and confirm the resolved package version. Try the rectangle example below before migrating an existing project.

When upgrading from 1.0, work on a copy. Check external package references and any red pins before saving over existing work. In older graphs, check the texture input on Texture2DVectorField and the camera connection on OctreePlyCull. Open [release and upgrade notes](docs/Release-1.1.md) or find `docs/Release-1.1.md` in the installed package.

For gamma 7.1, keep the 1.0 version already working in your project. To try the development version or build a local package, see [Contributing](https://github.com/TheFuseLab/VL.Fuse/blob/1.1/CONTRIBUTING.md).

## Getting started

Press <kbd>F1</kbd> in vvvv gamma and select **Learn** in the Help Browser. Search for `Rectangle` or `Stroke`. Under **Fuse → Signed Distance Fields**, open [Draw a Rectangle with Fill and Stroke (2D SDF)](help/Signed%20Distance%20Fields/HowTo%20Draw%20a%20Rectangle%20with%20Fill%20and%20Stroke%20%282D%20SDF%29.vl). Compare the mask, fill and outline on one canvas. If Learn returns several examples, search for `Stroke` and match the full title.

[Explore more examples by task](docs/HelpPath.md), from reading shader values to combining distance fields and running a simulation. The same index is available as `docs/HelpPath.md` in the installed package.

For compute work, search for `What is ComputeSystem` in Learn. Follow the stages from top to bottom. Then open `Write To Texture` for texture resources or `Fluid Introduction` for a 3D simulation.

## Supporters
### Development Partner
* Refik Anadol Studio     https://refikanadolstudio.com/
### Platinum Sponsor    
* Marshmallow Laser Feast https://www.marshmallowlaserfeast.com/
### Gold Sponsor
* Takuma Nakata     	    https://www.takumanakata.com/
### Sponsors
* M-Box             	    https://www.m-box.de/
* Quayola         		    https://quayola.com/
* Schnellebuntebilder     http://schnellebuntebilder.de/
* Wirmachenbunt     	    https://wirmachenbunt.de/
* CloneProduction			    https://cloneproduction.net
### Super Backers
* MESO             		    https://meso.design/en
* Analog Native           https://analognative.net/
* Naut             		    https://naut.ch/
* Noir                    https://www.instagram.com/random_noir/
* Arístides García        https://www.aristidesgarcia.de/

### Backers
Tally Yalesford, Aleksei Lizunov, Shaul Tzemach, Amairu, Studio de Maan, Studio Brüll, Sebescudie, Urbandrone, C Nisidis, David Bührer, Bryan Mischling, Lorenz Potthast, Minoru Ito, Toby Knyvett, Noir, M4d, Circuitb, Karafiat, Konstantin Semilakovs, Martin Bvoerhof, Didi Bruckmayr, Randall Vásquez, Christine Mayerhofer, Tin Tran, Chris Plant, Metarchetype, Motzi, Achim Stromberger, Robe Santoro, Andreu Lucio, chk, Amir Bastan, ExperiensS, Andres Alvarez
