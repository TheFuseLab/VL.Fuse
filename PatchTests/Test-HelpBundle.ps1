#requires -Version 7.0
# No compiler required. Exercise the same bundle layout as an F10 export.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$tool = Join-Path $root 'deployment/New-HelpBundle.ps1'
$report = @(& $tool -Audit)
$examples = Get-ChildItem "$root/help" -Recurse -Filter '*.vl' -File
if (!$examples -or $examples.Count -ne $report.Count) { throw 'Incomplete help audit' }

function Assert-FuseAsset([string] $Name, [string] $Asset) {
    $row = @($report | Where-Object { [IO.Path]::GetFileNameWithoutExtension($_.Patch) -eq $Name })
    if ($row.Count -ne 1 -or $row[0].Assets.Replace('\','/').Split(';') -notcontains $Asset) {
        throw "Missing $Asset in $Name"
    }
}

Assert-FuseAsset 'HowTo Render Particles With DrawShader' 'resources/textures/thuglee-03.jpg'
if ((Get-FileHash "$root/help/Particles/Rendering/resources/textures/thuglee-03.jpg").Hash -ne (Get-FileHash "$root/resources/textures/thuglee-03.jpg").Hash) {
    throw 'The editor and export textures differ'
}
Assert-FuseAsset 'Explanation Why to use a Delegate function' '../../../resources/textures/EnviromentMaps/SingaporeAlley2_RC_512_.dds'
Assert-FuseAsset 'HowTo Sample a Texture' '../../../resources/textures/base_layer.png'
Assert-FuseAsset 'Example Use Optical Flow' '../../../resources/textures/Flow/00.png'

function Assert-FuseFailure([scriptblock] $Run, [string] $Expected) {
    try { & $Run } catch {
        if ($_.Exception.Message -like "*$Expected*") { return }
        throw
    }
    throw "Expected a failure containing $Expected"
}

$test = Join-Path ([IO.Path]::GetTempPath()) ('fuse-bundle-' + [guid]::NewGuid())
New-Item -ItemType Directory -Path $test | Out-Null
try {
    foreach ($dir in 'tools','vl','help/Topic/Deep','resources/frames','output/data') {
        New-Item -ItemType Directory -Path "$test/$dir" | Out-Null
    }
    Copy-Item -LiteralPath $tool -Destination "$test/tools"
    $fixture = "$test/tools/New-HelpBundle.ps1"
    $patch = "$test/help/Topic/Deep/Demo.vl"
    $bundle = "$test/My Bundle"
    $arguments = @{ Patch=$patch; ExportDirectory="$test/output"; Destination=$bundle }
    'exe' | Set-Content "$test/output/Demo.exe"
    'nested' | Set-Content "$test/output/data/item"
    'lib' | Set-Content "$test/resources/light.dds"
    'first' | Set-Content "$test/resources/frames/a.png"
    'second' | Set-Content "$test/resources/frames/b.png"
    'unused' | Set-Content "$test/resources/skipped.jpg"
    '<Document><Pad Value="..\resources\light.dds"/></Document>' | Set-Content "$test/vl/Lib.vl"
    '<Document><Pad Value="..\..\..\resources\frames\"/><Pin DefaultValue="../../../resources/frames/a.png"/></Document>' | Set-Content $patch
    $exe = & $fixture @arguments
    $app = Split-Path $exe
    if (!(Test-Path -LiteralPath $exe) -or (Get-Content "$app/data/item") -ne 'nested' -or
        (Get-Content "$app/../resources/light.dds") -ne 'lib' -or
        (Get-Content "$app/../../../resources/frames/b.png") -ne 'second' -or
        (Test-Path "$bundle/resources/skipped.jpg")) { throw 'Incorrect bundle layout' }
    Assert-FuseFailure { & $fixture @arguments } 'new destination'
    $arguments.Destination = "$test/collision"
    # A publish output colliding with a root library asset must not leave a partial bundle.
    '<Document><Pad Value="resources/skipped.jpg"/></Document>' | Set-Content "$test/VL.Fuse.vl"
    New-Item -ItemType Directory -Path "$test/output/resources" | Out-Null
    'other' | Set-Content "$test/output/resources/skipped.jpg"
    $failed = $false
    try { & $fixture @arguments } catch { $failed = $true }
    if (!$failed -or (Test-Path "$test/collision") -or (Get-ChildItem $test -Filter '.fuse-*' -Force)) {
        throw 'An output collision must fail without leaving a partial directory'
    }
    # A byte-identical asset already placed by MSBuild is valid in a bundle.
    $arguments.Destination = "$test/identical"
    'unused' | Set-Content "$test/output/resources/skipped.jpg"
    $same = & $fixture @arguments
    if ((Get-Content "$(Split-Path $same)/resources/skipped.jpg") -ne 'unused') {
        throw 'Preinstalled resource changed'
    }
    $arguments.Destination = "$test/output/nested"
    Assert-FuseFailure { & $fixture @arguments } 'new destination'
    $arguments.ExportDirectory = "$test/output/"
    Assert-FuseFailure { & $fixture @arguments } 'new destination'
    $arguments.Destination = "$test/second"
    '<Document><Pad Comment="Path" Value="..\old\scene.dds"/></Document>' | Set-Content $patch
    Assert-FuseFailure { & $fixture @arguments } 'External path'
    '<Document><Pin Name="Path" DefaultValue="assets\Scene1.abc"/></Document>' | Set-Content $patch
    Assert-FuseFailure { & $fixture @arguments } 'External path'
    '<Document><Pad Value="../../../resources/../outside"/></Document>' | Set-Content $patch
    Assert-FuseFailure { & $fixture @arguments } 'Unexpected resource path'
    '<Document><Pad Value="resources/../outside"/></Document>' | Set-Content $patch
    Assert-FuseFailure { & $fixture @arguments } 'Unexpected resource path'
    '<Document><Pad Value="../../../resources/missing.png"/></Document>' | Set-Content $patch
    Assert-FuseFailure { & $fixture @arguments } 'missing.png'
    if (Test-Path "$test/second") { throw 'Failed validation created a partial bundle' }
    Write-Host "Verified bundle layout, resource checks and $($report.Count) example paths"
} finally {
    $resolved = (Resolve-Path -LiteralPath $test).Path
    if ($resolved -eq [IO.Path]::GetFullPath($test) -and !(Get-Item -LiteralPath $resolved).LinkType) {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
