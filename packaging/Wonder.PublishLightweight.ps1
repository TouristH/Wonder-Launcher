#requires -Version 7.4
# SPDX-License-Identifier: GPL-3.0-only
# Additional terms: see ADDITIONAL_TERMS.md in the repository root.
[CmdletBinding()]
param(
    [ValidateSet('win-x64','linux-x64')][string[]]$Runtime = @('win-x64','linux-x64'),
    [string]$SourceRoot,
    [string]$SourceArchive,
    [string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
Add-Type -AssemblyName System.Formats.Tar
$repository = Split-Path $PSScriptRoot -Parent
$version = ([xml](Get-Content -LiteralPath (Join-Path $repository 'Directory.Build.props') -Raw)).Project.PropertyGroup.Version
if (!$OutputDirectory) { $OutputDirectory = Join-Path $repository 'artifacts' }
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
$stage = Join-Path $OutputDirectory ('Wonder-lightweight-staging-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $stage -Force | Out-Null
if ($SourceRoot -and $SourceArchive) { throw 'Select SourceRoot or SourceArchive, not both.' }
if (!$SourceRoot) {
    if (!$SourceArchive) { $SourceArchive = Join-Path $OutputDirectory "Wonder-$version-source.tar.gz" }
    if (!(Test-Path -LiteralPath $SourceArchive -PathType Leaf)) { throw 'First run Wonder.Publish.ps1 -IncludeLightweight, or provide its matching source archive.' }
    $extract = Join-Path $stage 'source'
    New-Item -ItemType Directory -Path $extract -Force | Out-Null
    $file = [IO.File]::OpenRead($SourceArchive)
    $gzip = [IO.Compression.GZipStream]::new($file, [IO.Compression.CompressionMode]::Decompress)
    try { [System.Formats.Tar.TarFile]::ExtractToDirectory($gzip, $extract, $false) }
    finally { $gzip.Dispose(); $file.Dispose() }
    $roots = @(Get-ChildItem -LiteralPath $extract -Directory)
    if ($roots.Count -ne 1) { throw 'The source archive must contain one Wonder source directory.' }
    $SourceRoot = $roots[0].FullName
}
$SourceRoot = [IO.Path]::GetFullPath($SourceRoot)
$version = ([xml](Get-Content -LiteralPath (Join-Path $SourceRoot 'Directory.Build.props') -Raw)).Project.PropertyGroup.Version
$documents = @(& (Join-Path $PSScriptRoot 'Wonder.ReleaseFiles.ps1') -Root $SourceRoot -DocumentsOnly)
$go = (Get-Command go -CommandType Application -ErrorAction Stop).Source
$archives = @()
$materials = Join-Path $stage 'materials.zip'
$zip = [IO.Compression.ZipFile]::Open($materials, [IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($document in $documents) {
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, (Join-Path $SourceRoot $document), $document)
    }
} finally { $zip.Dispose() }

foreach ($rid in $Runtime | Select-Object -Unique) {
    $windows = $rid -eq 'win-x64'
    $target = if ($windows) { 'windows' } else { 'linux' }
    $executable = if ($windows) { 'Wonder.Desktop.exe' } else { 'Wonder.Desktop' }
    $extension = if ($windows) { '.exe' } else { '' }
    $app = Join-Path $stage "payload-$rid"
    dotnet publish (Join-Path $SourceRoot 'src/Wonder.Desktop/Wonder.Desktop.csproj') -c Release -r $rid --self-contained false `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:WonderExternalDependencies=false `
        -p:PublishTrimmed=false -p:DebugType=None -p:DebugSymbols=false `
        --artifacts-path (Join-Path $stage "build-$rid") -o $app --nologo
    if ($LASTEXITCODE -ne 0) { throw "Lightweight payload publish failed: $rid" }
    $files = @(Get-ChildItem -LiteralPath $app -File -Recurse)
    if ($files.Count -ne 1 -or $files[0].Name -ne $executable) { throw "Expected a single managed payload for $rid." }
    $payload = $files[0].FullName
    $work = Join-Path $stage "bootstrap-$rid"
    New-Item -ItemType Directory -Path $work -Force | Out-Null
    $bootstrapSource = Join-Path $SourceRoot 'packaging/bootstrap'
    Copy-Item -LiteralPath (Join-Path $bootstrapSource 'go.mod') -Destination $work
    foreach ($file in (Get-ChildItem -LiteralPath $bootstrapSource -Filter '*.go' -File)) {
        if ($file.Name -notlike '*_test.go') { Copy-Item -LiteralPath $file.FullName -Destination $work }
    }
    Copy-Item -LiteralPath $materials -Destination $work
    [IO.File]::WriteAllText((Join-Path $work 'payload.sha256'), (Get-FileHash -LiteralPath $payload).Hash.ToLowerInvariant())
    $inputFile = [IO.File]::OpenRead($payload)
    try {
        $output = [IO.File]::Create((Join-Path $work 'payload.gz'))
        try {
            $gzip = [IO.Compression.GZipStream]::new($output, [IO.Compression.CompressionLevel]::Optimal, $true)
            try { $inputFile.CopyTo($gzip) } finally { $gzip.Dispose() }
        } finally { $output.Dispose() }
    } finally { $inputFile.Dispose() }

    $name = "Wonder-$version-$rid-lightweight$extension"
    $built = Join-Path $work $name
    $linkFlags = if ($windows) { '-s -w -H=windowsgui' } else { '-s -w' }
    $build = Start-Process -FilePath $go -WorkingDirectory $work -Environment @{
        GOOS = $target; GOARCH = 'amd64'; CGO_ENABLED = '0'; GOTOOLCHAIN = 'local'; GOWORK = 'off'
    } -ArgumentList @('build','-trimpath','-buildvcs=false',('-ldflags="' + $linkFlags + '"'),'-o',$name,'.') -NoNewWindow -Wait -PassThru
    if ($build.ExitCode -ne 0) { throw "Native lightweight application build failed for $rid." }
    if ($windows) {
        # Reuse the icon, version info and manifest from Wonder's own Windows application.
        $sdkVersion = (dotnet --version).Trim()
        $sdk = @(dotnet --list-sdks | Where-Object { $_.StartsWith("$sdkVersion [") })[0]
        if ($sdk -notmatch '\[(.+)\]$') { throw "Cannot locate .NET SDK $sdkVersion." }
        Add-Type -Path (Join-Path $Matches[1] "$sdkVersion/Microsoft.NET.HostModel.dll")
        $resources = [Microsoft.NET.HostModel.ResourceUpdater]::new($built)
        try { [void]$resources.AddResourcesFromPEImage($payload); $resources.Update() }
        finally { $resources.Dispose() }
    } elseif (!$IsWindows) { [IO.File]::SetUnixFileMode($built, [IO.UnixFileMode]493) }

    $releasePath = Join-Path $OutputDirectory $name
    Copy-Item -LiteralPath $built -Destination $releasePath -Force
    $archives += $releasePath
    Write-Output "Lightweight application: $releasePath ($((Get-Item -LiteralPath $releasePath).Length) bytes)"
}
$sums = foreach ($archive in $archives) { (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant() + '  ' + (Split-Path $archive -Leaf) }
[IO.File]::WriteAllText((Join-Path $OutputDirectory "Wonder-$version-lightweight-SHA256SUMS"), ($sums -join "`n") + "`n", [Text.UTF8Encoding]::new($false))
