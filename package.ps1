param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',
    [switch]$SkipBuild
)
$ErrorActionPreference = 'Stop'

# Thunderstore format: https://wiki.thunderstore.io/mods/creating-a-package
# Explicit plugins/ routing preserves Translations beside the DLL in mod managers.
if (-not $SkipBuild) { & (Join-Path $PSScriptRoot 'build.ps1') -Configuration $Configuration -RunChecks }

$manifestPath = Join-Path $PSScriptRoot 'manifest.json'
$manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
[xml]$project = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'ReddeqsUtilitySorcery.csproj') -Raw
$version = [string]$project.Project.PropertyGroup[0].Version
if ($manifest.version_number -ne $version -or $version -notmatch '^\d+\.\d+\.\d+$') {
    throw 'The manifest and project must have the same Major.Minor.Patch version.'
}
if ($manifest.name -notmatch '^[A-Za-z0-9_]{1,128}$' -or $manifest.description.Length -gt 250) {
    throw 'Invalid Thunderstore package name or description.'
}
if (@($manifest.dependencies).Count -eq 0) { throw 'Package dependencies are missing.' }
foreach ($dependency in $manifest.dependencies) {
    if ($dependency -notmatch '^[A-Za-z0-9_]+-[A-Za-z0-9_]+-\d+\.\d+\.\d+$') {
        throw "Invalid Thunderstore dependency: $dependency"
    }
}

$iconPath = Join-Path $PSScriptRoot 'icon.png'
$icon = [IO.File]::ReadAllBytes($iconPath)
if ($icon.Length -lt 33 -or [BitConverter]::ToString($icon, 0, 8) -ne '89-50-4E-47-0D-0A-1A-0A' -or
    [BitConverter]::ToString($icon, 16, 8) -ne '00-00-01-00-00-00-01-00' -or $icon[25] -ne 6) {
    throw 'icon.png must be a 256x256 RGBA PNG.'
}

$dllPath = Join-Path $PSScriptRoot "bin/$Configuration/netstandard2.1/UtilitySorcery.dll"
$assemblyVersion = [Reflection.AssemblyName]::GetAssemblyName($dllPath).Version
if ($assemblyVersion.ToString(3) -ne $version) { throw 'The built DLL version does not match the manifest.' }
$pluginFolder = 'BepInEx/plugins/Reddeq-UtilitySorcery/UtilitySorcery'
$files = [ordered]@{
    'manifest.json' = $manifestPath
    'README.md' = (Join-Path $PSScriptRoot 'README.md')
    'icon.png' = $iconPath
    "$pluginFolder/UtilitySorcery.dll" = $dllPath
    "$pluginFolder/Audio/dream_campfire_harp.wav" = (Join-Path $PSScriptRoot 'assets/audio/dream_campfire_harp.wav')
    "$pluginFolder/Audio/the_northern_path_intro.ogg" = (Join-Path $PSScriptRoot 'assets/audio/the_northern_path_intro.ogg')
    "$pluginFolder/Audio/the_northern_path_seamless_loop.ogg" = (Join-Path $PSScriptRoot 'assets/audio/the_northern_path_seamless_loop.ogg')
    "$pluginFolder/Audio/DREAM_MUSIC_LICENSE.md" = (Join-Path $PSScriptRoot 'assets/audio/DREAM_MUSIC_LICENSE.md')
}
$changelogPath = Join-Path $PSScriptRoot 'CHANGELOG.md'
if (Test-Path -LiteralPath $changelogPath) { $files['CHANGELOG.md'] = $changelogPath }
$translationsRoot = Join-Path $PSScriptRoot 'Translations'
foreach ($file in Get-ChildItem -LiteralPath $translationsRoot -Recurse -Filter '*.json' | Sort-Object FullName) {
    $relative = $file.FullName.Substring($translationsRoot.Length + 1).Replace('\', '/')
    $files["$pluginFolder/Translations/$relative"] = $file.FullName
}
if ($files.Count -le 4) { throw 'No translations were found.' }

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$outputFolder = Join-Path $PSScriptRoot 'bin/Thunderstore'
[IO.Directory]::CreateDirectory($outputFolder) | Out-Null
$zipPath = Join-Path $outputFolder "Reddeq-$($manifest.name)-$version.zip"
$outputStream = [IO.File]::Open($zipPath, [IO.FileMode]::Create, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
$zip = [IO.Compression.ZipArchive]::new($outputStream, [IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($entry in $files.GetEnumerator()) {
        [IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
            $zip, $entry.Value, $entry.Key, [IO.Compression.CompressionLevel]::Optimal) | Out-Null
    }
}
finally { $zip.Dispose(); $outputStream.Dispose() }

# Read back every entry and compare its bytes with the selected source file.
$zip = [IO.Compression.ZipFile]::OpenRead($zipPath)
try {
    if ($zip.Entries.Count -ne $files.Count) { throw 'Unexpected archive entry count.' }
    foreach ($entry in $files.GetEnumerator()) {
        $archived = $zip.GetEntry($entry.Key)
        if ($null -eq $archived) { throw "Archive entry missing: $($entry.Key)" }
        $stream = $archived.Open()
        $sha = [Security.Cryptography.SHA256]::Create()
        try { $actual = [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-', '') }
        finally { $sha.Dispose(); $stream.Dispose() }
        if ($actual -ne (Get-FileHash -LiteralPath $entry.Value -Algorithm SHA256).Hash) {
            throw "Archive entry mismatch: $($entry.Key)"
        }
    }
}
finally { $zip.Dispose() }
Write-Output "Validated $($files.Count) files: $zipPath"
Get-FileHash -LiteralPath $zipPath -Algorithm SHA256
