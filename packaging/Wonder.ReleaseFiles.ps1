#requires -Version 7.4
# SPDX-License-Identifier: GPL-3.0-only
# Additional terms: see ADDITIONAL_TERMS.md in the repository root.
[CmdletBinding()]
param([string]$Root = (Split-Path $PSScriptRoot -Parent), [switch]$DocumentsOnly)
$ErrorActionPreference = 'Stop'
$Root = [IO.Path]::GetFullPath($Root)
$solution = [xml](Get-Content -LiteralPath (Join-Path $Root 'Wonder.slnx') -Raw)
$projects = @($solution.Solution.Project | ForEach-Object { $_.Path.Replace('\','/') })
$plugins = $projects -contains 'src/Wonder.Extensibility/Wonder.Extensibility.csproj'

# Print repository-relative paths so the public Git tree and the source and binary packages can share one list.
function Get-InputFiles([string]$directory) {
    foreach ($entry in (Get-ChildItem -LiteralPath $directory)) {
        if ($entry.Name -in @('bin','obj','WonderData','tests','TestResults') -or
            ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint)) { continue }
        if ($entry.PSIsContainer) { Get-InputFiles $entry.FullName } else { $entry }
    }
}

$paths = @(
    'README.md','Wonder.md','PRIVACY.md','LICENSE','LICENSE.zh-CN.md','ADDITIONAL_TERMS.md','BRANDING.md','NOTICE','THIRD-PARTY-NOTICES.md'
    'Guides/README.md','Guides/13-wonder-ui-foundation.md','Guides/14-settings-component.md','Guides/15-portable-data-and-motion.md'
    'Guides/16-component-system.md','Guides/18-instance-management-and-launch.md','Guides/21-settings-pages-and-instance-cards.md'
    'Guides/22-instance-selection-and-directory-actions.md','Guides/26-account-management.md','Guides/28-login-diagnostics-and-default-skins.md'
    'Guides/30-layered-skins-capes-and-avatars.md','Guides/31-linux-trial.md','Guides/32-native-cross-platform.md'
    'Guides/33-download-center.md','Guides/37-lightweight-distribution.md'
    if ($plugins) { 'Guides/35-plugins.md' }
    foreach ($item in (Get-InputFiles (Join-Path $Root 'ThirdPartyLicenses'))) {
        if ($item.Name -notmatch '(?i)(license|copyright|notice|copying|GPL|apache|artistic|MIT\.|CC-BY|^SOURCE\.md$|^DEPENDENCIES\.json$)') { continue }
        if (!$plugins -and $item.Name -in @('Three.js-LICENSE.txt','WebView2-LICENSE.txt','WebView2-NOTICE.txt')) { continue }
        [IO.Path]::GetRelativePath($Root, $item.FullName).Replace('\','/')
    }
    if (!$DocumentsOnly) {
        '.gitignore','.gitattributes','Directory.Build.props','Wonder.slnx'
        'packaging/Wonder.Info.plist','packaging/Wonder.macOS.entitlements.plist','packaging/sign-Wonder-macos.sh'
        'packaging/Wonder.Publish.ps1','packaging/Wonder.PublishLightweight.ps1','packaging/Wonder.PublishMinimal.ps1','packaging/Wonder.ReleaseFiles.ps1'
        'packaging/bootstrap/go.mod'
        foreach ($file in (Get-ChildItem -LiteralPath (Join-Path $Root 'packaging/bootstrap') -Filter '*.go' -File)) {
            if ($file.Name -notlike '*_test.go') { 'packaging/bootstrap/' + $file.Name }
        }
        foreach ($project in $projects) {
            if ($project -notmatch '^src/(Wonder\.[\w.]+)/\1\.csproj$' -or $project -like 'src/Wonder.Plugin.*') {
                throw "Non-production project in Wonder.slnx: $project"
            }
            $project
            $directory = Split-Path (Join-Path $Root $project) -Parent
            foreach ($item in (Get-InputFiles $directory)) {
                $path = [IO.Path]::GetRelativePath($Root, $item.FullName).Replace('\','/')
                if (!$plugins -and $path -like 'src/Wonder.Desktop/Plugins/*') { continue }
                if ($item.Extension -in @('.cs','.axaml','.props','.targets','.manifest') -or
                    $path -match '^src/Wonder.Desktop/Assets/(InstanceIcons/[^/]+\.png|Brand/[^/]+\.(png|svg|ico))$' -or
                    ($plugins -and $path -in @('src/Wonder.Desktop/Plugins/index.json',
                        'src/Wonder.Desktop/Plugins/BoardSpace/index.html','src/Wonder.Desktop/Plugins/BoardSpace/scene.js',
                        'src/Wonder.Desktop/Plugins/BoardSpace/three.core.min.js','src/Wonder.Desktop/Plugins/BoardSpace/three.module.min.js'))) { $path }
            }
        }
    }
)
foreach ($path in ($paths | Sort-Object -Unique)) {
    if (!(Test-Path -LiteralPath (Join-Path $Root $path) -PathType Leaf)) { throw "Missing release input: $path" }
    $path
}
