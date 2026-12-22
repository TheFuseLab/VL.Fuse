#requires -Version 7.0
<#
.SYNOPSIS
Collect a Gamma 8 RelativeToOutput export and the assets used by a Fuse example.
.PARAMETER Patch
Path to the original .vl file under help in this checkout or package.
.PARAMETER ExportDirectory
The directory containing the exported .exe, not the compiler's src directory.
.PARAMETER Destination
New directory to distribute as a unit. The input files are never modified.
#>
[CmdletBinding(DefaultParameterSetName='Bundle')]
param(
    [Parameter(Mandatory, ParameterSetName='Bundle')] [string] $Patch,
    [Parameter(Mandatory, ParameterSetName='Bundle')] [string] $ExportDirectory,
    [Parameter(Mandatory, ParameterSetName='Bundle')] [string] $Destination,
    [Parameter(Mandatory, ParameterSetName='Audit')] [switch] $Audit
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$help = Join-Path $root 'help'
$resources = Join-Path $root 'resources'

function Get-FuseAssets([IO.FileInfo] $Document) {
    $xml = [xml](Get-Content -LiteralPath $Document.FullName -Raw -Encoding utf8)
    $values = $xml.SelectNodes('//@Value | //@DefaultValue')
    $prefix = [IO.Path]::GetRelativePath($Document.DirectoryName, $resources).Replace('\', '/') + '/'
    $seen = [Collections.Generic.HashSet[string]]::new()
    foreach ($value in $values) {
        $path = $value.Value.Replace('\', '/')
        if ($path -match '[\r\n]') { continue } # Embedded shader source or prose
        if ($path -notmatch '(^|/)resources/') {
            if ($path -match '^(?:\.\./|[a-z]:/|//[\w.-]+/|assets/)') {
                throw "External path in $Document - $path"
            }
            continue
        }
        if (!$seen.Add($path)) { continue }
        # The same literal must resolve inside the package and inside the bundle.
        $base = if ($path.StartsWith('resources/', [StringComparison]::Ordinal)) { 'resources/' } else { $prefix }
        if (!$path.StartsWith($base, [StringComparison]::Ordinal) -or
            $path.Substring($base.Length) -match '(^|/)\.\.?(/|$)|^/|:') {
            throw "Unexpected resource path in $Document - $path"
        }
        $item = Get-Item -LiteralPath (Join-Path $Document.DirectoryName $path)
        $files = if ($item.PSIsContainer) {
            Get-ChildItem -LiteralPath $item.FullName -File -Recurse
        } else { $item }
        if (!$files) { throw "Empty resource directory in $Document - $path" }
        foreach ($file in $files) {
            if ($file.Length -eq 0 -or ($file.Length -lt 256 -and
                (Get-Content -LiteralPath $file.FullName -TotalCount 1) -like 'version https://git-lfs*')) {
                throw "Missing resource content in $Document - $file"
            }
            [pscustomobject]@{
                Relative = [IO.Path]::GetRelativePath($Document.DirectoryName, $file.FullName)
                Source = $file.FullName
            }
        }
    }
}

# Library paths are relative to the executable too. Keep them separate from
# deeper help paths, and include only the library's explicit resource literals.
$library = @(
    Get-ChildItem -LiteralPath $root -File -Filter 'VL.Fuse*.vl'
    Get-ChildItem -LiteralPath (Join-Path $root 'vl') -File -Filter '*.vl' -Recurse
)
$libraryAssets = @($library | ForEach-Object { Get-FuseAssets $_ } | Sort-Object Relative -Unique)

if ($Audit) {
    foreach ($document in Get-ChildItem -LiteralPath $help -File -Filter '*.vl' -Recurse) {
        $assets = @(Get-FuseAssets $document | Sort-Object Relative -Unique)
        [pscustomobject]@{
            Patch = [IO.Path]::GetRelativePath($root, $document.FullName)
            Files = $assets.Count
            Assets = $assets.Relative -join ';'
        }
    }
    return
}

$document = Get-Item -LiteralPath $Patch
$export = [IO.Path]::TrimEndingDirectorySeparator((Get-Item -LiteralPath $ExportDirectory).FullName)
$destinationPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Destination)
$bundle = [IO.Path]::TrimEndingDirectorySeparator($destinationPath)
$relative = [IO.Path]::GetRelativePath($help, $document.FullName)
if ($document.Extension -ne '.vl' -or $relative.StartsWith('..') -or [IO.Path]::IsPathRooted($relative)) {
    throw "Select an original example under $help"
}
$exe = $document.BaseName + '.exe'
if (!(Test-Path -LiteralPath (Join-Path $export $exe) -PathType Leaf)) {
    throw "Expected $exe in $export"
}
if ((Test-Path -LiteralPath $bundle) -or
    $bundle.StartsWith($export + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Choose a new destination outside the export directory'
}
if (Get-ChildItem -LiteralPath $export -Attributes ReparsePoint -Recurse -Force | Select-Object -First 1) {
    throw 'The export contains a linked file or directory. Use a self-contained export folder.'
}
$assets = @(Get-FuseAssets $document | Sort-Object Relative -Unique)
$layout = Split-Path ([IO.Path]::GetRelativePath($root, $document.FullName))
$parent = Split-Path $bundle
$stage = Join-Path $parent ('.fuse-' + [guid]::NewGuid())
$app = Join-Path $stage $layout
$copies = foreach ($asset in ($assets + $libraryAssets | Sort-Object Relative -Unique)) {
    $target = [IO.Path]::GetFullPath((Join-Path $app $asset.Relative))
    if (!$target.StartsWith($stage + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Resource outside the bundle: $target"
    }
    [pscustomobject]@{ Source = $asset.Source; Target = $target }
}

# Build beside the final destination. A failed copy must not look ready to ship.
New-Item -ItemType Directory -Path $stage | Out-Null
try {
    [IO.Directory]::CreateDirectory((Split-Path $app)) | Out-Null
    Copy-Item -LiteralPath $export -Destination $app -Recurse -Force
    foreach ($copy in $copies) {
        [IO.Directory]::CreateDirectory((Split-Path $copy.Target)) | Out-Null
        # A buildTransitive target can already have deployed the exact asset.
        if ([IO.File]::Exists($copy.Target) -and
            (Get-FileHash -LiteralPath $copy.Target).Hash -eq (Get-FileHash -LiteralPath $copy.Source).Hash) { continue }
        [IO.File]::Copy($copy.Source, $copy.Target, $false)
    }
    [IO.Directory]::Move($stage, $bundle)
} catch {
    $temporary = Get-Item -LiteralPath $stage -Force -ErrorAction SilentlyContinue
    if ($temporary -and !$temporary.LinkType -and $temporary.FullName -eq $stage) {
        Remove-Item -LiteralPath $stage -Recurse -Force
    }
    throw
}
Join-Path $bundle $layout $exe
