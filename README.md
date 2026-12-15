# VL.Fuse

[![Nuget (with prereleases)](https://img.shields.io/nuget/vpre/VL.Fuse?logo=nuget&style=flat-square)](https://www.nuget.org/packages/VL.Fuse/) [![Matrix](https://img.shields.io/matrix/VL.Fuse:matrix.org?label=chat%20on%20element&logo=element&style=flat-square)](https://app.element.io/#/room/#VL.Fuse:matrix.org) [![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg?style=flat-square)](https://opensource.org/licenses/MIT)

![VL.Fuse](https://raw.githubusercontent.com/TheFuseLab/VL.Fuse/1.0/documentation/fuse_banner.png)

An open source library for visually programming on the GPU, built to enable rapid workflows and modular approaches to accelerated graphics, logic and computation. 

It is built for use in [vvvv gamma](https://visualprogramming.net/) and follows its "always runtime" model allowing for fast design and programming work with no build or compile process in between you and your results.

Rendering uses the [Stride 3D Engine](https://stride3d.net/) integration for vvvv, allowing for game engine style PBR materials, lighting & post effects all without having to write a single script.

As a community supported effort we make it to use in real world projects and aim to share the fruits of its research & development with our peers in the creative coding and generative design communities.

Here is the preview release presentation: [Release Presentation: FUSE](https://youtu.be/4xDShgbKTsQ?t=920)

## Installing

VL.Fuse 1.1 targets [vvvv gamma 8](https://vvvv.org/blog/2026/vvvv-gamma-8.0-release/) on Windows x64. Open the document's dependencies in gamma and search for `VL.Fuse` in the package manager. Enable prereleases to select a published 1.1 beta. Save the document with the package reference so gamma can restore it when the project is opened on another machine.

For gamma 7.1, stay on the 1.0 series. To try the development version or build a local package, see [Contributing](https://github.com/TheFuseLab/VL.Fuse/blob/1.1/CONTRIBUTING.md).

## Getting started

Press <kbd>F1</kbd> in vvvv gamma and select **Learn** in the Help Browser. Search for `Rectangle` or `Stroke`. Under **Fuse → Signed Distance Fields**, open [Draw a Rectangle with Fill and Stroke (2D SDF)](help/Signed%20Distance%20Fields/HowTo%20Draw%20a%20Rectangle%20with%20Fill%20and%20Stroke%20%282D%20SDF%29.vl). Compare the mask, fill and outline on one canvas.

[Explore more examples by task](docs/HelpPath.md), from reading shader values to combining distance fields and running a simulation.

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
