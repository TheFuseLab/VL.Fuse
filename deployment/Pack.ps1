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

$examples = @(& "$PSScriptRoot/New-HelpBundle.ps1" -Audit)
Write-Host "Checked resource paths in $($examples.Count) help patches"

foreach ($project in 'Fuse', 'Fuse.IO', 'Fuse.Compute') {
    dotnet build "$root\src\$project\$project.csproj" --configuration Release
    if ($LASTEXITCODE) { throw "Build failed for $project" }
}

dotnet pack $spec --version $Version --output $OutputDirectory
if ($LASTEXITCODE) { throw 'NuGet pack failed' }

$package = Join-Path $OutputDirectory "VL.Fuse.$Version.nupkg"
$required = @(
    'buildTransitive/VL.Fuse.targets', 'VL.Fuse.vl', 'VL.Fuse.HDE.vl', 'README.md', 'LICENSE', 'help/Help.xml',
    'docs/HelpPath.md', 'docs/Release-1.1.md', 'tools/New-HelpBundle.ps1',
    'help/Particles/Rendering/resources/textures/thuglee-03.jpg',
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
    # NuGet.org renders the README outside the repository. Check the packed files offline.
    function Read-PackageText([string] $Name) {
        $reader = [IO.StreamReader]::new($archive.GetEntry($Name).Open())
        try { $reader.ReadToEnd() } finally { $reader.Dispose() }
    }

    $metadata = ([xml](Read-PackageText 'VL.Fuse.nuspec')).package.metadata
    $licenseText = Read-PackageText 'LICENSE'
    if ($metadata.license.type -cne 'expression' -or $metadata.license.InnerText -cne 'MIT' -or
        $licenseText -cnotmatch '^MIT License\r?\n' -or
        $licenseText.ReplaceLineEndings() -cne (Get-Content -LiteralPath "$root\LICENSE" -Raw).ReplaceLineEndings()) {
        throw 'Expected the MIT license expression and the MIT license text'
    }
    if ($metadata.readme -cne 'README.md') { throw 'Expected README.md as the package readme' }
    $html = (ConvertFrom-Markdown -InputObject (Read-PackageText 'README.md')).Html
    foreach ($link in [regex]::Matches($html, '(?i)\b(?:href|src)="([^"]*)"')) {
        $target = $link.Groups[1].Value
        if ($target -notmatch '^https://[^/\s]+' -and $target -notmatch '^#.+') {
            throw "Use an absolute HTTPS link or a section anchor in the package README: $target"
        }
    }
    Write-Host "Verified $($required.Count) files in $package"
} finally {
    $archive.Dispose()
}
