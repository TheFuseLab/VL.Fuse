[CmdletBinding()]
param(
    [string] $Version,
    [string] $OutputDirectory = (Join-Path $PSScriptRoot '..\artifacts')
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot\..").Path
$spec = Join-Path $PSScriptRoot 'VL.Fuse.nuspec'
if (!$Version) {
    $Version = ([xml](Get-Content -LiteralPath $spec -Raw)).package.metadata.version
}
if ($Version -cnotmatch '^\d+\.\d+\.\d+(-[0-9A-Za-z-]+(\.[0-9A-Za-z-]+)*)?$') {
    throw "Invalid release version $Version"
}

foreach ($project in 'Fuse', 'Fuse.IO', 'Fuse.Compute') {
    dotnet build "$root\src\$project\$project.csproj" --configuration Release
    if ($LASTEXITCODE) { throw "Build failed for $project" }
}

dotnet pack $spec --version $Version --output $OutputDirectory
if ($LASTEXITCODE) { throw 'NuGet pack failed' }

$package = Join-Path $OutputDirectory "VL.Fuse.$Version.nupkg"
$required = @(
    'buildTransitive/VL.Fuse.targets', 'VL.Fuse.vl', 'VL.Fuse.HDE.vl', 'README.md', 'LICENSE', 'help/Help.xml',
    'docs/HelpPath.md', 'docs/Release-1.1.md',
    'lib/net10.0/Fuse.dll', 'lib/net10.0/Fuse.xml',
    'lib/net10.0/Fuse.Compute.dll', 'lib/net10.0/Fuse.Compute.xml',
    'lib/net10.0/Fuse.IO.dll', 'lib/net10.0/Fuse.IO.xml',
    'runtimes/win-x64/native/Fuse.Ufbx.dll', 'runtimes/win-x64/native/Fuse.Ufbx.LICENSE',
    'lib/net10.0/Font/Tools/msdf-atlas-gen/msdf-atlas-gen.exe',
    'lib/net10.0/Font/Tools/msdf-atlas-gen/LICENSE-msdf-atlas-gen.txt'
)
$required += Get-ChildItem "$root\vl", "$root\help", "$root\resources" -File -Recurse |
    Where-Object { $_.Extension -in '.vl', '.sdsl', '.pc', '.pcb' -or $_.FullName.StartsWith("$root\resources\") } |
    ForEach-Object {
        if ($_.Length -lt 256 -and (Get-Content -LiteralPath $_.FullName -TotalCount 1) -like 'version https://git-lfs*') {
            throw "Git LFS content missing for $($_.Name). Run git lfs pull."
        }
        [IO.Path]::GetRelativePath($root, $_.FullName).Replace('\', '/')
    }
$archive = [IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $package).Path)
try {
    foreach ($path in $required) {
        if (!$archive.GetEntry($path)) { throw "Missing package file $path" }
    }
    Write-Host "Verified $($required.Count) files in $package"
} finally {
    $archive.Dispose()
}
