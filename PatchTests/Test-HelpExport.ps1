#requires -Version 7.0
<#
.SYNOPSIS
Export two installed examples with Gamma 8. No asset bundler or post-export copy is used.
Run in a test profile with the specified package and its dependencies already restored.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $PackageDirectory,
    [Parameter(Mandatory)] [string] $Destination,
    [Parameter(Mandatory)] [string] $PackageSources,
    [string] $Compiler = "$env:ProgramFiles\vvvv\vvvv_gamma_8.0-win-x64\vvvvc.exe"
)

$ErrorActionPreference = 'Stop'
$root = (Get-Item -LiteralPath $PackageDirectory).FullName
$version = ([xml](Get-Content -LiteralPath "$root/VL.Fuse.nuspec" -Raw)).package.metadata.version
if (!$version -or (Test-Path -LiteralPath $Destination)) { throw 'Expected an installed package and a new destination' }
$destinationPath = (New-Item -ItemType Directory -Path $Destination).FullName
$asset = 'resources/textures/thuglee-03.jpg'
$expected = (Get-FileHash -LiteralPath "$root/$asset").Hash

foreach ($name in 'HowTo Render Particles With DrawShader','Reference ValueNoise') {
    $source = @(Get-ChildItem -LiteralPath "$root/help" -Recurse -File -Filter "$name.vl")
    if ($source.Count -ne 1) { throw "Expected one original for $name" }
    $inputFile = "$destinationPath/$name.vl"
    $text = [IO.File]::ReadAllText($source[0].FullName)
    $dependency = 'Location="VL.Fuse"'
    if ($text.Split($dependency).Length -ne 2) { throw "Missing or ambiguous dependency in $name" }
    [IO.File]::WriteAllText($inputFile, $text.Replace($dependency, "$dependency Version=`"$version`""))
    $output = "$destinationPath/export-$name"
    & $Compiler $inputFile --output-directory $output --self-contained false --asset-behavior RelativeToOutput `
        --platform x64 --rid win-x64 --output-type WinExe --export-package-sources $PackageSources
    if ($LASTEXITCODE) { throw "Export failed for $name" }
    $app = "$output/$name"
    $deps = Get-Content -LiteralPath "$app/$name.deps.json" -Raw | ConvertFrom-Json -AsHashtable
    if (!$deps.libraries.Contains("VL.Fuse/$version") -or !(Test-Path -LiteralPath "$app/$name.exe")) {
        throw "Unexpected package or missing executable for $name"
    }
    foreach ($dll in 'Fuse.dll','Fuse.IO.dll','Fuse.Compute.dll') {
        if ((Get-FileHash "$app/$dll").Hash -ne (Get-FileHash "$root/lib/net10.0/$dll").Hash) {
            throw "Unexpected $dll in $app"
        }
    }
    if ($name -eq 'Reference ValueNoise') {
        if (Test-Path -LiteralPath "$app/$asset") { throw 'Particle texture leaked into an unrelated export' }
    } else {
        $path = ([xml]$text).SelectSingleNode('//Pad[contains(@Value,"thuglee-03.jpg")]').Value
        if ($path.Replace('\','/') -cne $asset -or (Get-FileHash -LiteralPath "$app/$asset").Hash -ne $expected) {
            throw 'The exported texture must match the path in the patch and the packaged bytes'
        }
    }
    Write-Host "Verified $name using VL.Fuse $version"
}
